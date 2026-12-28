using System.Net.Http;

// REQ-010 acceptance: the top "立即同步" button is a catch-up of the same
// follow rules the timer uses. It must work with automatic sync switched off,
// add every episode past the follow boundary (1/2/K), retry a partial source,
// never walk back into history and never turn a one-off into a subscription.
partial class Desk {
    internal static void ExerciseSyncAcceptance(){
        var qb=new Phase54Qb();
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        desk.ShowInTaskbar=false;desk.Opacity=0;desk.Show();
        var previousContext=SynchronizationContext.Current;
        using var uiContext=new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(uiContext);
        try{
            desk.P54ResetDesk(qb);
            desk.prefs.AutoSync=false;desk.prefs.MikanEnabled=false;desk.prefs.UpgradeBilingual=false;
            var rows=new Dictionary<string,List<DirectRelease>>();
            var errors=new Dictionary<string,string>();
            var lookedUp=new List<string>();
            desk.LookupEpisodes=(s,after,backfill)=>{
                lookedUp.Add(s.Id);
                return Task.FromResult(new SearchResult(
                    rows.TryGetValue(s.Id,out var found)?found.ToList():[], errors.GetValueOrDefault(s.Id,"")));
            };
            string Folder(string name)=>Path.Combine(Host.Root,Feed.FolderName(name));
            void Follow(string id,string name,int baseline,int[] existing,bool includeCurrent=true){
                DirectStore.All[id]=new DirectSubscription{Id=id,Title=name,Baseline=baseline,IncludeCurrent=includeCurrent};
                foreach(int ep in existing){
                    string key=id+"-"+ep;
                    desk.state.Jobs[key]=new Job(key,name,ep,$"{name} 第{ep:00}集 [1080p][简体]",
                        P54Hash($"accept:{id}:{ep}"),Folder(name),Size:400_000_000,Origin:JobOrigin.AutoFollow);
                }
            }
            List<DirectRelease> Releases(string name,int from,int to)=>Enumerable.Range(from,to-from+1)
                .Select(ep=>P54Row($"{name} 第{ep:00}集 [1080p][简体]",P54Hash($"accept:{name}:{ep}"),"动漫花园",ep,300,400_000_000,40))
                .ToList();
            string[] NewHashes(string name,IEnumerable<int> episodes)=>episodes.Select(ep=>P54Hash($"accept:{name}:{ep}")).ToArray();

            // 1) Auto sync is off and three episodes accumulated past baseline 3.
            // The manual button must catch up all three, newest first.
            string id1="860100001",name1="手动补集";
            Follow(id1,name1,3,[1,2,3]);
            rows[id1]=Releases(name1,1,6);
            int before=qb.AddAccepted.Count;
            desk.P54PumpTask(desk.RefreshAll(),"manual catch-up");
            var added=qb.AddAccepted.Skip(before).ToArray();
            DesktopTests.Check(!desk.prefs.AutoSync&&added.SequenceEqual(NewHashes(name1,[6,5,4]))&&
                Enumerable.Range(1,6).All(ep=>desk.state.Jobs.ContainsKey(id1+"-"+ep))&&desk.state.Jobs.Count==6,
                "REQ-010 manual sync catches up every missed episode newest first with auto sync off");
            DesktopTests.Check(desk.status.Text.Contains("已添加 3 集"),"manual catch-up reports the added episode count");
            int attempts=qb.AddAttempts.Count;
            desk.P54PumpTask(desk.RefreshAll(),"manual catch-up repeat");
            DesktopTests.Check(qb.AddAttempts.Count==attempts&&desk.state.Jobs.Count==6,
                "REQ-010 repeated manual sync click adds no duplicate or history");

            // 2) The per-show "只追最新集" preference still limits the manual sync.
            string id2="860100002",name2="只追最新";
            Follow(id2,name2,3,[1,2,3]);
            desk.prefs.LatestOnly.Add(id2);
            rows[id2]=Releases(name2,1,7);
            before=qb.AddAccepted.Count;
            desk.P54PumpTask(desk.RefreshAll(),"manual latest only");
            DesktopTests.Check(qb.AddAccepted.Skip(before).SequenceEqual(NewHashes(name2,[7]))&&
                !desk.state.Jobs.ContainsKey(id2+"-4")&&!desk.state.Jobs.ContainsKey(id2+"-5")&&!desk.state.Jobs.ContainsKey(id2+"-6"),
                "REQ-010 manual sync honors the latest-only preference without backfilling older episodes");

            // 3) "追番并选集" excludes the current episode. The manual sync must
            // not add that skipped current episode behind the user's back, but
            // later episodes still arrive once the boundary moves.
            string id3="860100003",name3="选集追番";
            Follow(id3,name3,3,[2],includeCurrent:false);
            rows[id3]=Releases(name3,1,3);
            before=qb.AddAccepted.Count;
            desk.P54PumpTask(desk.RefreshAll(),"manual explicit selection");
            DesktopTests.Check(qb.AddAccepted.Count==before&&!desk.state.Jobs.ContainsKey(id3+"-3"),
                "REQ-010 manual sync does not add the current episode skipped by an explicit selection");
            rows[id3]=Releases(name3,1,4);
            desk.P54PumpTask(desk.RefreshAll(),"manual explicit selection new episode");
            DesktopTests.Check(qb.AddAccepted.Skip(before).SequenceEqual(NewHashes(name3,[4]))&&
                !desk.state.Jobs.ContainsKey(id3+"-3"),
                "REQ-010 manual sync after a selection follow adds only later episodes past the boundary");

            // 4) One source times out during the manual check: the found episodes
            // must still start, and the source recovery fills only the gap.
            string id4="860100004",name4="部分来源";
            Follow(id4,name4,2,[1,2]);
            rows[id4]=Releases(name4,1,5).Where(r=>r.Episode!=4).ToList();
            errors[id4]="蜜柑计划 暂时不可用";
            before=qb.AddAccepted.Count;
            desk.P54PumpTask(desk.RefreshAll(),"manual partial source");
            DesktopTests.Check(qb.AddAccepted.Skip(before).SequenceEqual(NewHashes(name4,[5,3]))&&
                desk.state.Jobs.ContainsKey(id4+"-3")&&desk.state.Jobs.ContainsKey(id4+"-5")&&!desk.state.Jobs.ContainsKey(id4+"-4"),
                "REQ-010 manual sync starts found episodes during a partial source failure");
            rows[id4]=Releases(name4,1,5);errors[id4]="";
            desk.P54PumpTask(desk.RefreshAll(),"manual partial recovery");
            DesktopTests.Check(qb.AddAccepted.Skip(before).SequenceEqual(NewHashes(name4,[5,3,4]))&&
                desk.state.Jobs.Keys.Count(k=>k.StartsWith(id4+"-",StringComparison.Ordinal))==5,
                "REQ-010 manual sync after source recovery fills only the missing episode without duplicates");

            // 5) A one-off current-episode download is not a subscription: the
            // manual sync must not look it up or add its earlier episodes.
            string id5="860100005",name5="一次性";
            rows[id5]=Releases(name5,1,3);
            var single=new DirectSubscription{Id=id5,Title=name5,Baseline=-1,IncludeCurrent=true};
            before=qb.AddAccepted.Count;
            desk.P54PumpTask(desk.DownloadDirectAvailable([id5],false,skipRemoved:false,single:single),"one-off latest");
            DesktopTests.Check(!DirectStore.All.ContainsKey(id5)&&desk.state.Jobs.ContainsKey(id5+"-3")&&
                !desk.state.Jobs.ContainsKey(id5+"-2")&&qb.AddAccepted.Skip(before).SequenceEqual(NewHashes(name5,[3])),
                "REQ-010 one-off latest downloads only the current episode without creating a subscription");
            attempts=qb.AddAttempts.Count;lookedUp.Clear();
            desk.P54PumpTask(desk.RefreshAll(),"manual after one-off");
            DesktopTests.Check(!DirectStore.All.ContainsKey(id5)&&!lookedUp.Contains(id5)&&qb.AddAttempts.Count==attempts,
                "REQ-010 manual sync never promotes a one-off task into a followed subscription");

            // 6) Selector boundaries shared with the timer.
            var unconfirmed=new DirectSubscription{Id="860100011",Title="边界未确认",Baseline=-1,IncludeCurrent=true};
            var unconfirmedRows=Releases("边界未确认",1,5);
            var unconfirmedChoice=Desk.SyncChoices(unconfirmed,unconfirmedRows,desk.BestDirectRelease,false,ep=>false);
            DesktopTests.Check(unconfirmedChoice.Count==1&&unconfirmedChoice[0].Episode==5,
                "REQ-010 unconfirmed follow boundary keeps latest-only manual behavior");
            var confirmed=new DirectSubscription{Id="860100012",Title="边界确认",Baseline=3,IncludeCurrent=true};
            confirmed.Dismissed.Add(5);
            var confirmedChoice=Desk.SyncChoices(confirmed,Releases("边界确认",1,6),desk.BestDirectRelease,false,
                ep=>ep==4);
            DesktopTests.Check(confirmedChoice.Select(r=>r.Episode).SequenceEqual([6])&&
                confirmedChoice.All(r=>r.Episode>confirmed.Baseline),
                "REQ-010 catch-up skips existing and dismissed episodes and never walks back into history");
            var selectedOnly=new DirectSubscription{Id="860100013",Title="边界选集",Baseline=3,IncludeCurrent=false};
            DesktopTests.Check(Desk.SyncChoices(selectedOnly,Releases("边界选集",1,3),desk.BestDirectRelease,false,ep=>false).Count==0,
                "REQ-010 explicit selection boundary does not fall back to the skipped current episode");
            var latestOnly=new DirectSubscription{Id="860100014",Title="边界最新",Baseline=3,IncludeCurrent=true};
            DesktopTests.Check(Desk.SyncChoices(latestOnly,Releases("边界最新",1,6),desk.BestDirectRelease,true,ep=>false)
                .Select(r=>r.Episode).SequenceEqual([6]),
                "REQ-010 latest-only boundary picks the newest missed episode only");
        }finally{SynchronizationContext.SetSynchronizationContext(previousContext);desk.Hide();}
    }
}
