partial class Desk{
    internal void ExerciseCalendarDownloads(PlanPoll poll){
        DirectStore.All.Clear();DirectPlanStore.Data.Active=false;
        state.Jobs.Clear();state.Blocked.Clear();state.DownloadsPaused=true;
        prefs.Resume.Clear();prefs.MikanEnabled=false;
        ShowInTaskbar=false;Opacity=0;Show();CalendarView();
        var row=new Airing("yuc-202610-1","星河快递","",1,"");
        calendarGrid.Bind([row]);
        int last=3,searches=0;
        LookupEpisodes=(sub,after,backfill)=>{searches++;return Task.FromResult(new SearchResult(Enumerable.Range(1,last).Select(i=>{
            string hash=(500+i).ToString("x40");
            return new DirectRelease("测试","星河快递",hash,"","magnet:?xt=urn:btih:"+hash,i,350,400000000);
        }).ToList(),""));};
        void Click(int index){
            var rect=calendarGrid.Card(0);
            typeof(CalendarGrid).GetMethod("OnMouseClick",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!
                .Invoke(calendarGrid,[new MouseEventArgs(MouseButtons.Right,1,rect.Left+6,rect.Top+6,0)]);
            var menu=calendarGrid.actions;
            if(searches==0&&menu.Items[0].Text=="追番并下最新集"){
                using var frame=new Bitmap(menu.Width,menu.Height);
                menu.DrawToBitmap(frame,menu.ClientRectangle);
                frame.Save("calendar-actions.png",System.Drawing.Imaging.ImageFormat.Png);
                var symbols=new HashSet<string>();
                foreach(var item in menu.Items.Cast<ToolStripItem>().Take(4)){
                    var area=item.Bounds;area.Width=menu.LogicalToDeviceUnits(38);
                    using var icon=frame.Clone(area,frame.PixelFormat);
                    using var bytes=new MemoryStream();icon.Save(bytes,System.Drawing.Imaging.ImageFormat.Png);
                    symbols.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes.ToArray())));
                }
                DesktopTests.Check(symbols.Count==4,"four calendar actions draw different icons");
            }
            calendarGrid.actions.Items[index].PerformClick();calendarGrid.actions.Close();
            Pump();
        }
        void Pump(){
            var watch=System.Diagnostics.Stopwatch.StartNew();
            do{Application.DoEvents();if(watch.ElapsedMilliseconds>3000)throw new TimeoutException();}while(directWorking||working||changingPause);
        }
        Render();
        DesktopTests.Check(pause.Enabled&&Paused&&!refresh.Enabled,"empty saved pause can be resumed");
        Click(0);
        DesktopTests.Check(Paused&&searches==0&&DirectStore.All.Count==0,"paused calendar follow does not subscribe or search");
        pause.PerformClick();Pump();
        Click(0);
        DesktopTests.Check(DirectStore.All.Values.Single().Baseline==3&&refresh.Enabled&&poll.Submitted.Count==1&&state.Jobs.Values.Single().Episode==3&&!Paused,"calendar follow immediately starts only current episode on empty queue");
        DesktopTests.Check(searches==1,"immediate download reuses the first search result");
        var first=DirectStore.All.Values.Single();
        first.LastAttemptUtc=DateTime.MinValue;
        var check=SyncDirect();Pump();check.GetAwaiter().GetResult();
        DesktopTests.Check(poll.Submitted.Count==1,"timer does not duplicate or backfill first subscription");
        state.Jobs.Clear();tasks.Clear();poll.Queue!.Clear();poll.Submitted.Clear();
        first.LastAttemptUtc=DateTime.MinValue;
        first.IncludeCurrent=false;
        check=SyncDirect();Pump();check.GetAwaiter().GetResult();
        DesktopTests.Check(poll.Submitted.Count==0,"explicit episode picker excludes initial episode");
        first.IncludeCurrent=true;
        initialFollowCheck=true;
        check=SyncDirect();Pump();check.GetAwaiter().GetResult();
        DesktopTests.Check(poll.Submitted.Count==1&&state.Jobs.Values.Single().Episode==3,"startup catches missing latest despite existing baseline");
        int calls=searches;
        first.LastError="timeout";first.LastAttemptUtc=DateTime.UtcNow.AddMinutes(-1);
        check=SyncDirect();Pump();check.GetAwaiter().GetResult();
        DesktopTests.Check(searches==calls,"failed check does not spin");
        first.LastAttemptUtc=DateTime.UtcNow.AddMinutes(-3);
        check=SyncDirect();Pump();check.GetAwaiter().GetResult();
        DesktopTests.Check(searches==calls+1&&first.LastError==""&&poll.Submitted.Count==1,"failed check retries before normal interval and deduplicates");
        var normalLookup=LookupEpisodes;
        last=4;
        var waiting=new TaskCompletionSource<SearchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        LookupEpisodes=(_,_,_)=>waiting.Task;
        first.LastAttemptUtc=DateTime.UtcNow.AddMinutes(-16);
        check=SyncDirect();
        Switch(false);Application.DoEvents();
        DesktopTests.Check(!check.IsCompleted&&currentPage==Page.Downloads,"download tab available while public feed waits");
        CalendarView();Application.DoEvents();
        waiting.SetException(new System.Net.Http.HttpRequestException("offline"));
        for(int n=0;n<100&&!check.IsCompleted;n++){Application.DoEvents();Thread.Sleep(5);}
        DesktopTests.Check(check.IsCompleted,"failed feed releases sync");check.GetAwaiter().GetResult();
        DesktopTests.Check(first.LastError.Length>0&&poll.Submitted.Count==1,"network outage preserves queue and schedules retry");
        int cursor=-1;
        LookupEpisodes=(sub,after,backfill)=>{cursor=after;return normalLookup(sub,after,backfill);};
        void InspectPicker(int count,int missing){
            bool inspected=false;
            BeginInvoke((Action)(()=>{
                var dialog=OwnedForms.Single(f=>f.Text=="选集下载");
                var grid=dialog.Controls.OfType<FlowLayoutPanel>().Single();
                var buttons=grid.Controls.OfType<SoftButton>().ToArray();
                var actions=dialog.Controls.OfType<SoftButton>();
                var latest=actions.Single(b=>b.Text=="最新集");
                var toggle=actions.Single(b=>b.Text=="全选");
                var submit=actions.Single(b=>b.Text.StartsWith("下载所选"));
                using var shot=new Bitmap(dialog.Width,dialog.Height);
                dialog.DrawToBitmap(shot,new Rectangle(Point.Empty,shot.Size));
                shot.Save($"picker-{count}.png",System.Drawing.Imaging.ImageFormat.Png);
                DesktopTests.Check(buttons.Length==count&&buttons[0].Text==$"{count} · 已有"&&
                    !buttons[0].Enabled&&!latest.Enabled&&!submit.Enabled&&toggle.Enabled==(missing>0),
                    "existing latest stays visible and cannot walk backwards "+count);
                buttons[0].PerformClick();latest.PerformClick();
                DesktopTests.Check(!submit.Enabled,"disabled picker actions are inert");
                toggle.PerformClick();
                DesktopTests.Check(submit.Text.EndsWith($"({missing})")&&submit.Enabled==(missing>0),
                    "select all only counts missing episodes");
                inspected=true;dialog.Close();
            }));
            int before=poll.Submitted.Count;
            Click(2);
            DesktopTests.Check(inspected&&before==poll.Submitted.Count,"inspection never enqueues");
        }
        for(int i=4;i<=15;i++){
            last=i;
            first.LastAttemptUtc=DateTime.UtcNow.AddMinutes(i==4?-3:-16);
            check=SyncDirect();Pump();check.GetAwaiter().GetResult();
            DesktopTests.Check(cursor==i-1&&first.Baseline==3,"alias search beyond latest job preserves follow boundary "+i);
            if(i==12){
                InspectPicker(12,2);
                string key=first.Id+"-12";
                var savedJob=State.Read().Jobs[key];
                const string file="picker-12.mkv";
                File.WriteAllText(file,"fixture");
                state.Jobs[key]=savedJob with{Local=true,Folder=Environment.CurrentDirectory,FileName=file};
                var trackedLookup=LookupEpisodes;
                LookupEpisodes=async (sub,after,backfill)=>{
                    var result=await normalLookup(sub,after,backfill);
                    return new SearchResult([..result.Rows,result.Rows[^1]],"timeout");
                };
                InspectPicker(12,2);
                DesktopTests.Check(File.ReadAllText(file)=="fixture"&&state.Jobs[key].Local,
                    "partial results and repeated selection preserve local episode");
                state.Jobs[key]=savedJob;
                LookupEpisodes=trackedLookup;
            }
            var requests=searches;
            for(int tick=0;tick<30;tick++)SyncDirect().GetAwaiter().GetResult();
            DesktopTests.Check(poll.Submitted.Count==i-2&&poll.Submitted.Distinct().Count()==i-2&&
                searches==requests&&State.Read().Jobs.ContainsKey(first.Id+"-"+i),"automatic release persists once with 30 idle ticks "+i);
        }
        LookupEpisodes=normalLookup;
        last=3;
        state.Jobs.Clear();tasks.Clear();poll.Queue!.Clear();poll.Submitted.Clear();
        state.DownloadsPaused=true;
        Click(0);
        DesktopTests.Check(DirectStore.All.Count==0,"calendar unfollow");
        Click(1);Click(2);Click(3);
        DesktopTests.Check(Paused&&poll.Submitted.Count==0&&DirectStore.All.Count==0,"global stop blocks one-off, selection and full download");
        pause.PerformClick();Pump();Click(1);
        DesktopTests.Check(state.Jobs.Values.Single().Episode==3&&DirectStore.All.Count==0&&poll.Submitted.Count==1&&!Paused&&pause.Enabled,"one-off latest starts without subscription after empty pause");
        last=4;Click(0);
        DesktopTests.Check(DirectStore.All.Count==1&&state.Jobs.Values.Any(j=>j.Episode==4)&&poll.Submitted.Count==2,"follow and latest downloads exactly once");
        refresh.PerformClick();Pump();
        DesktopTests.Check(poll.Submitted.Count==2,"sync never walks back through history");
        bool clicked=false;
        BeginInvoke((Action)(()=>{
            var dialog=OwnedForms.Single(f=>f.Text=="选集下载");
            var submit=dialog.Controls.OfType<SoftButton>().Single(b=>b.Text.StartsWith("下载所选"));
            var episodes=dialog.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<SoftButton>().ToList();
            DesktopTests.Check(episodes.Count==4&&!submit.Enabled&&episodes.Count(b=>b.Enabled)==2,"only missing episodes are selectable");
            episodes.Single(b=>b.Text=="第 2 集").PerformClick();
            clicked=true;submit.PerformClick();
        }));
        Click(2);
        DesktopTests.Check(clicked&&poll.Submitted.Count==3&&state.Jobs.Values.Any(j=>j.Episode==2),"calendar selection submits only requested episode");
        void Full(bool accept){
            BeginInvoke((Action)(()=>{
                var dialog=OwnedForms.Single(f=>f.Text=="下载全集");
                DesktopTests.Check(dialog.Controls.OfType<Label>().Any(l=>l.Text.Contains("可添加 1 集")),"full series skips existing");
                dialog.Controls.OfType<SoftButton>().Single(b=>b.Text==(accept?"下载全集":"取消")).PerformClick();
            }));
            Click(3);
        }
        Full(false);
        DesktopTests.Check(poll.Submitted.Count==3,"cancel full series is read only");
        Full(true);
        DesktopTests.Check(poll.Submitted.Count==4&&state.Jobs.Values.Any(j=>j.Episode==1),"full series fills missing episode");
        InspectPicker(4,0);
        var manualStop=poll.Queue![0].hash;
        poll.Queue[0]=poll.Queue[0] with{state="stoppedDL"};
        var globalStop=ToggleDownloads();Pump();globalStop.GetAwaiter().GetResult();
        DesktopTests.Check(Paused&&prefs.Resume.Count==3&&!prefs.Resume.Contains(manualStop),"global pause records only running tasks");
        // Restart one job in qB while Miku retains the global pause.
        poll.Queue[1]=poll.Queue[1] with{state="forcedDL",dlspeed=900000};
        tasks=poll.Queue.ToDictionary(t=>t.hash);Render();
        DesktopTests.Check(pause.Enabled&&pause.Text=="继续全部"&&activityLabel.Text=="已全部暂停","qB restart cannot remove global exit");
        pauseRetry=0;var enforce=EnforcePause();Pump();enforce.GetAwaiter().GetResult();
        DesktopTests.Check(Paused&&poll.Queue.All(Stopped)&&prefs.Resume.Count==3&&!prefs.Resume.Contains(manualStop)&&pause.Text=="继续全部",
            "global pause handles a qB restart and preserves previously queued resumes");
        last=5;
        DirectStore.All.Values.Single().Dismissed.Add(5);
        refresh.PerformClick();Pump();
        DesktopTests.Check(poll.Submitted.Count==4,"removed latest skipped");
        DesktopTests.Check(Paused&&poll.Queue.All(Stopped),"manual sync cannot release global pause");
        pause.PerformClick();Pump();
        DesktopTests.Check(!Paused&&poll.Queue.Count(t=>Stopped(t))==1&&Stopped(poll.Queue[0]),"explicit continue restores recorded episodes only");
        globalStop=ToggleDownloads();Pump();globalStop.GetAwaiter().GetResult();
        DirectStore.All.Values.Single().LastAttemptUtc=DateTime.MinValue;
        last=6;
        var timer=SyncDirect();Pump();timer.GetAwaiter().GetResult();
        DesktopTests.Check(Paused&&poll.Submitted.Count==4&&poll.Queue.All(Stopped),"timer respects global pause");
        pause.PerformClick();Pump();refresh.PerformClick();Pump();
        DesktopTests.Check(!Paused&&prefs.Resume.Count==0&&poll.Queue.Last().state=="downloading"&&Stopped(poll.Queue[0])&&
            poll.Queue.Count(t=>Active(t))==4,"sync starts new episodes and restores only globally paused tasks");
        foreach(var t in tasks.Values.ToList())tasks[t.hash]=t with{progress=1,state="stoppedUP"};
        prefs.AutoSync=true;Render();DesktopTests.Check(pause.Enabled,"auto sync with a subscription can be paused without downloads");
        prefs.AutoSync=false;Render();DesktopTests.Check(!pause.Enabled&&pause.AccessibleDescription!.Contains("没有"),"idle with auto sync off explains disabled pause");
        state.Jobs.Clear();tasks.Clear();prefs.Resume.Clear();poll.Queue!.Clear();poll.Submitted.Clear();
        DirectStore.All.Clear();state.DownloadsPaused=true;
        foreach(var i in Enumerable.Range(1,4)){
            string id=(810000000+i).ToString();
            DirectStore.All[id]=new(){Id=id,Title="测试"+i,Baseline=i+6,LastAttemptUtc=DateTime.UtcNow};
        }
        LookupEpisodes=(sub,after,backfill)=>Task.FromResult(new SearchResult(Enumerable.Range(1,sub.Baseline).Select(i=>{
            var hash=(long.Parse(sub.Id)*100+i).ToString("x40");
            return new DirectRelease("测试",sub.Title,hash,"","magnet:?xt=urn:btih:"+hash,i,355,400000000);
        }).ToList(),""));
        Switch(true);EnterManage();picked.Add("810000001");
        pause.PerformClick();Pump();
        refresh.PerformClick();Pump();
        DesktopTests.Check(state.Jobs.Count==4&&poll.Submitted.Count==4&&!Paused&&
            DirectStore.All.Values.All(s=>state.Jobs.ContainsKey(s.Id+"-"+s.Baseline)),"sync starts all four latest ignoring shelf selection");
        refresh.PerformClick();Pump();
        DesktopTests.Check(poll.Submitted.Count==4&&status.Text.Contains("已是最新"),"repeat sync never queues older episodes");
        DesktopTests.Check(poll.Submitted[0]==state.Jobs["810000004-10"].Hash,"sync submits most recently followed first on old profiles");
        DirectStore.All["810000001"].FollowedUtc=DateTime.UtcNow;
        DesktopTests.Check(DirectStore.NewestFirst()[0].Id=="810000001","explicit subscription time wins after a refollow");
        SelectDay(-1);Render();
        var local=state.Jobs["810000004-10"];
        Directory.CreateDirectory(local.Folder);
        File.WriteAllBytes(Path.Combine(local.Folder,"fixture.mkv"),[]);
        state.Jobs[local.Key]=local with{Local=true,FileName="fixture.mkv",Title="[示例发布组] 测试 - 10 [WEBRip 1080p HEVC-10bit AAC][简繁日内封字幕]"};
        Render();
        int opened=0;
        PreviewPlayback=file=>{if(file.EndsWith("fixture.mkv"))opened++;};
        var poster=shelf.Controls.OfType<Poster>().Single(p=>p.Id=="810000004");
        var inserted=Enumerable.Range(0,60).Select(i=>new DirectSubscription{Id=(901000000+i).ToString(),Title="Card"+i.ToString("00")}).ToList();
        foreach(var item in inserted)DirectStore.All[item.Id]=item;
        UpdateShelf();
        var retained=shelf.Controls.OfType<Poster>().ToDictionary(p=>p.Id);
        DesktopTests.Check(retained.Count>=60&&retained[poster.Id]==poster&&retained.Values.All(p=>p.Size==poster.Size),"incremental shelf inserts reuse existing cards and size new ones");
        shelf.AutoScrollPosition=new Point(0,250);var scrolled=shelf.AutoScrollPosition;
        DirectStore.All.Remove(inserted[0].Id);UpdateShelf();
        DesktopTests.Check(scrolled.Y<0&&shelf.AutoScrollPosition==scrolled&&retained[inserted[0].Id].IsDisposed&&
            shelf.Controls.OfType<Poster>().All(p=>retained[p.Id]==p),"removing one of 60 cards preserves scroll and remaining handles");
        picked.UnionWith(retained.Keys);anchor=poster.Id;UpdateShelf();
        void ShelfClick(MouseButtons button,Point at)=>typeof(Control).GetMethod("OnMouseClick",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!
            .Invoke(shelf,[new MouseEventArgs(button,1,at.X,at.Y,0)]);
        ShelfClick(MouseButtons.Right,new Point(1,10));
        DesktopTests.Check(picked.Count>1&&poster.Picked&&shelfActions[1].Text=="退出管理","shelf right click does not clear selection");
        ShelfClick(MouseButtons.Left,new Point(1,10));
        DesktopTests.Check(picked.Count==0&&anchor==null&&!poster.Picked&&hints.Text=="批量管理 · 已选 0 部"&&shelf.AutoScrollPosition==scrolled,
            "shelf blank click clears multi-selection without scroll or stale shift anchor");
        ExitManage();
        foreach(var item in inserted)DirectStore.All.Remove(item.Id);
        UpdateShelf();
        BeginInvoke((Action)(()=>{
            var dialog=OwnedForms.Single(f=>f.Text=="选集播放");
            CheckTimingEntry(dialog);
            var episode=dialog.Controls.OfType<ShelfPanel>().Single().Controls.OfType<SoftButton>().Single();
            episode.PerformClick();
            DesktopTests.Check(opened==1&&dialog.Visible&&dialog.Tag==episode,"single click plays without exiting the episode window");
            var tags=dialog.Controls.Cast<Control>().Select(c=>c.Text).ToArray();
            DesktopTests.Check(tags.Any(t=>t.Contains("第 10 集")&&t.Contains("1080p")&&t.Contains("WEBRip")&&t.Contains("HEVC"))
                &&tags.Any(t=>t.Contains("示例发布组")&&t.Contains("简繁日")&&t.Contains("内封")),"playing episode shows quality, source, group and subtitle details");
            dialog.Close();
        }));
        typeof(Poster).GetMethod("OnMouseClick",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!
            .Invoke(poster,[new MouseEventArgs(MouseButtons.Left,1,20,20,0)]);
        DesktopTests.Check(opened==1&&picked.Count==0&&!poster.Picked,"single poster click plays without selecting a card");
        BeginInvoke((Action)(()=>{
            var dialog=OwnedForms.Single(f=>f.Text=="取消追番");
            DesktopTests.Check(!dialog.Controls.OfType<SwitchBox>().Single().Checked,"unfollow defaults to keeping files");
            dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="取消追番").PerformClick();
        }));
        poster.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(m=>m.Text=="取消追番").PerformClick();
        Pump();
        DesktopTests.Check(!DirectStore.All.ContainsKey("810000004")&&DirectStore.All.Count==3&&state.Jobs.Count==4&&
            File.Exists(Path.Combine(local.Folder,"fixture.mkv"))&&picked.Count==0&&hints.Text=="","context action unfollows only the clicked show without selection");
        var candidate=new DirectRelease("NYAA","[Group] 测试一 - 07 [1080p][简日双语]",new string('d',40),"","",7,204,400000000,3);
        var options=new List<(DirectSubscription,DirectRelease)>();
        var sub1=DirectStore.All["810000001"];
        prefs.UpgradeBilingual=true;
        ConsiderBilingual(sub1,[candidate],options);
        DesktopTests.Check(options.Count==1,"same episode Simplified/Japanese release eligible for staging");
        options.Clear();
        var original=state.Jobs[sub1.Id+"-7"];
        var old11=original with{Key=sub1.Id+"-11",Episode=11,Hash=new string('a',40),Origin=JobOrigin.AutoFollow};
        var old12=old11 with{Key=sub1.Id+"-12",Episode=12,Hash=new string('b',40)};
        state.Jobs[old11.Key]=old11;state.Jobs[old12.Key]=old12;
        int baseline=sub1.Baseline;sub1.Baseline=12;
        var latest=candidate with{Episode=12,Title=candidate.Title.Replace("07","12")};
        var same=candidate with{Episode=11,Title=candidate.Title.Replace("07","11"),Hash=new string('e',40),Seeders=8};
        var other=same with{Title=same.Title.Replace("Group","Other"),Hash=new string('f',40),Seeders=12};
        ConsiderBilingual(sub1,[other,same,latest],options);
        DesktopTests.Check(options.Select(x=>x.Item2).SequenceEqual([latest,same]),"12 first then 11 aligned across baseline");
        options.Clear();
        state.Jobs[old12.Key]=old12 with{Title=latest.Title};
        ConsiderBilingual(sub1,[same with{Seeders=1},other],options);
        DesktopTests.Check(options.Single().Item2==other,"late bilingual falls back from weak group");
        options.Clear();
        foreach(var origin in new[]{JobOrigin.DirectSelection,JobOrigin.ManualPlan,JobOrigin.ManualMagnet}){
            state.Jobs[old11.Key]=old11 with{Origin=origin};
            ConsiderBilingual(sub1,[same],options);
        }
        state.Jobs[old11.Key]=old11;
        sub1.Dismissed.Add(11);ConsiderBilingual(sub1,[same],options);sub1.Dismissed.Remove(11);
        state.DownloadsPaused=true;ConsiderBilingual(sub1,[same],options);state.DownloadsPaused=false;
        state.Jobs[old11.Key+"-dual"]=old11 with{Key=old11.Key+"-dual",Origin=JobOrigin.Bilingual};
        ConsiderBilingual(sub1,[same],options);
        DesktopTests.Check(options.Count==0,"manual, dismissed, paused and persisted stage protected");
        var stage=old11 with{Key=old11.Key+"-dual",Origin=JobOrigin.Bilingual,Title=same.Title,Hash=same.Hash};
        state.Jobs[stage.Key]=stage;
        state.Save();
        var persisted=State.Read().Jobs[stage.Key];
        DesktopTests.Check(CurrentEdition(persisted),"persisted historical stage can commit after newer episode");
        try{SaveEdition(old11,persisted,()=>throw new IOException("fixture"));}catch(IOException){}
        DesktopTests.Check(state.Jobs[old11.Key]==old11&&state.Jobs[stage.Key]==stage&&!state.EditionBackups.ContainsKey(old11.Hash),"failed save rolls back both mappings");
        SaveEdition(old11,persisted,state.Save);
        var saved=State.Read();
        DesktopTests.Check(saved.EditionBackups[old11.Hash]==old11&&saved.Jobs[old11.Key].Hash==same.Hash&&!saved.Jobs.ContainsKey(stage.Key),"successful switch persists original and stable episode key");
        state.EditionBackups.Remove(old11.Hash);
        var simple=other with{Title=other.Title.Replace("简日双语","简中"),Score=304,Seeders=90};
        DesktopTests.Check(FollowRelease(sub1,[simple,same])==same,"available simplified Japanese before monolingual");
        state.Jobs[old11.Key]=old11;
        state.Jobs.Remove(old12.Key);
        int historyReads=0;
        var priorLookup=LookupEpisodes;
        LookupEpisodes=(_,after,backfill)=>{if(after==0&&backfill)historyReads++;return Task.FromResult(new SearchResult([],""));};
        tasks[old11.Hash]=new(old11.Hash,"","stoppedUP",1,0,"",old11.Folder,0);
        UpgradeHistory([(sub1,[latest])],pauseRevision).GetAwaiter().GetResult();
        DesktopTests.Check(historyReads==1&&!state.Jobs.ContainsKey(old12.Key),"history lookup never adds missing episodes");
        state.ExternalJobs[same.Hash]="fixture";
        UpgradeHistory([(sub1,[same])],pauseRevision).GetAwaiter().GetResult();
        DesktopTests.Check(historyReads==2&&UpgradeCandidate([same,other],"group")==other,"occupied dual triggers history lookup and alternative");
        state.ExternalJobs.Remove(same.Hash);
        var weak=same with{Seeders=1};
        LookupEpisodes=(_,_,_)=>{historyReads++;return Task.FromResult(new SearchResult([other],""));};
        UpgradeHistory([(sub1,[weak])],pauseRevision).GetAwaiter().GetResult();
        DesktopTests.Check(historyReads==3&&UpgradeCandidate([weak,other],"group")==other,"weak recent release triggers broader search before staging");
        tasks.Remove(old11.Hash);LookupEpisodes=priorLookup;
        state.Jobs.Remove(old11.Key+"-dual");state.Jobs.Remove(old11.Key);state.Jobs.Remove(old12.Key);
        sub1.Baseline=baseline;state.Save();
        ConsiderBilingual(sub1,[candidate with{Score=300,Title="测试一 - 07 [1080p][简中]"}],options);
        ConsiderBilingual(sub1,[candidate with{Seeders=0}],options);
        ConsiderBilingual(sub1,[candidate with{Episode=6}],options);
        ConsiderBilingual(sub1,[candidate with{Title="测试一 - 07 [2160p][简日双语]"}],options);
        prefs.UpgradeBilingual=false;ConsiderBilingual(sub1,[candidate],options);
        DesktopTests.Check(options.Count==0,"no downgrade, zero-seed, old, UHD or opted-out upgrade");
        Hide();
    }
}
