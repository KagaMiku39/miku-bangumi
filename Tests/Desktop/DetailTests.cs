using System.Text.Json;

partial class Desk {
    internal void CheckDetails(DirectAddQb qb){
        void Check(bool ok,string name)=>DesktopTests.Check(ok,"REQ-084 "+name);
        using var doc=JsonDocument.Parse("""
            {"data":[
                {"id":10,"type":0,"subject_id":1,"sort":1,"airdate":"2020-05-01"},
                {"id":11,"type":0,"subject_id":2,"sort":2},
                {"id":12,"type":1,"subject_id":1,"sort":1,"name":"SP"},
                {"id":13,"type":0,"subject_id":1,"sort":3.5},
                {"id":14,"type":0,"subject_id":1,"sort":5,"airdate":"9999-01-01"},
                {"id":15,"type":0,"subject_id":1,"sort":6,"airdate":"unknown"},
                {"id":16,"type":2,"subject_id":1,"sort":7}]}
            """);
        var dates=BangumiInfo.ParseBroadcasts(doc.RootElement,1);
        Check(dates.Select(x=>x.Number).SequenceEqual([1,0,0,5,6]),"foreign subject and OP excluded, special and fractional not folded");
        Check(dates[0].Status=="已播无源"&&dates[3].Status=="未播出"&&dates[4].Status=="未定档","date boundary");
        using var empty=JsonDocument.Parse("""{"data":[]}""");
        Check(BangumiInfo.ParseBroadcasts(empty.RootElement,1).Count==0,"empty final page");
        string id="840000021",hash=new('b',40);
        var last=DateTime.UtcNow.AddMinutes(-1);
        var sub=new DirectSubscription{Id=id,Title="星空下的约定",Baseline=3,LastAttemptUtc=last,LastError="上次取源超时"};
        DirectStore.All[id]=sub;
        prefs.Player="System";prefs.LatestOnly.Add(id);prefs.ManualThrough[id]=9;
        ShowInTaskbar=false;Opacity=0;Show();
        int calls=0;
        var source=new TaskCompletionSource<SearchResult>();
        CancellationToken request=default;
        DetailSearch=(_,ct)=>{calls++;request=ct;return source.Task;};
        DetailDates=(_,_)=>Task.FromResult(new List<Broadcast>());
        void Inspect(Action<Form> inspect){
            Exception? error=null;
            using var timer=new System.Windows.Forms.Timer{Interval=100};
            timer.Tick+=(_,_)=>{
                timer.Stop();
                var f=OwnedForms.Single(d=>d.Text=="选集播放");
                try{inspect(f);}catch(Exception ex){error=ex;}finally{f.Close();}
            };
            timer.Start();
            OpenDetails(id,sub.Title);
            if(error!=null)throw error;
        }
        void Pump(Func<bool> ready){
            var start=Environment.TickCount64;
            do{
                Application.DoEvents();
                if(Environment.TickCount64-start>6000)throw new TimeoutException();
            }while(!ready());
        }
        void Shot(Form f,string name){
            using var image=new Bitmap(f.Width,f.Height);
            f.DrawToBitmap(image,f.ClientRectangle);
            image.Save("084-"+name+".png",System.Drawing.Imaging.ImageFormat.Png);
        }
        SoftButton[] Buttons(Form f)=>f.Controls.OfType<ShelfPanel>().Single().Controls.OfType<SoftButton>().ToArray();
        SoftButton SyncNow(Form f)=>f.Controls.OfType<SoftButton>().Single(b=>b.Name=="detailSync");
        bool Says(Form f,string text)=>f.Controls.OfType<Label>().Any(l=>l.Text.Contains(text));
        Inspect(f=>{
            Check(Says(f,"基线 3")&&Says(f,"下次")&&Says(f,"正在查找片源")&&f.Controls.OfType<ProgressBar>().Single().Visible,"loading and schedule");
            SyncNow(f).PerformClick();OpenDetails(id,sub.Title);
            Check(calls==1&&Buttons(f).Length==0,"coalesce loading");
            Shot(f,"loading");
            source.SetResult(new([],"NYAA 来源超时"));
            Pump(()=>SyncNow(f).Enabled);
            Check(Says(f,"查询异常")&&Says(f,"来源超时"),"explicit failure");
            Shot(f,"error");
            source=new();source.SetResult(new([],""));
            SyncNow(f).PerformClick();
            Check(calls==2&&Says(f,"等待新集"),"immediate single-show lookup bypasses cooldown");
            Shot(f,"waiting");
            sub.Dismissed.Add(5);
            SyncNow(f).PerformClick();
            Check(f.Controls.OfType<SoftButton>().Single(b=>b.Text=="选集下载").Enabled,"REQ-086 legacy manual picker reachable without visible sources");
            sub.Dismissed.Remove(5);
            DetailDates=(_,_)=>Task.FromResult(dates);
            SyncNow(f).PerformClick();
            Check(Buttons(f).Length==5&&Buttons(f)[0].EpisodeStatus=="已播无源","no inferred gaps");
            var release=new DirectRelease("测试","[示例发布组] 星空下的约定 01 [1080p][简日双语]",hash,"","magnet:?xt=urn:btih:"+hash,1,200,400000000,4);
            DetailDates=(_,_)=>Task.FromResult(dates.Select(d=>d with{CompleteSeason=true}).ToList());
            source=new();source.SetResult(new([release,release,release with{Episode=31,Hash=new('c',40)}],""));
            state.DownloadsPaused=true;
            int previous=calls;
            SyncNow(f).PerformClick();
            Check(calls==previous&&Says(f,"已暂停")&&!SyncNow(f).Enabled,"REQ-086 paused refresh does not query or submit");
            Shot(f,"paused");
            Buttons(f)[0].PerformClick();
            Check(Buttons(f).Length==5&&Buttons(f)[0].EpisodeStatus=="已暂停"&&qb.AddHashes.Count==0,"pause prevents dispatch after refresh");
            state.DownloadsPaused=false;
            Pump(()=>SyncNow(f).Enabled);
            SyncNow(f).PerformClick();
            Check(Buttons(f).All(b=>b.Text!="第 31 集"),"complete season excludes continuous sequel numbering");
            Check(Buttons(f)[0].EpisodeStatus=="可下载","release becomes actionable");
            Shot(f,"sources");
            var button=Buttons(f)[0];
            qb.AcceptThenTimeout=true;
            button.PerformClick();
            Pump(()=>!directWorking);
            Check(qb.AddHashes.SequenceEqual([hash])&&state.DirectAddIntents.ContainsKey(id+"-1"),"ambiguous add retains intent");
            button.PerformClick();button.PerformClick();
            Pump(()=>!directWorking&&SyncNow(f).Enabled);
            Check(qb.AddHashes.SequenceEqual([hash])&&state.Jobs.ContainsKey(id+"-1")&&button.EpisodeStatus=="下载中"&&Says(f,"已加入下载")&&Says(f,"VLC"),"retry reconciles without double add or System stream");
            Check(sub.LastAttemptUtc>last&&sub.LastError==""&&sub.Baseline==3&&prefs.LatestOnly.Contains(id)&&prefs.ManualThrough[id]==9,"explicit refresh updates scheduler and preserves manual plan");
            Shot(f,"added");
        });
        source=new();
        Inspect(f=>Check(!request.IsCancellationRequested&&Buttons(f).Length==1,"cached job visible before request completes"));
        Check(request.IsCancellationRequested&&!pickingPlayback,"close cancels, picker released");
        var previousCatalogue=new Catalogue(sub){SourceError="before",DatesError="retained"};
        var previousRows=previousCatalogue.Rows;
        using(var abort=new CancellationTokenSource()){
            var pending=LoadCatalogue(sub,previousCatalogue,abort.Token);
            abort.Cancel();
            StreamPump(pending.ContinueWith(_=>{}));
            Check(pending.IsCanceled&&previousCatalogue.Rows==previousRows&&previousCatalogue.SourceError=="before"&&
                previousCatalogue.DatesError=="retained","REQ-086 closing a pending lookup preserves the old catalogue");
        }
        DirectStore.All.Remove(id);
        CheckCandidateReceipt(qb);
    }

    internal static void CheckDetailStream(){
        string id="840000022",name="分片测试",hash=new('a',40);
        string folder=Directory.CreateDirectory(Path.Combine(Host.Root,Feed.FolderName(name))).FullName;
        File.WriteAllBytes(Path.Combine(folder,"video.mkv.!qB"),Fixtures.Mkv(8<<20,256<<10,false));
        var qb=new StreamingDeskQb{Hash=hash,Folder=folder,Present=false,AcceptAdd=true};
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        desk.ShowInTaskbar=false;desk.Opacity=0;desk.Show();desk.clock.Stop();
        desk.Switch(false);desk.prefs.Player="VLC";
        var sub=new DirectSubscription{Id=id,Title=name};
        DirectStore.All[id]=sub;
        var release=new DirectRelease("测试",name,hash,"","magnet:?xt=urn:btih:"+hash,1,350,400000000,5);
        desk.DetailDates=(_,_)=>Task.FromResult(new List<Broadcast>());
        desk.DetailSearch=(_,_)=>Task.FromResult(new SearchResult([release],""));
        string played="";
        desk.PreviewPlayback=url=>played=url;
        using var timer=new System.Windows.Forms.Timer{Interval=100};
        timer.Tick+=(_,_)=>{
            timer.Stop();
            var f=desk.OwnedForms.Single(d=>d.Text=="选集播放");
            var button=f.Controls.OfType<ShelfPanel>().Single().Controls.OfType<SoftButton>().Single();
            button.PerformClick();
            var start=Environment.TickCount64;
            while(!f.Controls.OfType<SoftButton>().Single(b=>b.Name=="detailSync").Enabled){
                Application.DoEvents();
                if(Environment.TickCount64-start>5000)throw new TimeoutException();
            }
            Console.WriteLine(button.AccessibleDescription);
            DesktopTests.Check(qb.Adds==1&&qb.Seq&&qb.First&&played==""&&desk.Streams.Has(hash),"REQ-084 one click adds and waits for verified start");
            qb.States=Fixtures.States(32,Enumerable.Range(0,16).ToArray());
            StreamPump(desk.Streams.TickAsync(desk.tasks));
            DesktopTests.Check(played.StartsWith("http://127.0.0.1:")&&played.Contains(hash),"REQ-084 verified start launches local URL");
            f.Controls.OfType<SoftButton>().Single(b=>b.Name=="detailSync").PerformClick();
            DesktopTests.Check(button.IsDisposed&&f.Tag is SoftButton {IsDisposed:false} selected&&selected.Tag is Episode e&&e.Hash==hash,
                "REQ-084 refresh preserves playback highlight on a live button");
            f.Close();
        };
        timer.Start();
        desk.OpenDetails(id,name);
        desk.Render();
        desk.jobs.Items.Cast<ListViewItem>().Single(i=>i.Name==hash).Selected=true;
        StreamPump(desk.Act("leave"));
        DesktopTests.Check(!qb.Seq&&!qb.First&&qb.Adds==1,"REQ-084 playback exit restores flags");
        desk.CheckDetailRace(sub,hash,qb);
        DirectStore.All.Remove(id);
    }
}
