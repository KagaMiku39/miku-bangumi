using System.Drawing.Imaging;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
static partial class DesktopTests {
    static int passed;
    internal static void Check(bool ok,string label){
        if(!ok)throw new InvalidDataException(label);
        Console.WriteLine("ok "+label);passed++;
    }
    static void RunPlanCases(DirectRelease sample,Transfer t){
        string[] order=["A","B"];
        Check(Desk.DirectPlanScope(order,[]).SetEquals(order),"no selection defaults to all direct subscriptions");
        Check(Desk.DirectPlanScope(order,["rss"]).Count==0,"non-direct selection never expands to all subscriptions");
        Check(Desk.DirectPlanScope(order,["rss","B"]).SetEquals(["B"]),"mixed selection includes only picked direct subscriptions");
        DirectRelease Ep(int n)=>sample with{Episode=n,Hash=n.ToString("x40")};
        DirectRelease Best(IEnumerable<DirectRelease> group)=>group.MaxBy(Desk.DirectUtility)!;
        Job PlanJob(int show,int episode)=>new(show+"-"+episode,"测试",episode,"",episode.ToString("x40"),"");
        string[] priorityQueue=["x",1.ToString("x40"),3.ToString("x40"),"fixed",2.ToString("x40"),6.ToString("x40"),4.ToString("x40"),5.ToString("x40"),11.ToString("x40")];
        var planJobs=new[]{PlanJob(100,1),PlanJob(100,2),PlanJob(100,3),PlanJob(100,4),PlanJob(100,5),PlanJob(100,6),PlanJob(200,11)};
        var planMovable=priorityQueue.ToHashSet();planMovable.Remove("fixed");
        var descFrom3=QueuePriority.OrderShows(priorityQueue,planJobs,planMovable,[("100",3,true)]);
        var ascFrom4=QueuePriority.OrderShows(priorityQueue,planJobs,planMovable,[("100",4,false)]);
        Check(descFrom3.SequenceEqual([3.ToString("x40"),2.ToString("x40"),1.ToString("x40"),"fixed",6.ToString("x40"),5.ToString("x40"),4.ToString("x40"),"x",11.ToString("x40")])&&
            ascFrom4.SequenceEqual([4.ToString("x40"),5.ToString("x40"),6.ToString("x40"),"fixed",1.ToString("x40"),2.ToString("x40"),3.ToString("x40"),"x",11.ToString("x40")])&&
            descFrom3[3]=="fixed"&&descFrom3.Contains("x")&&descFrom3.Contains(11.ToString("x40")),
            "queue reorder starts at chosen episode, cycles in direction, leaves fixed and unrelated slots");
        string[] twoShows=[1.ToString("x40"),4.ToString("x40"),3.ToString("x40"),11.ToString("x40"),2.ToString("x40")];
        var bothShows=QueuePriority.OrderShows(twoShows,planJobs,twoShows.ToHashSet(),[("100",3,true),("200",11,true)]);
        Check(bothShows.SequenceEqual([3.ToString("x40"),11.ToString("x40"),2.ToString("x40"),1.ToString("x40"),4.ToString("x40")]),
            "multiple selected shows are planned in fair rounds while preserving each direction");
        Check(QueuePriority.OrderShows(priorityQueue,planJobs,planMovable,[("999",1,true)]).SequenceEqual(priorityQueue),
            "showing no eligible task leaves the queue untouched");
        var rows=new[]{Ep(0),Ep(10),Ep(11),Ep(12),Ep(12) with{Seeders=60,Hash=new string('b',40)}};
        var fresh=Desk.ChooseEpisodes(rows,Best,after:11);
        Check(fresh.Count==1&&fresh[0].Episode==12&&fresh[0].Seeders==60,"subscription floor and cross-source episode dedup");
        Check(Desk.ChooseEpisodes(rows,Best,after:12).Count==0,"no automatic backfill when no new episode exists");
        Check(Desk.ChooseEpisodes(rows,Best,latestOnly:true).Single().Episode==12,"explicit latest includes post-subscription release");
        Check(Desk.ChooseEpisodes(rows,Best,after:9,latestOnly:true).Single().Episode==12,"latest-only picks newest of several missed updates");
        var all=Desk.ChooseEpisodes(rows,Best);
        Check(all.Select(r=>r.Episode).SequenceEqual(new[]{10,11,12}),"explicit full plan includes old and new episodes");
        // REQ-026: 128 shows, duplicate selections and two skipped episodes per show.
        var bulkIds=Enumerable.Range(0,128).Select(i=>"bulk-"+i).ToArray();
        var bulk=bulkIds.ToDictionary(id=>id,id=>Enumerable.Range(1,82).Select(Ep).ToList());
        var paused=t with{state="pausedDL"};
        var retained=PlanJob(1,82);
        bool BulkSkip(string id,int n)=>n==41?Desk.SkipExisting(null,paused):
            n==82&&Desk.SkipExisting(retained,null);
        var batch=Desk.BuildQueue(bulkIds.Concat(bulkIds),bulk,true,true,new(),BulkSkip);
        var expected=Enumerable.Range(1,81).Reverse().Where(n=>n!=41)
            .SelectMany((n,wave)=>bulkIds.Select(id=>(id,n,wave)));
        Check(batch.Count==10240&&batch.Select(e=>(e.SubscriptionId,e.Episode,e.Wave)).SequenceEqual(expected),
            "REQ-026 10240 queued episodes preserve waves and skip paused and saved jobs");
        var shows=new Dictionary<string,List<DirectRelease>>{{"A",all},{"B",all}};
        bool Skip(string id,int n)=>id=="A"&&n==12||id=="B"&&n==11;
        var q=Desk.BuildQueue(["B","A","A"],shows,true,true,new(),Skip);
        Check(q.Select(e=>(e.SubscriptionId,e.Episode,e.Wave)).SequenceEqual(new[]{("B",12,0),("A",11,0),("B",10,1),("A",10,1)}),"skip completed before ranking and preserve show order");
        var seq=Desk.BuildQueue(["B","A"],shows,false,true,new(){{"A","asc"}},Skip);
        Check(seq.Select(e=>e.Episode).SequenceEqual(new[]{12,10,10,11}),"sequential per-show ascending override");
        Check(Desk.SkipExisting(null,t with{progress=1})&&Desk.SkipExisting(null,t with{state="stoppedDL"})&&
              Desk.SkipExisting(null,t with{state="pausedDL"})&&!Desk.SkipExisting(null,t),"skip completed and separately paused tasks while retaining active transfers");
        var saved=new Job("A-3","A",3,"saved","c","");
        Check(Desk.SkipExisting(saved,null),"cold start retains saved active job when qB task list is not loaded");
        Check(!Desk.PlanSettled(false,saved,null)&&Desk.PlanSettled(false,saved,t with{hash="c",progress=1})&&
              Desk.PlanSettled(false,saved,t with{hash="c",state="pausedDL",progress=.4})&&Desk.PlanSettled(true,null,null),
              "plan waits for active saved job, advances past completed or individually paused job");
        var stalled=new PlanEpisode{SubscriptionId="A",Episode=1,LastProgress=.2};
        var at=new DateTime(2026,12,18,0,0,0,DateTimeKind.Utc);
        Desk.ObservePlanProgress(stalled,t with{state="downloading",progress=.2},at);
        Desk.ObservePlanProgress(stalled,t with{state="downloading",progress=.2},at.AddSeconds(179));
        Check(!stalled.Deferred,"under180s no-progress stays active");
        Desk.ObservePlanProgress(stalled,t with{state="downloading",progress=.2},at.AddSeconds(180));
        Check(stalled.Deferred,"180s active no-progress defers only that episode");
        var queued=new PlanEpisode{SubscriptionId="A",Episode=2};
        Desk.ObservePlanProgress(queued,t with{state="queuedDL",progress=0},at);
        Desk.ObservePlanProgress(queued,t with{state="downloading",progress=.1},at.AddMinutes(10));
        Check(!queued.Deferred,"queue wait never counts as stall");
        var absent=new PlanEpisode();
        Desk.ObservePlanProgress(absent,null,at);
        Desk.ObservePlanProgress(absent,null,at.AddSeconds(179));
        Check(!absent.Deferred,"missing task has a grace period");
        Desk.ObservePlanProgress(absent,null,at.AddMinutes(3));
        Check(absent.Deferred,"missing task yields its wave without another submission");
        var waiting=new PlanEpisode();
        foreach(int m in new[]{0,9,10}) {
            Desk.ObservePlanProgress(waiting,t with{state="queuedDL",progress=0},at.AddMinutes(m));
            Check(waiting.Deferred==(m==10),"queued transfer independent timeout "+m);
        }
        var delayed=new PlanEpisode{Hash="a",SubscriptionId="1"};
        var plan=new DirectPlanState{Queue=[delayed,new(){Wave=1,Hash="b",SubscriptionId="1"}]};
        foreach(int seconds in new[]{30,120,300}){
            Desk.RetryPlanItem(plan,delayed,at);
            Check(plan.Queue.Last()==delayed&&delayed.Wave>1&&!delayed.Failed&&delayed.RetryUtc==at.AddSeconds(seconds),
                "retry yields and backs off "+seconds);
            plan=System.Text.Json.JsonSerializer.Deserialize<DirectPlanState>(System.Text.Json.JsonSerializer.Serialize(plan))!;
            delayed=plan.Queue.Last();
        }
        Desk.RetryPlanItem(plan,delayed,at);
        Check(delayed.Failed&&delayed.Attempts==4,"bounded retries survive restart");
        var erred=new PlanEpisode{SubscriptionId="A",Episode=3};
        Desk.ObservePlanProgress(erred,t with{state="error",progress=.4},at);
        Check(erred.Deferred,"terminal qB error defers instead of blocking wave");
    }

    [STAThread]
    static void Main(string[] args){
        if(args is ["--recovery","96dpi"] or ["--collection-ui","96dpi"] or ["--history","96dpi"] or ["--archive","96dpi"] or ["--clear-ui","96dpi"] or ["--network-preview","96dpi"] or ["--subtitle-ui","96dpi"]){
            Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
        }else ApplicationConfiguration.Initialize();
        // Keep unattended test failures on stderr instead of a modal dialog.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        var root=Directory.CreateTempSubdirectory("Miku-Desktop-").FullName;
        string? cache=args.Length==1?Path.GetFullPath(args[0]):null;
        Console.WriteLine(root);Directory.SetCurrentDirectory(root);
        if(args.Length==0){
            var prev=Directory.GetCurrentDirectory();
            try{
                Directory.SetCurrentDirectory(Directory.CreateDirectory("portable").FullName);
                const string fixtureIni=@"qb\profile\qBittorrent\config\qBittorrent.ini";
                Directory.CreateDirectory(Path.GetDirectoryName(fixtureIni)!);
                File.WriteAllText("qb.key","fixture");
                File.WriteAllText(fixtureIni,"[GUI]\r\nStartUpWindowState=Normal\r\n[Other]\r\nValue=1");
                Host.BackgroundEngine(()=>false);
                var quiet=File.ReadAllText(fixtureIni);
                Check(quiet=="[GUI]\r\nNotifications\\Enabled=false\r\nStartUpWindowState=Hidden\r\n[Other]\r\nValue=1\r\n[Preferences]\r\nAdvanced\\updateCheck=false\r\n","portable notifications quiet by default");
                Host.BackgroundEngine(()=>false);
                Check(File.ReadAllText(fixtureIni)==quiet,"portable migration is idempotent");
                var explicitOn="[GUI]\nNotifications\\Enabled=true\n[Preferences]\nAdvanced\\updateCheck=false\n";
                File.WriteAllText(fixtureIni,explicitOn);
                Host.BackgroundEngine(()=>false);
                Check(File.ReadAllText(fixtureIni)==explicitOn,"preserve explicit desktop alerts");
                const string disabled="Advanced\\updateCheck=false";
                foreach(var old in new[]{"","Advanced\\updateCheck=true\n",disabled+"\n"}){
                    const string head="[GUI]\nNotifications\\Enabled=true\nAdvanced\\updateCheck=true\n[Preferences]\n";
                    const string tail="General\\Locale=zh_CN\n[Other]\nAdvanced\\updateCheck=true";
                    File.WriteAllText(fixtureIni,head+old+tail);
                    Host.BackgroundEngine(()=>false);
                    Check(File.ReadAllText(fixtureIni)==head+disabled+"\n"+tail,"disable only the portable preferences update check");
                }
                File.WriteAllText(fixtureIni,"[Preferences]\r\nOther=测试\r\nAdvanced\\updateCheck = true");
                Host.BackgroundEngine(()=>false);
                Check(File.ReadAllText(fixtureIni)=="[Preferences]\r\nOther=测试\r\n"+disabled,"portable preferences without GUI or final newline");
                const string enabled="[Preferences]\nAdvanced\\updateCheck=true";
                File.WriteAllText(fixtureIni,enabled);
                Check(!Host.BackgroundEngine(()=>true)&&File.ReadAllText(fixtureIni)==enabled,"leave a running portable engine alone");
                int probes=0;
                Check(!Host.BackgroundEngine(()=>++probes>1)&&File.ReadAllText(fixtureIni)==enabled&&
                    !Directory.EnumerateFiles(Path.GetDirectoryName(fixtureIni)!,"*.tmp").Any(),"abort replacement if engine starts during preparation");
                bool prompt=true;
                if(Host.BackgroundEngine(()=>false)){
                    // Controlled startup probe mirrors qB's default-on Preferences read.
                    var prefs=File.ReadLines(fixtureIni).SkipWhile(l=>l!="[Preferences]").Skip(1).TakeWhile(l=>!l.StartsWith('['));
                    prompt=!prefs.Contains(disabled);
                }
                Check(!prompt&&File.ReadAllText("qb.key")=="fixture","portable restart sees update checks disabled without changing the key");
                Directory.SetCurrentDirectory(Directory.CreateDirectory("redirected").FullName);
                var target=Directory.CreateDirectory("outside").FullName;
                var link=Directory.CreateDirectory(Path.GetDirectoryName(fixtureIni)!).FullName;
                var outsideIni=Path.Combine(target,"qBittorrent.ini");
                File.WriteAllText("qb.key","fixture");
                File.WriteAllText(outsideIni,enabled);
                Check(PlaybackPath.CreateJunction(link,target),"test redirects embedded config outside the profile");
                try{
                    bool rejected=false;
                    try{Host.BackgroundEngine(()=>false);}catch(IOException){rejected=true;}
                    Check(rejected&&File.ReadAllText(outsideIni)==enabled,"refuse to edit a redirected profile");
                }finally{Directory.Delete(link);}
            }finally{Directory.SetCurrentDirectory(prev);}
        }
        var fixture=Directory.CreateDirectory("eviction");
        var keep=Path.GetFullPath("eviction/3.jpg");
        foreach(string name in new[]{"1","2","3","personal"})File.WriteAllBytes("eviction/"+name+".jpg",new byte[8]);
        File.SetLastWriteTimeUtc("eviction/1.jpg",DateTime.UtcNow.AddDays(-2));
        File.SetLastWriteTimeUtc(keep,DateTime.UtcNow.AddDays(-3));
        Covers.Sweep(fixture,keep,16);
        Check(!File.Exists("eviction/1.jpg")&&File.Exists("eviction/2.jpg")&&File.Exists(keep)&&File.Exists("eviction/personal.jpg"),"cache evicts only old numeric thumbnails");
        foreach(var jpg in Directory.GetFiles(AppContext.BaseDirectory,"miku*.jpg"))File.Copy(jpg,Path.GetFileName(jpg));
        foreach(var ico in Directory.GetFiles(AppContext.BaseDirectory,"miku*.ico"))File.Copy(ico,Path.GetFileName(ico));
        Check(Host.ChooseRoot().EndsWith("Anime")&&Path.IsPathFullyQualified(Host.ChooseRoot()),"new Windows profile");
        File.WriteAllText("library.path",Path.Combine(root,"测试 路径","Anime"));
        Host.Configure();
        if(args is ["--watch-ui"]){
            Desk.ExerciseWatch();
            Console.WriteLine($"Watch UI tests passed {passed}");
            return;
        }
        if(args is ["--detail-ui"]){
            var detailQb=new DirectAddQb();
            using var detailHttp=new HttpClient(detailQb){BaseAddress=new Uri("http://fake.invalid/")};
            using var probe=new Desk(new Downloader(detailHttp,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
            probe.CheckDetails(detailQb);
            Desk.CheckDetailStream();
            Console.WriteLine($"Detail UI tests passed {passed}");
            return;
        }
        if(args is ["--stream-picker"]){
            Desk.ExerciseStreamingDesk();
            return;
        }
        if(args is ["--subtitle-speech",var audio,var subtitles]){
            var frames=Timing.Speech(audio,default);
            var voice=Timing.VoiceFit(frames,File.ReadAllBytes(subtitles),default);
            Console.WriteLine($"Speech frames {frames.Length}, fit {voice}");
            Check(voice is {Reliable:true}&&Math.Abs(voice.ShiftMs-160+2000)<=300,"speech fixture delayed by two seconds");
            return;
        }
        if(args is ["--history"] or ["--history","96dpi"]){
            using var probe=new Desk(false,true);
            probe.CheckHistory();
            Console.WriteLine($"History tests passed {passed}");return;
        }
        if(args is ["--archive"] or ["--archive","96dpi"]){
            using var probe=new Desk(false,true);
            probe.CheckArchive();
            Console.WriteLine($"Archive tests passed {passed}");return;
        }
        if(args is ["--sync-latency"]){
            using var probe=new Desk(false,true);
            probe.CheckTodayOrder();
            probe.CheckSyncLatency();
            probe.ExercisePhase54MultiSourceSync();
            probe.ExercisePhase54SyncFailureIsolation();
            probe.ExercisePhase54DailyCatchup();
            probe.ExercisePhase54FullSeasonBatch();
            probe.ExercisePhase54EpisodePickerBatch();
            return;
        }
        if(args is ["--sync-restore"]){
            RunEp1RepairCases();
            var poll086=new PlanPoll{Queue=[]};
            using var http086=new HttpClient(poll086){BaseAddress=new Uri("http://fake.invalid/")};
            using var desk086=new Desk(new Downloader(http086,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
            desk086.ExerciseEp1Repair(poll086);
            Console.WriteLine($"Sync restore passed {passed}");
            return;
        }
        if(args is ["--clear-ui"] or ["--clear-ui","96dpi"]){
            using var probe=new Desk(false,true);
            probe.CheckClearUI();
            return;
        }
        if(args is ["--subtitle-ui"] or ["--subtitle-ui","96dpi"]){
            using var probe=new Desk(false,true);
            probe.CheckSubtitleDialog();
            Console.WriteLine($"Subtitle UI tests passed {passed}");
            return;
        }
        if(args is ["--subtitle-check"]){
            SubtitleCases().GetAwaiter().GetResult();
            Console.WriteLine($"Subtitle tests passed {passed}");
            return;
        }
        if(args is ["--opening-check","first" or "background"]){
            var watch=System.Diagnostics.Stopwatch.StartNew();
            using var openingProbe=new Desk(args[1]=="background",true);
            openingProbe.CheckOpening(args[1],watch);
            return;
        }
        if(args is ["--notice-check"]){
            using var probe=new Desk(false,true);
            probe.ExerciseNotices();Desk.ExerciseManualRecord();
            Desk.ExercisePlaybackPriority();
            return;
        }
        if(args is ["--search-feedback"]){
            using var probe=new Desk(false,true);
            probe.ExerciseSearchFeedback();
            return;
        }
        if(args is ["--collection-ui"] or ["--collection-ui","96dpi"]){
            using var probe=new Desk(false,true);
            probe.ExerciseCollectionPreview();
            return;
        }
        if(args is ["--collection-check"]){
            CollectionCases().GetAwaiter().GetResult();
            Console.WriteLine($"Collection tests passed {passed}");
            return;
        }
        if(args is ["--float-status"]){
            using var probe=new Desk(false,true);
            probe.ExerciseFloatTheme();
            Console.WriteLine($"Float tests passed {passed}");
            return;
        }
        if(args is ["--alias-check"]){
            RunAliasCases().GetAwaiter().GetResult();
            Console.WriteLine($"Alias tests passed {passed}");
            return;
        }
        if(args is ["--network-preview"] or ["--network-preview","96dpi"]){
            using var deskProbe=new Desk(false,true);
            deskProbe.CheckNetworkDialog();
            return;
        }
        if(args is ["--library-check"]){
            using var libraryHttp=new HttpClient(new PlanPoll{Queue=[]}){BaseAddress=new Uri("http://fake.invalid/")};
            using var libraryDesk=new Desk(new Downloader(libraryHttp,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
            libraryDesk.ExerciseLibraryBatchManage();
            Console.WriteLine($"Library tests passed {passed}");
            return;
        }
        if(args is ["--recovery",_]){
            Desk.CheckRecovery();
            Console.WriteLine($"Recovery passed {passed}");
            return;
        }
        if(args is ["--pause-check"]){
            Desk.ExercisePauseConsistency();
            Console.WriteLine($"Pause tests passed {passed}");
            return;
        }
        if(args is ["--sidebar-check"]){
            using var deskProbe=new Desk(false,true);
            deskProbe.CheckSidebar();
            return;
        }
        if(args is ["--drag-check"]){
            using var deskProbe=new Desk(false,true);
            deskProbe.CheckRepeatDrag();
            return;
        }
        if(args is ["--theme-record"] or ["--theme-preview"] or ["--page-record"]){
            using var preview=new Desk(false,true);
            preview.PreviewTheme(args[0]!="--theme-preview",args[0]=="--page-record");
            return;
        }
        Host.InitializeEngine();
        var port=Host.Port;Host.Configure();
        Check(Host.Root.StartsWith(root)&&Directory.Exists(Host.Root)&&port==Host.Port&&port>=1024,"isolated library and port");
        var ini=File.ReadAllText(@"qb\profile\qBittorrent\config\qBittorrent.ini");
        Check(ini.ReplaceLineEndings("\n").Contains("[Preferences]\nAdvanced\\updateCheck=false\n")&&ini.Contains(@"Notifications\Enabled=false"),"fresh portable profile disables update checks and notifications");
        var key=Feed.Secret("qb.key");
        Check(key.Length==64&&!ini.Contains(key)&&!Encoding.UTF8.GetString(File.ReadAllBytes("qb.key")).Contains(key),"DPAPI key");
        Check(ini.Contains("Address=127.0.0.1")&&ini.Contains("LocalHostAuth=true")&&ini.Contains("CSRFProtection=true"),"loopback auth");
        Check(ini.Contains("PortForwardingEnabled=false")&&ini.Contains("UseUPnP=false")&&
              ini.Contains(@"Session\MaxConnections=200")&&ini.Contains(@"Session\MaxConnectionsPerTorrent=40")&&
              ini.Contains(@"Session\MaxUploads=8")&&ini.Contains(@"Session\MaxUploadsPerTorrent=2"),
              "new-install network guardrails are written only with a fresh profile");
        try{Host.InitializeEngine();throw new Exception("key replaced");}catch(IOException){}
        Check(Feed.Secret("qb.key")==key,"existing profile unchanged");
        string hash=new('a',40);
        foreach(var bad in new[]{"all","",hash+"|all","x"+hash[1..]}){
            try{Downloader.Hashes([bad]);throw new Exception("hash accepted");}catch(InvalidDataException){}
        }
        Check(Downloader.Hashes([hash,hash])==hash,"restrict task actions");
        var t=new Transfer(hash,"a","downloading",.5,31,"","",30);
        var gardenRows=Desk.ParseGarden("测试番",Encoding.UTF8.GetBytes("""
            {"resources":[
              {"title":"[Test] 测试番 [02] [1080p] [简体]","type":"动画","size":123456,"magnet":"magnet:?xt=urn:btih:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA&tr=https://invalid.example"},
              {"title":"[Test] 测试番 [03] [2160p] [简体]","type":"动画","size":123456,"magnet":"magnet:?xt=urn:btih:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"},
              {"title":"[Test] 其他番 [02] [1080p] [简体]","type":"动画","size":123456,"magnet":"magnet:?xt=urn:btih:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"}]}
            """));
        Check(gardenRows.Count==1&&gardenRows[0].Episode==2&&gardenRows[0].Magnet=="magnet:?xt=urn:btih:"+new string('0',40),"garden strips extra parameters and excludes wrong title or resolution");
        var original=gardenRows.Single() with{Source="NYAA",Seeders=31};
        Check(Desk.MergeReleases([gardenRows[0],original]).Single()==original,"cross-provider duplicate keeps swarm metadata");
        RunPlanCases(original,t);
        RunEp1RepairCases();
        List<string> sorted=["A","hidden","B","C"];
        Desk.MovePlanRow(sorted,["A","B","C"],0,2);
        Check(sorted.SequenceEqual(["B","hidden","C","A"]),"plan move keeps hidden slots");
        Desk.MovePlanRow(sorted,["B","C","A"],2,0);
        Check(sorted.SequenceEqual(["A","hidden","B","C"]),"reverse plan move");
        File.WriteAllText("bangumi-info.json",System.Text.Json.JsonSerializer.Serialize(
            new Dictionary<string,BangumiSubject>{{"测试乙",new(){Id=42,NameCn="测试乙",VerifiedAnime=true}}}));
        Check(!BangumiInfo.Matches("测试 第二季",new(){Id=3,NameCn="测试"})&&
            !BangumiInfo.Matches("测试",new(){Id=0,NameCn="测试"})&&
            BangumiInfo.Matches("测试",new(){Id=3,Name="测试"}),"details require matching title and positive ID");
        RunAliasCases().GetAwaiter().GetResult();
        RunPackOrderCases();
        RunPlaybackPathCases();
        ExerciseDownloaderSessionRefresh().GetAwaiter().GetResult();
        ExerciseDownloaderAuthRefreshAdds().GetAwaiter().GetResult();
        ExerciseDownloaderMutationNoReplay().GetAwaiter().GetResult();
        ExerciseFeedNetworkFallbacks().GetAwaiter().GetResult();
        ExerciseDownloaderReadRetryBoundaries().GetAwaiter().GetResult();
        RunSwitchCases().GetAwaiter().GetResult();
        Check(new LibraryPrefs().SimplifiedFloor==3&&new LibraryPrefs{SimplifiedFloor=4}.SimplifiedFloor==3,"safe default on absent and invalid thresholds");
        ExerciseLibraryPrefsRecovery();
        ExerciseModeConfigRecovery();
        ExerciseStateFirstSaveBackup();
        ExerciseDirectStoresFirstSaveBackup();
        ExercisePersistedNullFields();
        ExerciseStateNullFields();
        ExerciseDirectShadowNullEntries();
        ExerciseLibraryPrefsBackupAndNulls();
        ExerciseModeConfigBackupAndCorruption();
        ExerciseStateBackupRepairAndNullCollections();
        ExerciseDirectStoresBackupRepairAndBothCorrupt();
        foreach(int limit in new[]{2,3,5}){
            Check(!DirectSpeeds.Beats(limit,16,2,limit)&&!DirectSpeeds.Beats(limit,16,1,limit),"inclusive simplified floor "+limit);
        }
        Check(DirectSpeeds.Beats(2,3,2,3)&&!DirectSpeeds.Beats(2.2,3.29,2,3),"bilingual gain at least 50 percent");
        Check(DirectSpeeds.Beats(2,4,1,3)&&!DirectSpeeds.Beats(2,3.99,1,3),"traditional gain at least double");
        Check(!DirectSpeeds.Beats(.2,1.19,2,3)&&!DirectSpeeds.Beats(.2,1.19,1,3)&&DirectSpeeds.Beats(.2,1.2,1,3)&&
            !DirectSpeeds.Beats(0,null,2,3),"absolute gain required and no inferred speed");
        var live=new DirectSpeeds("live-speed.json");
        var langs=new[]{"简体","简日","繁体"};
        var samples=langs.Select((lang,i)=>new Job("t"+i,"测试",2,"[Team] 测试 [02] [1080p] ["+lang+"]","s"+i,"")).ToArray();
        var languageOptions=samples.Select((j,i)=>original with{Title=j.Title,Score=300-100*i,Hash=j.Hash,Seeders=5+200*i}).ToArray();
        Check(live.Pick(languageOptions,3)==languageOptions[0],"cold seeder counts cannot prove a MiB/s gain");
        var dual=languageOptions[1] with{Source="NYAA",Seeders=135,Size=329L<<20};
        var traditional=languageOptions[2] with{Source="NYAA",Seeders=405,Size=332L<<20};
        Check(Desk.DirectUtility(dual)<Desk.DirectUtility(traditional)&&live.Pick([traditional,dual],3)==dual,
            "cold pick saturates large tracker counts, switch scale unchanged");
        Check(live.Pick([dual with{Seeders=1},traditional with{Seeders=10}],3).Hash==traditional.Hash,
            "sparse swarms retain a meaningful advantage");
        Check(Desk.InitialUtility(dual with{Seeders=int.MaxValue})>Desk.InitialUtility(dual)&&
            double.IsFinite(Desk.InitialUtility(dual with{Seeders=-1})),"bounded score remains monotone and finite");
        void SampleAt(long ms,long bias=0,int dlLimit=0){
            var q=samples.Select((j,i)=>t with{hash=j.Hash,dl_limit=dlLimit,dlspeed=1,
                downloaded=(ms*(2+i)+bias)*1048576/1000}).ToDictionary(x=>x.hash);
            live.Observe(samples,q,ms);
        }
        for(int ms=0;ms<30000;ms+=4000)SampleAt(ms);
        Check(live.Live("s0",28000)==null,"wait for full 30 seconds");
        SampleAt(32000);
        Check(live.Live("s0",32000)==2&&live.Live("s0",43000)==null,"interpolated average and stale sample expiry");
        var replay=new DirectSpeeds("live-speed.json");
        Check(replay.Pick(languageOptions,2)==languageOptions[0]&&replay.Pick(languageOptions,3)==languageOptions[2]&&
            replay.Pick(languageOptions.Take(2),5)==languageOptions[1],"saved 30-second rates override instantaneous observations");
        var small=languageOptions[0] with{Size=180L<<20};
        var big=languageOptions[1] with{Size=720L<<20,Score=300};
        Check(replay.Pick([small,big],3)==small,"same language shorter measured ETA beats peak rate");
        Check(replay.Pick([small,big with{Sidecar=true,Score=200}],3)==small,"larger sidecar must finish faster");
        SampleAt(44000);
        Check(live.Live("s0",44000)==null,"poll gap discards sample");
        for(int ms=48000;ms<=76000;ms+=4000)SampleAt(ms);
        SampleAt(77000,-10000);
        Check(live.Live("s0",77000)==null,"counter regression resets baseline");
        SampleAt(78000,0,100);
        Check(live.Live("s0",78000)==null,"per-task speed limit ignored");
        var recent=DateTime.UtcNow.AddMinutes(-1);
        var measured=new Dictionary<string,DirectSpeeds.Sample>{
            ["m1"]=new("team",1,recent,3,1,recent),["m2"]=new("team",1,recent,3,2,recent),
            ["m3"]=new("team",1,recent,3,20,recent),["m4"]=new("team",1,recent,2,10,recent),
            ["m5"]=new("team",1,recent,2,10,recent),["m6"]=new("team",1,recent,2,10,recent.AddDays(-8))};
        File.WriteAllText("history-test.json",System.Text.Json.JsonSerializer.Serialize(measured));
        var groupHistory=new DirectSpeeds("history-test.json");
        Check(groupHistory.Estimate(languageOptions[0])==2&&groupHistory.Estimate(languageOptions[1])==null,
            "median needs three recent independent transfers from the same group and language");
        live.Interrupt();
        Check(live.Live("s0",78000)==null,"pause clears active window");
        var speed=new DirectSpeeds("test-rates.json");
        var sampleJobs=new[]{new Job("1-1","series",1,"[Test] title","a",""),new Job("1-2","series",2,"[Test] title","b",""),new Job("1-3","series",3,"[Test] title","c","")};
        var transfers=sampleJobs.ToDictionary(j=>j.Hash,j=>t with{hash=j.Hash,dlspeed=9*1048576});
        for(int i=0;i<8;i++)speed.Observe(sampleJobs.Take(1),transfers);
        Check(speed.Bonus("[Test] next")==0,"one transfer cannot bias a group");
        var restoredSpeed=new DirectSpeeds("test-rates.json");
        Check(restoredSpeed.Bonus("【TEST】next")==0,"two transfers are not enough to bias a group");
        for(int i=0;i<8;i++)speed.Observe(sampleJobs,transfers);
        double expected=4.0*3/8.0;
        Check(Math.Abs(new DirectSpeeds("test-rates.json").Bonus("【TEST】next")-expected)<1e-9&&speed.Bonus("[Other] next")==0,"three robust full-speed transfers give bounded, persisted group bonus");
        var shadow=new DirectShadow("test-shadow.json");
        var shadowJob=sampleJobs[0];var shadowAt=new DateTime(2026,12,18,12,0,0,DateTimeKind.Utc);
        Transfer Track(long downloaded,long speed,double progress=.1,string state="downloading")=>
            t with{hash=shadowJob.Hash,state=state,progress=progress,downloaded=downloaded,dlspeed=speed};
        shadow.Observe([shadowJob],new Dictionary<string,Transfer>{{shadowJob.Hash,Track(0,0)}},shadowAt);
        shadow.Observe([shadowJob],new Dictionary<string,Transfer>{{shadowJob.Hash,Track(3145728,1048576)}},shadowAt.AddSeconds(3));
        shadow.Observe([shadowJob],new Dictionary<string,Transfer>{{shadowJob.Hash,Track(3145728,0)}},shadowAt.AddSeconds(6));
        var outcome=shadow.Outcomes[shadowJob.Hash];
        Check(outcome.Bytes==3145728&&Math.Abs(outcome.ActiveSeconds-6)<1e-6&&Math.Abs(outcome.ZeroSeconds-3)<1e-6&&Math.Abs(outcome.FirstByteMs-3000)<1e-6,
            "shadow records byte delta, zero-speed seconds and first-byte latency without changing scoring");
        shadow.Observe([shadowJob],new Dictionary<string,Transfer>{{shadowJob.Hash,Track(6291456,0,1)}},shadowAt.AddSeconds(9));
        Check(outcome.Result=="complete"&&outcome.Bytes==6291456&&new DirectShadow("test-shadow.json").Outcomes[shadowJob.Hash].Result=="complete",
            "shadow settles completed fast transfer and persists outcome");
        Check(speed.Bonus(shadowJob.Title)==new DirectSpeeds("test-rates.json").Bonus(shadowJob.Title),"shadow observations never alter ranking history");
        var autoJob=shadowJob with{Origin=JobOrigin.AutoFollow};
        var zeroSeen=new DirectShadow.Outcome{Result="active",Bytes=0,FirstByteMs=-1,ZeroSeconds=120};
        var zeroTask=Track(0,0) with{progress=0,state="downloading"};
        Check(!DirectSwitchPolicy.CanSwitch(false,autoJob,zeroTask,zeroSeen,false,false,false,0,false)&&
              DirectSwitchPolicy.CanSwitch(true,autoJob,zeroTask,zeroSeen,false,false,false,0,false)&&
              !DirectSwitchPolicy.CanSwitch(true,autoJob,zeroTask with{downloaded=1},zeroSeen,false,false,false,0,false)&&
              !DirectSwitchPolicy.CanSwitch(true,autoJob with{Origin=JobOrigin.ManualMagnet},zeroTask,zeroSeen,false,false,false,0,false)&&
              !DirectSwitchPolicy.CanSwitch(true,autoJob,zeroTask,zeroSeen,false,false,false,1,false)&&
              !DirectSwitchPolicy.CanSwitch(true,autoJob,zeroTask,zeroSeen,true,false,false,0,false),
              "B0 auto-switch requires explicit opt-in, auto-follow direct job, active zero-byte 120s, and no prior attempt");
        var weakJob=sampleJobs[1];var weakShadow=new DirectShadow("test-weak-shadow.json");
        for(int i=0;i<=32;i++)weakShadow.Observe([weakJob],new Dictionary<string,Transfer>{{weakJob.Hash,t with{hash=weakJob.Hash,state="downloading",progress=.1,downloaded=0,dlspeed=0}}},shadowAt.AddSeconds(3*i));
        var weakReview=weakShadow.WeakForReview(shadowAt.AddSeconds(100)).ToArray();
        Check(weakReview.Length==1&&weakReview[0].Hash==weakJob.Hash&&weakReview[0].AdviceCount==1&&
            !weakShadow.WeakForReview(shadowAt.AddSeconds(101)).Any(),"only sustained sub-0.1MiB/s shadow task is selected for spaced read-only re-query");
        var release=new DirectRelease("test","a","a","","",1,300,1,5);
        Check(Desk.DirectUtility(release with{Source="NYAA"})>Desk.DirectUtility(release with{Source="NYAA",Score=100})&&
            Desk.DirectUtility(release with{Source="NYAA",Seeders=5})<Desk.DirectUtility(release with{Source="NYAA",Seeders=20,Score=100}),
            "same swarm favours Simplified; healthy bilingual swarm outranks a thin Simplified swarm");
        Check(Desk.DirectUtility(release with{Source="NYAA"})>Desk.DirectUtility(release with{Source="AnimeGarden"})&&
            Desk.DirectUtility(release with{Source="NYAA",Size=600L<<20})>Desk.DirectUtility(release with{Source="NYAA",Size=1200L<<20}),
            "known swarm beats unknown source and smaller 1080p release wins source tie");

        Check(Desk.ShouldResume(t,[hash])&&Desk.ShouldResume(t with{state="stoppedDL"},[hash])&&
             !Desk.ShouldResume(t,[])&&!Desk.ShouldResume(t with{progress=1},[hash]),"delayed stop and manual stop");
        Check(Desk.LoginResume(true,true,true)&&!Desk.LoginResume(false,true,true)&&!Desk.LoginResume(true,false,true)&&!Desk.LoginResume(true,true,false),"login resume requires startup and global pause");
        var coldQueue=Enumerable.Range(0,15).Select(n=>t with{state=n<12?"downloading":"queuedDL",dlspeed=5000}).ToArray();
        long since=-1;
        Check(SlotPolicy.Starved(coldQueue,ref since,5000)==0&&SlotPolicy.Starved(coldQueue,ref since,34999)==0&&SlotPolicy.Starved(coldQueue,ref since,35000)==2,"slow startup adds two bounded slots after 30s");
        Check(SlotPolicy.Starved(coldQueue.Select(a=>a with{dlspeed=500000}),ref since,45000)==0&&since<0,"healthy throughput resets acceleration");
        Check(PosterSources.Key("测试！ 第二季")==PosterSources.Key("测试 第２季")&&PosterSources.Key("测试 第二季")!=PosterSources.Key("测试 第一季"),"poster match tolerates punctuation but preserves seasons");
        var json="""[{"items":[{"name_cn":"星空","images":{"common":"http://lain.bgm.tv/pic/cover/c/ab/cd/123_abc.jpg"}},{"name_cn":"恶意","images":{"common":"https://lain.bgm.tv.evil.invalid/pic/cover/c/ab/cd/123_abc.jpg"}}]}]""";
        var pics=PosterSources.Bangumi(Encoding.UTF8.GetBytes(json));
        Check(pics.Count==1&&pics["星空"].Host=="lain.bgm.tv","only exact trusted image hosts");
        string WikiRow(string id)=>"<div class=\"div_date\"><img data-src=\"https://i0.hdslb.com/bfs/new_dyn/"+id+".jpg\"><td class=\"date_title_\">星空</td>";
        var row1=WikiRow(new string('a',40));
        Check(PosterSources.Wiki(row1).Count==1&&PosterSources.Wiki(row1+WikiRow(new string('b',40))).Count==0,"ambiguous wiki cover is skipped");
        if(Environment.GetEnvironmentVariable("MIKU_POSTER_SAMPLE") is string dataset){
            var wiki=PosterSources.Wiki(File.ReadAllText(Path.Combine(dataset,"yuc.html")));
            var bg=PosterSources.Bangumi(File.ReadAllBytes(Path.Combine(dataset,"calendar.json")));
            var shows=Seasons.Parse(File.ReadAllText(Path.Combine(dataset,"season.html")));
            var titles=shows.Select(a=>PosterSources.Key(a.Name)).GroupBy(k=>k).Where(g=>g.Count()==1).Select(g=>g.Key).ToArray();
            Console.WriteLine($"poster coverage: total {shows.Count}, wiki {titles.Count(wiki.ContainsKey)}, bgm {titles.Count(bg.ContainsKey)}, combined {titles.Count(t=>wiki.ContainsKey(t)||bg.ContainsKey(t))}");
        }
        var history=new Dictionary<string,SlowCredit>();
        var stalled=Enumerable.Range(1,5).Select(i=>t with{hash=i.ToString(),state="stalledDL",dlspeed=0}).ToArray();
        int qualified=0;
        for(long now=0;now<90000;now+=3000)qualified=SlotPolicy.Observe(history,stalled,now);
        Check(qualified==0,"slow credit waits for 90 seconds");
        qualified=SlotPolicy.Observe(history,stalled,90000);
        Check(qualified==3,"slow slots are bounded to three");
        for(long now=93000;now<=180000;now+=3000)SlotPolicy.Observe(history,stalled,now);
        var fast=stalled.Select(x=>x with{dlspeed=500000}).ToArray();
        for(long now=183000;now<=357000;now+=3000)qualified=SlotPolicy.Observe(history,fast,now);
        Check(qualified==3,"a temporary speed recovery keeps slow credit");
        for(long now=360000;now<=366000;now+=3000)qualified=SlotPolicy.Observe(history,fast,now);
        Check(qualified==0,"sustained recovery releases slow credit");
        history.Clear();var one=stalled.Take(1).ToArray();
        for(long now=0;now<=120000;now+=3000){
            var probe=now>0&&now%30000==0?one.Select(x=>x with{dlspeed=50000}).ToArray():one;
            qualified=SlotPolicy.Observe(history,probe,now);
        }
        Check(qualified==1,"short speed bursts do not reset slow credit");
        var queue=Enumerable.Range(1,13).Select(i=>t with{hash=i.ToString(),dlspeed=i==1?0:500000,state=i==13?"queuedDL":"downloading"}).ToArray();
        history.Clear();
        for(long now=0;now<=90000;now+=3000)qualified=SlotPolicy.Observe(history,queue,now);
        Check(qualified==1&&SlotPolicy.DesiredSlots(history,queue)==1,"one extra slot for a stalled task with backlog");
        queue[12]=queue[12] with{state="downloading"};
        for(long now=93000;now<=96000;now+=3000)qualified=SlotPolicy.Observe(history,queue,now);
        Check(SlotPolicy.DesiredSlots(history,queue)==1,"a promoted task keeps its slot");
        SlotPolicy.Observe(history,queue.Skip(1).ToArray(),99000);
        Check(SlotPolicy.DesiredSlots(history,queue.Skip(1).ToArray())==0,"no extra slot after the stalled task leaves");
        string row="""<li><span data-src="/images/Bangumi/202610/ab01.jpg?width=400"></span><a href="/Home/Bangumi/23" title="完整 &amp; 番名">简称</a></li>""";
        var parsed=Seasons.Parse("<div data-dayofweek=\"7\">"+row+"<div data-dayofweek=\"0\">"+row+row+row.Replace("/23","/24")+row.Replace("/23","/bad"));
        Check(parsed.Count==2&&parsed[0].Day==7&&parsed[0].Name=="完整 & 番名","unique by id, full title, Sunday, same names");
        Check(parsed[0].Cover=="/images/Bangumi/202610/ab01.jpg"&&!Covers.ValidCover("//bad/path.jpg"),"Mikan image path");
        Check(Seasons.Endpoint(202610).EndsWith("year=2026&seasonStr=%E7%A7%8B"),"Mikan autumn");
        if(Environment.GetEnvironmentVariable("MIKU_SAMPLE") is string sample){
            foreach(string filename in new[]{"202504","202601","202607","202610"}){
                var rows=Seasons.Parse(File.ReadAllText(Path.Combine(sample,"mikan-"+filename+".html")));
                Console.WriteLine($"{filename} total={rows.Count} covers={rows.Count(a=>a.Cover!="")} weekdays={rows.Select(a=>a.Day).Distinct().Count()}");
                Check(rows.Count>5&&rows.Select(x=>x.Id).Distinct().Count()==rows.Count&&rows.Select(a=>a.Day).Distinct().Count()>=7,"calendar data");
                if(filename=="202610"){
                    var tue=rows.Where(x=>x.Day==2).ToList();
                    Check(tue.Single(x=>x.Id=="4082").Name.Contains("Dark Machine"),"Dark Machine");
                    Check(tue.Single(x=>x.Id=="4058").Name.Contains("乱世千金"),"Mikan full title");
                    Console.WriteLine($"Tuesday unique {tue.Count}");
                }
            }
        }
        if(Environment.GetEnvironmentVariable("MIKU_LIVE_CALENDAR")=="1"){
            Feed.PreferMirror=true;
            var (rows,offline)=Seasons.Read(202610,CancellationToken.None).GetAwaiter().GetResult();
            Check(!offline&&rows.Count>20,"live Mikan calendar");
            var example=rows.Single(a=>a.Id=="4058");
            using var img=Covers.Load(example.Id,example.Cover).GetAwaiter().GetResult();
            Check(img?.Height>0,"live Mikan poster");
            Feed.PreferMirror=false;
        }
        if(Environment.GetEnvironmentVariable("MIKU_BENCH_CALENDAR")=="1"&&cache!=null){
            Directory.CreateDirectory("covers");
            var sampleFiles=Directory.GetFiles(cache,"*.jpg").Take(8).ToArray();
            for(int i=0;i<sampleFiles.Length;i++)File.Copy(sampleFiles[i],$"covers/{8000+i}.jpg",true);
            File.Copy(sampleFiles[0],"covers/9999.jpg");
            var concurrent=Task.WhenAll(Enumerable.Range(0,12).Select(_=>Covers.Load("9999"))).GetAwaiter().GetResult();
            concurrent[0]!.Dispose();
            Check(concurrent.Distinct().Count()==12&&concurrent.Skip(1).All(img=>img?.Height>0),"shared poster load, independent images");
            foreach(var img in concurrent.Skip(1))img?.Dispose();
            for(int pass=1;pass<=2;pass++){
                var timer=System.Diagnostics.Stopwatch.StartNew();
                var imgs=Task.WhenAll(Enumerable.Range(8000,sampleFiles.Length).Select(id=>Covers.Load(id.ToString()))).GetAwaiter().GetResult();
                Console.WriteLine($"covers pass {pass} x{imgs.Length}: {timer.Elapsed.TotalMilliseconds:F1} ms");
                foreach(var img in imgs)img?.Dispose();
            }
        }
        var options=LibraryPrefs.Read();
        Check(!options.Dark&&options.Manual("1",1,false)&&!options.Manual("1",5,true),"first-run defaults");
        options.SetFollow("1",5,true);options.SetFollow("2",5,false);options.Save();options=LibraryPrefs.Read();
        options.SetFollow("1",6,null);options.SetFollow("2",6,null);
        Check(options.Manual("1",6,true)&&!options.Manual("1",7,true)&&options.Manual("2",7,true),"mixed selection preserves follow mode");
        CheckAdaptiveAndClients();
        var m=new ModeConfig();
        Check(m.Get(true)==new Profile(0,262144,12)&&m.Get(false)==new Profile(1048576,65536,2),"two speed profiles");
        Check(System.Text.Json.JsonSerializer.Deserialize<ModeConfig>("""{"Choice":2,"IdleMinutes":5,"QuietKiB":1024,"FastJobs":12}""")
            is {IdleBoost:true,RecentFirst:true,Choice:Choice.Fast},"old profiles retain speed and load defaults");
        var policy=new IdleUpload();
        int Trial(int from,int to,long down,long up){
            int result=0;
            for(int sec=from;sec<=to;sec+=3)result=policy.Observe(true,sec*1000,down,up);
            return result;
        }
        Check(Trial(0,30,1000000,50000)==IdleUpload.Base,"unused upload headroom stays at base");
        Check(Trial(33,63,1000000,250000)==IdleUpload.Trial,"saturated idle upload gets a limited trial");
        Check(Trial(66,126,1100000,300000)==IdleUpload.Trial,"useful trial retained");
        Check(Trial(129,189,1010000,300000)==IdleUpload.Base&&Trial(192,228,1100000,260000)==IdleUpload.Base,"low gain rolls back and cools down");
        policy=new IdleUpload();
        Check(Trial(0,30,1000000,249000)==IdleUpload.Trial&&policy.Observe(false,31000,0,0)==IdleUpload.Base,"activity or pause ends trial");
        DateOnly today=new(2026,12,17);
        Job Release(string key,int days)=>new(key,"例",int.Parse(key.Split('-')[1]),"标题",key,"folder",today.AddDays(-days));
        Job[] releases=[Release("1-1",1),Release("1-2",2),Release("2-1",0),Release("3-1",3),Release("4-1",7),Release("5-1",0)];
        var waiting=releases.ToDictionary(j=>j.Hash,j=>t with{hash=j.Hash,state=j.Hash=="5-1"?"stoppedDL":"queuedDL",priority=30});
        Check(Desk.FloatStatus([],true,false,false,false)=="正在同步","sync status without jobs");
        Check(Desk.FloatStatus([],false,true,false,false)=="同步异常","partial sync failure");
        Check(Desk.FloatStatus([],false,false,true,true)=="已暂停","paused plan is not waiting");
        Check(Desk.FloatStatus([],false,false,false,true)=="排队中","pending plan");
        Check(Desk.FloatStatus([t with{state="missingFiles"}],true,false,false,false)=="下载失败","missing files outrank sync");
        Check(Desk.FloatStatus([t with{state="downloading",progress=.2}],false,false,false,false)=="下载中","live download");
        Check(Desk.FloatStatus([t with{state="stoppedUP",progress=1}],false,false,false,false)=="","completed stays quiet");
        Check(RecentEpisodes.Candidates(releases,waiting,(_,_)=>true,2,today,incoming:new HashSet<string>{"1-2"}).SequenceEqual(["1-2"]),"sync promotes only fresh arrivals");
        string[] Promote(int count)=>RecentEpisodes.Candidates(releases,waiting,(j,_)=>true,count,today);
        Check(Promote(12).SequenceEqual(["1-2","2-1"])&&Promote(2).SequenceEqual(["2-1"]),"newest episodes reach the front in reverse push order");
        Check(RecentEpisodes.Candidates(releases,waiting,(j,_)=>true,2,today,["2-1"]).SequenceEqual(["1-2"]),
            "automatic promotion skips manual order and still promotes other shows");
        waiting["2-1"]=waiting["2-1"] with{state="downloading"};
        Check(Promote(12).SequenceEqual(["1-2"])&&Promote(2).Length==0,"active releases count against priority allowance");
        waiting["2-1"]=waiting["2-1"] with{state="queuedDL",priority=1};
        Check(Promote(12).SequenceEqual(["1-2"])&&Promote(2).Length==0,
            "queued tasks already in the priority zone count against allowance");
        Check(RecentEpisodes.Candidates(releases,waiting,(j,_)=>j.Key.StartsWith("4-")||j.Key.StartsWith("5-"),12,today).Length==0,
            "do not promote obsolete, stopped or unowned tasks");
        Check(RecentEpisodes.Date(releases[0] with{ReleaseDay=null},t with{creation_date=1797163200})==new DateOnly(2026,12,13),"legacy job date fallback");
        var completedNewest=new[]{Release("6-1",1),Release("6-2",0)};
        var fallbackTasks=completedNewest.ToDictionary(j=>j.Hash,j=>j.Hash=="6-2"
            ? t with{hash=j.Hash,state="downloading",progress=1,priority=30}
            : t with{hash=j.Hash,state="queuedDL",progress=0,priority=30});
        Check(RecentEpisodes.Candidates(completedNewest,fallbackTasks,(_,_)=>true,12,today).SequenceEqual(["6-1"]),
            "completed newest episode lets the older queued backlog be promoted");
        Check(RecentEpisodes.Candidates(completedNewest,fallbackTasks,(_,_)=>true,12,today,["6-2"]).Length==0,
            "manual newest keeps its whole show out of automatic fallback");
        var stoppedNewest=new[]{Release("7-1",1),Release("7-2",0)};
        var stoppedTasks=stoppedNewest.ToDictionary(j=>j.Hash,j=>j.Hash=="7-2"
            ? t with{hash=j.Hash,state="stoppedDL",progress=0,priority=30}
            : t with{hash=j.Hash,state="queuedDL",progress=0,priority=30});
        Check(RecentEpisodes.Candidates(stoppedNewest,stoppedTasks,(_,_)=>true,12,today).SequenceEqual(["7-1"]),
            "stopped newest episode also falls back to an older queued backlog");
        var missingNewest=new[]{Release("8-1",1),Release("8-2",0)};
        var missingTasks=missingNewest.ToDictionary(j=>j.Hash,j=>j.Hash=="8-1"
            ? t with{hash=j.Hash,state="queuedDL",progress=0,priority=30}
            : t with{hash=j.Hash,state="error",progress=0,priority=0});
        Check(RecentEpisodes.Candidates(missingNewest,missingTasks,(_,_)=>true,12,today).SequenceEqual(["8-1"]),
            "a missing newest task lets an older queued backlog be promoted");
        var olderManual=new[]{Release("9-1",1),Release("9-2",0)};
        var olderManualTasks=olderManual.ToDictionary(j=>j.Hash,j=>t with{hash=j.Hash,
            state=j.Hash=="9-2"?"downloading":"queuedDL",progress=j.Hash=="9-2"?1:0,priority=30});
        Check(RecentEpisodes.Candidates(olderManual,olderManualTasks,(_,_)=>true,12,today,["9-1"]).Length==0,
            "a manual older episode is never selected by automatic fallback");
        var oldOutside=new[]{Release("10-1",7),Release("10-2",0)};
        var oldOutsideTasks=oldOutside.ToDictionary(j=>j.Hash,j=>t with{hash=j.Hash,
            state=j.Hash=="10-2"?"downloading":"queuedDL",progress=j.Hash=="10-2"?1:0,priority=30});
        Check(RecentEpisodes.Candidates(oldOutside,oldOutsideTasks,(_,_)=>true,12,today).Length==0,
            "a fallback older episode outside the seven-day window is ignored");
        var bothQueued=new[]{Release("11-1",1),Release("11-2",0)};
        var bothQueuedTasks=bothQueued.ToDictionary(j=>j.Hash,j=>t with{hash=j.Hash,state="queuedDL",progress=0,priority=30});
        Check(RecentEpisodes.Candidates(bothQueued,bothQueuedTasks,(_,_)=>true,12,today).SequenceEqual(["11-2"]),
            "two queued episodes still promote only the newest one");
        using(var clearProbe=new Desk(false,true))clearProbe.CheckClearUI();
        Sync.Note("token=TEST_SECRET&x");
        Check(!File.ReadAllText("同步记录.txt").Contains("TEST_SECRET"),"redacted log");
        var state=State.Read();
        string[] names=["春日来信","城市的另一面","像风一样","梦想列车","星之魔法使","小小的世界","橙色泡泡","猫与四季"];
        for(int i=0;i<8;i++){
            string id=(8000+i).ToString();
            var s=new Series(id,"0",names[i]);
            for(int n=1;n<=6;n++){
                string k=id+"-"+n;
                state.Jobs[k]=new(k,s.Name,n,"剧集 "+n,(i*10+n).ToString("x40"),state.FolderFor(s));
            }
        }
        state.Save();
        var poll=new PlanPoll();
        using var http=new HttpClient(poll){BaseAddress=new Uri("http://fake.invalid/")};
        using var desk=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        desk.Exercise(cache);
        desk.ExerciseDirectPlan(poll);
        desk.ExerciseSwitchGates();
        desk.ValidateLayout(root);
        Check(!File.ReadAllText("layout.txt").Contains("fit=False"),"button measurements");
        using var cleanup=new Desk(new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        cleanup.ExerciseUnsubscribeFailure(poll);
        cleanup.ExerciseBrokenRows(poll);
        var manual=new PlanPoll{Queue=[]};
        using var api=new HttpClient(manual){BaseAddress=new Uri("http://fake.invalid/")};
        using var empty=new Desk(new Downloader(api,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        empty.ExerciseCalendarDownloads(manual);
        var ep1Poll=new PlanPoll{Queue=[]};
        using var ep1Http=new HttpClient(ep1Poll){BaseAddress=new Uri("http://fake.invalid/")};
        using var ep1Desk=new Desk(new Downloader(ep1Http,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        ep1Desk.ExerciseEp1Repair(ep1Poll);
        empty.ExerciseClients();
        empty.ExerciseLocalFolders();
        empty.ExerciseLocalLibraryBoundary();
        empty.ExerciseLibraryBatchManage();
        empty.ExerciseRecycleAccounting();
        empty.ExerciseSourceBrowser();
        var addPoll=new DirectAddQb();
        using var addHttp=new HttpClient(addPoll){BaseAddress=new Uri("http://fake.invalid/")};
        using var addDesk=new Desk(new Downloader(addHttp,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        addDesk.ExerciseDirectAddRecovery(addPoll);
        addDesk.ExerciseBaselineTimeout(addPoll);
        var seedPoll=new SeedAddQb();
        using var seedHttp=new HttpClient(seedPoll){BaseAddress=new Uri("http://fake.invalid/")};
        using var seedDesk=new Desk(new Downloader(seedHttp,()=>true,()=>throw new InvalidOperationException(),()=>"",_=>Task.CompletedTask));
        seedDesk.ExerciseSeedBackedRecovery(seedPoll);
        CheckRecovery();
        desk.ExerciseUnsubscribeDirectIntentCleanup();
        desk.ExerciseCalendarUnfollowDirectIntentCleanup();
        desk.ExerciseDayLabelRefresh();
        desk.ExercisePickerFeedback();
        desk.ExerciseStateTokens();
        desk.ExerciseToolbarRoles();
        desk.ExercisePlanNaming();
        desk.ExerciseMenuMarks();
        desk.ExerciseFrost();
        desk.ExerciseCalendarRowHidden();
        desk.ExerciseThemeSwitch();
        desk.ExerciseFloatKeepsPosition();
        desk.ExerciseFloatAnchor();
        desk.ExerciseCalendarRingColor();
        desk.ExerciseCalendarFeedback();
        desk.ExerciseSeasonPickerFeedback();
        desk.ExerciseScheduleTimeDisplay();
        desk.ExercisePhase54MultiSourceSync();
        desk.ExercisePhase54SyncFailureIsolation();
        desk.ExercisePhase54DailyCatchup();
        desk.CheckTodayOrder();
        desk.ExercisePhase54FullSeasonBatch();
        desk.ExercisePhase54EpisodePickerBatch();
        desk.ExercisePhase54SelectionProperties();
        desk.ExerciseSearchFocus();
        CollectionCases().GetAwaiter().GetResult();
        ExerciseCoverCard();
        desk.ExerciseAutoSyncSwitch();
        ExercisePhase54SourceSwitchFuzz();
        Desk.ExerciseSyncAcceptance();
        Desk.ExerciseSearchErrorRetention();
        Desk.ExercisePauseConsistency();
        ExerciseHostLibraryPath();
        Desk.ExerciseStreamingDesk();
        Console.WriteLine("Desktop tests passed "+passed);
    }
}
sealed class PlanPoll:HttpMessageHandler{
    internal TaskCompletionSource? WaitList;
    internal bool IgnoreStart;
    internal int StartCalls;
    internal TaskCompletionSource<Transfer> Reply=null!;
    internal List<Transfer>? Queue;
    internal readonly List<string> Submitted=[];
    internal int Posts,FailAt,DelayedReads;
    Transfer[]? previous;
    internal int Lists;
    internal bool FailList,TestRemoval;
    internal bool SessionApi,SessionPaused,IgnoreSession,FailSession;
    internal int SessionPosts,SessionReads;
    internal TaskCompletionSource? WaitSession;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
        string path=request.RequestUri!.AbsolutePath;
        if(path is "/app/version" or "/auth/login")return new(){Content=new StringContent("Ok.")};
        if(path=="/transfer/info")return new(){Content=new StringContent("""{"dl_rate_limit":0,"connection_status":"connected"}""",Encoding.UTF8,"application/json")};
        if(path is "/transfer/pauseSession" or "/transfer/resumeSession"){
            if(!SessionApi)return new(System.Net.HttpStatusCode.NotFound);
            if(request.Method!=HttpMethod.Post)throw new InvalidDataException("expected POST");
            SessionPosts++;
            if(WaitSession!=null)await WaitSession.Task;
            if(FailSession)return new(System.Net.HttpStatusCode.ServiceUnavailable);
            if(!IgnoreSession)SessionPaused=path=="/transfer/pauseSession";
            return new();
        }
        if(path=="/sync/maindata"){
            SessionReads++;
            return new(){Content=new StringContent(System.Text.Json.JsonSerializer.Serialize(
                new {server_state=new {session_state=SessionPaused}}),Encoding.UTF8,"application/json")};
        }
        if(FailList&&path=="/torrents/info")throw new HttpRequestException("模拟下载器离线");
        if(TestRemoval&&Queue!=null){
            if(path=="/torrents/files")return new(){Content=new StringContent("not-json",Encoding.UTF8,"application/json")};
            if(path=="/torrents/delete"){
                var data=Uri.UnescapeDataString(await request.Content!.ReadAsStringAsync(token));
                DesktopTests.Check(data.Contains("deleteFiles=false"),"never ask engine to delete files");
                Queue.RemoveAll(t=>data.Contains(t.hash));
                return new();
            }
        }
        if(Queue!=null){
            if(path=="/torrents/info"){
                if(WaitList!=null)await WaitList.Task;
                var snapshot=previous!=null&&DelayedReads>0?previous:Queue.ToArray();
                if(previous!=null&&DelayedReads>0)DelayedReads--;
                return new(){Content=new StringContent(System.Text.Json.JsonSerializer.Serialize(snapshot),Encoding.UTF8,"application/json")};
            }
            if(request.Method!=HttpMethod.Post)throw new InvalidOperationException();
            string body=await request.Content!.ReadAsStringAsync(token);
            if(path=="/torrents/add"){
                var form=body.Split('&').Select(p=>p.Split('=',2)).ToDictionary(p=>p[0],p=>System.Net.WebUtility.UrlDecode(p[1]));
                string hash=form["urls"].Split(':').Last();
                Submitted.Add(hash);
                Queue.Add(new Transfer(hash,"测试",form["stopped"]=="true"?"stoppedDL":"downloading",0,0,"",form["savepath"],300));
                return new(){Content=new StringContent("Ok.")};
            }
            if(path is "/torrents/start" or "/torrents/stop"){
                if(path=="/torrents/start"){StartCalls++;if(IgnoreStart)return new();}
                var hashes=System.Net.WebUtility.UrlDecode(body).Substring("hashes=".Length).Split('|');
                for(int n=0;n<Queue.Count;n++)if(hashes.Contains(Queue[n].hash))
                    Queue[n]=Queue[n] with{state=path=="/torrents/start"?"downloading":"stoppedDL"};
                return new();
            }
            int i=Queue.FindIndex(t=>"hashes="+t.hash==body);
            int j=i+(path switch{"/torrents/increasePrio"=>-1,"/torrents/decreasePrio"=>1,_=>throw new InvalidOperationException(path)});
            if(Queue[i].hash==903.ToString("x40"))throw new InvalidOperationException("fixed torrent");
            if(DelayedReads>0)previous=Queue.ToArray();
            (Queue[i],Queue[j])=(Queue[j] with{priority=i+1},Queue[i] with{priority=j+1});
            if(++Posts==FailAt)throw new HttpRequestException();
            return new();
        }
        if(path!="/torrents/info")throw new InvalidOperationException(path);
        Lists++;
        var current=await Reply.Task;
        return new(){Content=new StringContent(System.Text.Json.JsonSerializer.Serialize(new[]{current}),Encoding.UTF8,"application/json")};
    }
}
partial class Desk{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SendMessageW(IntPtr window,int message,IntPtr value,IntPtr data);
    internal Desk(Downloader testClient):this(false,true){client=testClient;}
    internal void ExerciseUnsubscribeFailure(PlanPoll poll){
        DirectStore.All.Clear();state.Jobs.Clear();
        foreach(var (id,name) in new[]{("9001","春日来信"),("9002","城市的另一面")}){
            DirectStore.All[id]=new(){Id=id,Title=name,Baseline=1};
            string key=id+"-1";
            state.Jobs[key]=new(key,name,1,"剧集 1",int.Parse(id).ToString("x40"),state.FolderFor(new Series(id,"0",name)));
        }
        DirectStore.All["9003"]=new(){Id="9003",Title="猫与四季",Baseline=1};
        DirectStore.Save();
        ShowInTaskbar=false;Opacity=0;Show();Switch(true);SelectDay(-1);
        EnterManage();picked.UnionWith(["9001","9002"]);
        poll.FailList=true;
        void Confirm(bool cancel){
            BeginInvoke((Action)(()=>{
                var d=OwnedForms.Single(x=>x.Text=="取消追番");
                var back=d.Controls.OfType<SoftButton>().Single(x=>x.Text=="返回");
                var box=d.Controls.OfType<CheckBox>().Single();
                DesktopTests.Check(d.Controls.OfType<Label>().Any(l=>l.Text.Contains("所选 2 部")),"unsubscribe scope excludes the third show");
                DesktopTests.Check(d.AcceptButton==back&&d.CancelButton==back&&!box.Checked&&box.Text.Contains("2 项"),"unsubscribe defaults to keep both tasks and return");
                if(cancel){back.PerformClick();return;}
                box.Checked=true;
                using var bitmap=new Bitmap(d.Width,d.Height);
                d.DrawToBitmap(bitmap,new Rectangle(0,0,d.Width,d.Height));
                bitmap.Save("unsubscribe.png",ImageFormat.Png);
                d.Controls.OfType<SoftButton>().Single(x=>x.Text=="取消追番").PerformClick();
            }));
            Unsubscribe();
            for(int i=0;i<200&&working;i++){Application.DoEvents();Thread.Sleep(10);}
        }
        Confirm(true);
        DesktopTests.Check(DirectStore.All.Count==3&&state.Jobs.Count==2&&!working,"cancel preserves subscriptions and tasks");
        Confirm(false);
        DesktopTests.Check(!working&&DirectStore.All.Keys.SequenceEqual(["9003"])&&state.Jobs.Count==2&&status.Text.Contains("清理未完成"),"failed cleanup retains both records and reports partial success");
        Hide();
    }
    internal void ExerciseBrokenRows(PlanPoll poll){
        poll.FailList=false;poll.TestRemoval=true;
        var jobsToRemove=state.Jobs.Values.ToArray();
        foreach(var j in jobsToRemove)Directory.CreateDirectory(j.Folder);
        poll.Queue=jobsToRemove.Select((j,i)=>new Transfer(j.Hash,j.Name,i==0?"error":"missingFiles",0.4,0,"",j.Folder,100)).ToList();
        poll.Queue.Add(new Transfer("abc","unrelated","error",0,0,"",Path.Combine(Host.Root,"Other"),42));
        var sentinel=Path.Combine(jobsToRemove[0].Folder,"unrelated.txt");
        File.WriteAllText(sentinel,"keep");
        // This test no longer runs under Application.Run after the last modal.
        var prior=SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        Task<Removal> pending;
        try{pending=RemoveDownloads(jobsToRemove,true);pending.GetAwaiter().GetResult();}
        finally{SynchronizationContext.SetSynchronizationContext(prior);}
        DesktopTests.Check(pending.IsCompletedSuccessfully&&pending.Result.Removed==2&&pending.Result.Recycled==0&&
            state.Jobs.Count==0&&State.Read().Jobs.Count==0&&poll.Queue.Single().hash=="abc"&&File.Exists(sentinel),
            "error and missing-file rows removed, failed manifest does not remove unrelated files");
    }
    void ExercisePriority(PlanPoll poll){
        Show();Switch(false);filter=0;search.Clear();
        var sample=state.Jobs["8000-1"];
        Job Make(int n,JobOrigin origin)=>sample with{Key="9910-"+n,Episode=n,Hash=n.ToString("x40"),Origin=origin};
        var a=Make(901,JobOrigin.ManualPlan);
        var b=Make(902,JobOrigin.ManualMagnet);
        var x=Make(903,JobOrigin.Backfill);
        Transfer Live(Job j,int rank)=>new(j.Hash,j.Name,"queuedDL",0,0,"",j.Folder,1,priority:rank);
        var t=Live(a,1);
        var old=System.Text.Json.JsonSerializer.Deserialize<State>("""{"Jobs":{"a":{"Key":"a"}}}""")!;
        DesktopTests.Check(old.AutomaticOrder.Count==0&&old.Jobs["a"].Origin==JobOrigin.Legacy,"legacy state defaults to system order");
        DesktopTests.Check(Enum.GetValues<JobOrigin>().All(o=>QueuePriority.Eligible(a with{Origin=o},t)==
            (o is JobOrigin.AutoFollow or JobOrigin.ManualPlan or JobOrigin.ManualMagnet or JobOrigin.DirectSelection)),"same queue controls for auto-follow and manual downloads");
        DesktopTests.Check(new[]{"checkingDL","checkingResumeData","pausedDL","stoppedDL","forcedDL"}.All(s=>
            !QueuePriority.Eligible(a,t with{state=s}))&&!QueuePriority.Eligible(a,t with{progress=1})&&
            !QueuePriority.Eligible(a,t with{priority=0}),"exclude paused checking completed forced and unordered");
        string[] start=["a","x","b","c"];
        HashSet<string> group=["a","b","c"];
        var moved=QueuePriority.Arrange(start,group,[],"a","c");
        DesktopTests.Check(moved.SequenceEqual(["b","x","c","a"])&&
            QueuePriority.Arrange(moved,group,["a","b","c"],null,null).SequenceEqual(start),"move and restore around fixed slots");
        poll.Queue=[t,Live(x,2),Live(b,3)];
        foreach(var j in new[]{a,b,x})state.Jobs[j.Key]=j;
        tasks=poll.Queue.ToDictionary(v=>v.hash);Render();
        void Wait(){
            long limit=Environment.TickCount64+5000;
            while(working&&Environment.TickCount64<limit){Application.DoEvents();Thread.Sleep(1);}
            if(working)throw new TimeoutException();
        }
        var bonuses=new[]{"ED","NCOP12","特典","12.5"}.Select((label,i)=>Make(910+i,JobOrigin.Supplement) with{
            Key="9910-extra-"+label,Episode=0,ExtraLabel=label,Name="月光旅人",Title="月光旅人 ["+label+"] [1080p]"}).ToArray();
        foreach(var j in bonuses){state.Jobs[j.Key]=j;tasks[j.Hash]=Live(j,0) with{state="downloading"};}
        Render();
        DesktopTests.Check(jobs.Items.Cast<ListViewItem>().TakeLast(4).Select(row=>row.SubItems[1].Text)
            .SequenceEqual(["特典","12.5","NCOP12","ED"]),"extras last even while downloading");
        jobs.EnsureVisible(jobs.Items.Count-1);jobs.Update();
        using(var image=new Bitmap(jobs.Width,jobs.Height)){
            jobs.DrawToBitmap(image,jobs.ClientRectangle);
            image.Save("extras-list.png",System.Drawing.Imaging.ImageFormat.Png);
        }
        jobs.EnsureVisible(0);
        foreach(var j in bonuses){state.Jobs.Remove(j.Key);tasks.Remove(j.Hash);}
        Render();
        var bounds=jobs.Items[a.Hash]!.Bounds;
        var pt=jobs.PointToScreen(new Point(bounds.Left+20,bounds.Top+8));
        dragging=b.Hash;
        var e=new DragEventArgs(new DataObject("MikuQueue",dragging),1,pt.X,pt.Y,DragDropEffects.Move,DragDropEffects.None);
        void Raise(string name)=>typeof(ListView).GetMethod(name,System.Reflection.BindingFlags.NonPublic|
            System.Reflection.BindingFlags.Instance)!.Invoke(jobs,[e]);
        Raise("OnDragOver");
        DesktopTests.Check(e.Effect==DragDropEffects.Move,"download drag accepts manual target");
        // DoEvents can clear the WinForms context between simulated clicks.
        using var dragContext=new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(dragContext);
        poll.DelayedReads=6;
        Raise("OnDragDrop");dragging=null;Wait();
        Application.DoEvents();
        DesktopTests.Check(poll.DelayedReads==0&&poll.Posts==3,"stale priority snapshots do not repeat commands");
        DesktopTests.Check(status.Text=="优先级已手动调整"&&poll.Queue[0].hash==b.Hash&&poll.Queue[1].hash==x.Hash,"drop writes qB "+status.Text);
        DesktopTests.Check(State.Read().AutomaticOrder.SequenceEqual([a.Hash,b.Hash]),"drop persists baseline");
        DesktopTests.Check(jobs.Items[0].Name==b.Hash,"drop renders new order "+jobs.Items[0].Name+" "+home+" "+library+" "+tasks.GetValueOrDefault(b.Hash)?.priority);
        BeginInvoke((Action)(()=>{
            var options=OwnedForms.Single(w=>w.Text is "下载选项" or "下载计划");
            options.Controls.OfType<SoftButton>().Single(b=>b.Text=="恢复自动顺序").PerformClick();
        }));
        jobActions.Single(b=>b.Text=="下载计划").PerformClick();Wait();
        DesktopTests.Check(poll.Queue[0].hash==a.Hash&&State.Read().AutomaticOrder.Count==0&&poll.Posts==6,"one click restores qB and clears override");
        poll.FailAt=8;
        _=ChangePriority(a.Hash,b.Hash);Wait();
        DesktopTests.Check(poll.Posts==10&&poll.Queue[0].hash==a.Hash&&poll.Queue[1].hash==x.Hash&&
            state.AutomaticOrder.Count==0&&status.Text.Contains("已核对"),"lost POST response rolls back without replay");
        foreach(var j in new[]{a,b,x})state.Jobs.Remove(j.Key);
        tasks.Clear();state.Save();Render();poll.Queue=null;Hide();
    }
    internal void ExerciseDirectPlan(PlanPoll poll){
        foreach(string id in new[]{"8000","8001"})DirectStore.All[id]=new(){Id=id,Title=id};
        Switch(true);EnterManage();picked.UnionWith(["8000","8002"]);
        BeginInvoke((Action)(()=>{
            var dialog=OwnedForms.Single(f=>f.Text=="下载计划");
            var scope=dialog.Controls.OfType<ChoiceBar>().Single(c=>c.AccessibleName=="下载范围");
            var list=dialog.Controls.OfType<ListBox>().Single();
            DesktopTests.Check(scope.Controls[0].Text=="已选 1 部"&&dialog.Controls.OfType<Label>().Any(l=>l.Text.Contains("1 部未追番"))&&
                list.Items.Count==1&&list.Items[0]!.ToString()!.Contains("8000"),"mixed plan shows actual count and only the eligible title");
            scope.SelectedIndex=1;
            DesktopTests.Check(list.Items.Count==2,"expanding a mixed plan requires choosing all direct subscriptions");
            var restore=dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="恢复自动顺序");
            DesktopTests.Check(!dialog.Controls.Cast<Control>().Any(c=>c!=restore&&c.Visible&&c.Bounds.IntersectsWith(restore.Bounds)),
                "restore order does not cover backfill or adjacent controls");
            void Click(string name)=>dialog.Controls.OfType<SoftButton>().Single(b=>b.Text==name).PerformClick();
            Click("切换集序");
            DesktopTests.Check(list.Items[0]!.ToString()!.Contains("最早优先")&&list.Items[1]!.ToString()!.Contains("最新优先"),"order labels match the selector");
            int hides=0,creates=0;list.VisibleChanged+=(_,_)=>{if(!list.Visible)hides++;};list.HandleCreated+=(_,_)=>creates++;
            var costs=new List<double>();
            byte[] DrawOrder(){
                using var frame=new Bitmap(list.Width,list.Height);
                list.DrawToBitmap(frame,list.ClientRectangle);
                using var stream=new MemoryStream();frame.Save(stream,ImageFormat.Png);
                return System.Security.Cryptography.SHA256.HashData(stream.ToArray());
            }
            var before=DrawOrder();byte[]? after=null;
            for(int trial=0;trial<30;trial++){
                foreach(string action in new[]{"下移","上移"}){
                    var sw=System.Diagnostics.Stopwatch.StartNew();Click(action);list.Update();costs.Add(sw.Elapsed.TotalMilliseconds);
                    if(after==null)after=DrawOrder();
                }
            }
            costs.Sort();
            DesktopTests.Check(creates==0&&hides==0&&list.SelectedIndex==0&&before.SequenceEqual(DrawOrder())&&!before.SequenceEqual(after!),
                $"60 moves without hiding, recreating or residual pixels, median={costs[30]:F2}ms p95={costs[56]:F2}ms");
            void Raise(string method,EventArgs args)=>typeof(ListBox).GetMethod(method,
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.Invoke(list,[args]);
            Raise("OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,5,5,0));
            var point=list.PointToScreen(new Point(5,list.ItemHeight+5));
            var drag=new DragEventArgs(new DataObject("MikuPlanRow","move"),1,point.X,point.Y,DragDropEffects.Move,DragDropEffects.None);
            Raise("OnDragOver",drag);
            DesktopTests.Check(drag.Effect==DragDropEffects.Move&&list.SelectedIndex==1,"plan drag previews destination");
            Raise("OnDragDrop",drag);
            DesktopTests.Check(list.SelectedIndex==1&&list.Items[1]!.ToString()!.Contains("8000"),"drag retains moved row");
            using(var snap=new Bitmap(dialog.Width,dialog.Height)){
                dialog.DrawToBitmap(snap,dialog.ClientRectangle);snap.Save("options.png",ImageFormat.Png);
            }
            var mode=dialog.Controls.OfType<ChoiceBar>().Single(c=>c.AccessibleName=="下载方式");
            mode.SelectedIndex=1;
            DesktopTests.Check(!dialog.Controls.OfType<CheckBox>().Single().Enabled,"sequential mode disables backfill");
            dialog.BeginInvoke((Action)(()=>{
                var settings=dialog.OwnedForms.Single(x=>x.Text=="设置");
                DesktopTests.Check(settings.Controls.OfType<Panel>().Single(c=>c.AccessibleName=="下载").Visible,"plan opens download preferences");
                settings.Close();
            }));
            Click("下载设置");
            DesktopTests.Check(dialog.Visible&&mode.SelectedIndex==1,"download settings keep staged plan");
            dialog.Close();
        }));
        PlanDownloads();
        var saved=System.Text.Json.JsonSerializer.Deserialize<DirectPlanState>(File.ReadAllText("direct-plan.json"))!;
        DesktopTests.Check(saved.ShowOrder.SequenceEqual(["8001","8000"])&&saved.Directions["8000"]=="asc","closing flushes staged order by ID");
        picked.Clear();picked.Add("8002");
        bool orderDialog=false;
        var orderJobs=state.Jobs.Values.Where(j=>IdOf(j.Key)=="8002").OrderBy(j=>j.Episode).ToArray();
        foreach(var item in orderJobs)state.Jobs[item.Key]=item with{Origin=JobOrigin.DirectSelection};
        poll.Queue=orderJobs.Select((j,i)=>new Transfer(j.Hash,j.Name,"queuedDL",0,0,"",j.Folder,1,priority:i+1)).ToList();
        BeginInvoke((Action)(()=>{
            var dialog=OwnedForms.FirstOrDefault(f=>f.Text=="下载顺序");
            if(dialog==null)return;
            orderDialog=true;
            var start=dialog.Controls.OfType<NumericUpDown>().Single();
            var direction=dialog.Controls.OfType<ChoiceBar>().Single(c=>c.AccessibleName=="下载顺序");
            DesktopTests.Check(start.Minimum==1&&start.Maximum==6&&start.Value==6&&direction.SelectedIndex==1,
                "job-backed show opens queue order dialog with newest episode descending by default");
            start.Value=4;direction.SelectedIndex=0;
            DesktopTests.Check(direction.Controls[0].Text=="正序"&&direction.Controls[1].Text=="倒序",
                "queue order dialog exposes explicit ascending and descending choices");
            dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="调整顺序").PerformClick();
        }));
        PlanDownloads();
        var deadline=Environment.TickCount64+5000;
        while(Environment.TickCount64<deadline&&(working||poll.Queue.OrderBy(t=>t.priority).First().hash!=orderJobs.Single(j=>j.Episode==4).Hash)){
            Application.DoEvents();Thread.Sleep(5);
        }
        var orderNow=poll.Queue.OrderBy(t=>t.priority).Select(t=>orderJobs.Single(j=>j.Hash==t.hash).Episode).ToArray();
        DesktopTests.Check(orderDialog&&!working&&orderNow.SequenceEqual([4,5,6,1,2,3])&&
            state.AutomaticOrder.SequenceEqual(poll.Queue.OrderBy(t=>t.priority).Select(t=>t.hash))&&status.Text.Contains("从第 4 集起正序"),
            "non-followed job-backed selection reorders existing queue from chosen episode without adding subscription");
        DesktopTests.Check(poll.Queue.Count==6&&!DirectStore.All.ContainsKey("8002")&&state.Jobs.Values.Count(j=>IdOf(j.Key)=="8002")==6,
            "queue order adjustment preserves tasks and does not add follow or download job");
        state.AutomaticOrder.Clear();state.Save();poll.Queue=null;poll.Posts=0;
        picked.Clear();Switch(false);
        // ShowDialog can uninstall the thread context in this harness without Application.Run.
        using var ui=new WindowsFormsSynchronizationContext();
        var previous=SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(ui);
        try{
        var cfg=DirectPlanStore.Data;
        cfg.Active=true;cfg.Queue.Add(new(){SubscriptionId="8000",Episode=1});
        var job=state.Jobs["8000-1"] with{Title="[Plan] test"};
        state.Jobs[job.Key]=job;applied=config.Get(true);
        void Pass(int n,bool due){
            nextView=due?DateTime.MinValue:DateTime.MaxValue;
            newSample=false;
            var current=new Transfer(job.Hash,job.Title,"downloading",n/5d,n*1048576,"",job.Folder,1);
            poll.Reply=new(TaskCreationOptions.RunContinuationsAsynchronously);
            var pass=AdvanceDirectPlan();
            DesktopTests.Check(directPlanning,"async plan owns the poll "+n);
            poll.Reply.SetResult(current);
            var deadline=Environment.TickCount64+5000;
            while(!pass.IsCompleted&&Environment.TickCount64<deadline){Application.DoEvents();Thread.Sleep(1);}
            DesktopTests.Check(pass.IsCompletedSuccessfully&&!directPlanning&&poll.Lists==n&&tasks[job.Hash]==current&&
                newSample==due,"plan uses one live list per pass and tunes only when due "+n);
            if(due)DesktopTests.Check(viewChecked&&nextView>DateTime.Now&&speed.Text.StartsWith($"{(double)n:0.00} MiB/s")&&
                jobs.Items[job.Hash]!.SubItems[2].Text.Contains($"{current.progress:P1}"),"ongoing plan renders fresh speed and progress "+n);
        }
        Pass(1,true);Pass(2,false);Pass(3,true);
        DesktopTests.Check(cfg.Active&&!File.Exists("direct-speeds.json"),"intermediate scheduler poll does not double-sample");
        Pass(4,true);
        DesktopTests.Check(cfg.Active&&File.ReadAllText("direct-speeds.json").Contains(job.Hash),"full-speed observations persist during an active plan");
        Pass(5,false);
        ExercisePriority(poll);
        DesktopTests.Check(!cfg.Active&&cfg.Queue.Count==0,"completion advances immediately between view refreshes");
        }finally{SynchronizationContext.SetSynchronizationContext(previous);}
    }
    internal void Exercise(string? cache){
        DesktopTests.Check(shelfDay==Weekday(DateTime.Today)&&dayBox.Text.Contains("今天")&&
            shelfSeason==Quarter(DateTime.Today)&&seasonBox.Text==SeasonText(shelfSeason)&&
            Weekday(new DateTime(2026,12,20))==7,"startup weekday and Sunday mapping");
        using(var trayGlyph=new System.Drawing.Icon("miku-tray.ico"))
            DesktopTests.Check(trayGlyph.Width>=16&&File.Exists("miku-ball.jpg"),"distinct Miku tray and floating-avatar assets are packaged");
        DesktopTests.Check(home&&!prefs.MikanEnabled,"default home without extensions");
        ShowInTaskbar=false;Opacity=0;Show();Application.DoEvents();
        DesktopTests.Check(calendarGrid.Visible&&!jobs.Visible&&!shelf.Visible&&OwnedForms.Length==0&&
            navigation.All(b=>b.Visible)&&summary.Text=="yuc.wiki","embedded calendar startup");
        Directory.CreateDirectory("calendar");
        File.WriteAllText($"calendar/yuc-{Quarter(DateTime.Today)}.html",
            "<td class='date2'>周一</td><div class='div_date'><p class='date_title'>测试甲</p></div>"+
            "<td class='date2'>周二</td><div class='div_date'><p class='date_title'>测试乙</p></div>");
        var yuc=reloadCalendar!(null);
        var until=Environment.TickCount64+5000;
        while(!yuc.IsCompleted&&Environment.TickCount64<until){Application.DoEvents();Thread.Sleep(5);}
        DesktopTests.Check(yuc.IsCompletedSuccessfully&&calendarGrid.Items.Count==2&&
            calendarGrid.Items.All(a=>a.Id.StartsWith("yuc-")),"default calendar loads yuc cache");
        var details=calendarGrid.OpenTitle;
        var toggle=calendarGrid.ToggleFollow;
        string? chosen=null;int toggled=0;
        calendarGrid.OpenTitle=id=>chosen=id;
        calendarGrid.ToggleFollow=_=>toggled++;
        void GridEvent(string method,EventArgs args)=>typeof(CalendarGrid).GetMethod(method,
            System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.Invoke(calendarGrid,[args]);
        var card=calendarGrid.Card(1);
        GridEvent("OnMouseClick",new MouseEventArgs(MouseButtons.Left,1,card.X+5,card.Y+5,0));
        DesktopTests.Check(chosen==null&&toggled==0,"single click waits for the follow-delay window");
        Thread.Sleep(350);Application.DoEvents();
        DesktopTests.Check(chosen==null&&toggled==1,"single click toggles follow after the follow-delay window");
        // A double click has to cancel the pending follow, or the two gestures
        // would both fire and the card would follow and open at once.
        GridEvent("OnMouseClick",new MouseEventArgs(MouseButtons.Left,1,card.X+5,card.Y+5,0));
        GridEvent("OnMouseDoubleClick",new MouseEventArgs(MouseButtons.Left,2,card.X+5,card.Y+5,0));
        Thread.Sleep(350);Application.DoEvents();
        DesktopTests.Check(chosen==calendarGrid.Items[1].Id&&toggled==1,"double click opens details and cancels the pending follow");
        GridEvent("OnMouseClick",new MouseEventArgs(MouseButtons.Right,1,card.X+5,card.Y+5,0));
        DesktopTests.Check(calendarGrid.actions.Visible&&calendarGrid.actions.Items[0].Text!.StartsWith("追番"),"right click offers follow");
        calendarGrid.actions.Items[0].PerformClick();calendarGrid.actions.Close();
        DesktopTests.Check(toggled==2,"menu toggles follow once");
        calendarGrid.OpenTitle=details;calendarGrid.ToggleFollow=toggle;
        var browser=OpenCalendarLink;
        string? urlOpened=null;
        OpenCalendarLink=url=>urlOpened=url;
        GridEvent("OnMouseDoubleClick",new MouseEventArgs(MouseButtons.Left,2,card.X+5,card.Y+5,0));
        OpenCalendarLink=browser;
        DesktopTests.Check(urlOpened=="https://bgm.tv/subject_search/"+Uri.EscapeDataString("测试乙"),"double click opens Bangumi search results for selected title");
        void Day(string label)=>calendarPanel.Controls.OfType<SoftButton>().Single(b=>b.Text==label).PerformClick();
        Day("周二");
        DesktopTests.Check(calendarGrid.Items.Single().Name=="测试乙","embedded weekday filter");
        calendarQuery.Text="甲";
        DesktopTests.Check(calendarGrid.Items.Count==0,"weekday and title filters combine");
        Day("全部");
        DesktopTests.Check(calendarGrid.Items.Single().Name=="测试甲","embedded yuc search");
        calendarQuery.Text="测试";
        navigation[2].PerformClick();
        DesktopTests.Check(jobs.Visible&&!calendarPanel.Visible&&filters.All(b=>b.Visible),"downloads tab");
        navigation[0].PerformClick();
        DesktopTests.Check(calendarQuery.Text=="测试"&&filters.All(b=>!b.Visible),"calendar preserves search");
        calendarQuery.Clear();
        void ConfigureExtension(bool enable,bool save){
            BeginInvoke((Action)(()=>{
                var settings=OwnedForms.Single(x=>x.Text=="设置");
                static void CheckPage(Panel page){
                    var items=page.Controls.Cast<Control>().Where(c=>c.Visible).ToArray();
                    DesktopTests.Check(items.All(c=>page.ClientRectangle.Contains(c.Bounds))&&
                        !items.Any(c=>items.Any(b=>c!=b&&c.Bounds.IntersectsWith(b.Bounds))),"no overlaps on settings page "+page.AccessibleName);
                }
                var pages=settings.Controls.OfType<ChoiceBar>().Single(c=>c.AccessibleName=="设置分类");
                Panel Page(string name)=>settings.Controls.OfType<Panel>().Single(c=>c.AccessibleName==name);
                void Go(string name){
                    pages.Controls.OfType<SoftButton>().Single(b=>b.Text==name).PerformClick();
                    DesktopTests.Check(Page(name).Visible&&new[]{"常规","下载","网络","扩展"}.Count(n=>Page(n).Visible)==1,"exclusive settings page "+name);
                }
                DesktopTests.Check(Page("常规").Visible&&Page("常规").Controls.OfType<SwitchBox>().Single().Text.Contains("开机"),"startup lives in general settings");
                CheckPage(Page("常规"));
                Page("常规").Controls.OfType<SoftButton>().Single(b=>b.Text=="管理下载器").PerformClick();
                DesktopTests.Check(Page("扩展").Visible&&Page("扩展").Controls.OfType<SoftButton>().Count(b=>b.Text.Contains("路径"))==2,"client shortcuts open extension paths");
                Go("下载");
                var downloads=Page("下载");
                CheckPage(downloads);
                var switches=downloads.Controls.OfType<SwitchBox>().Where(x=>x.Visible).ToArray();
                DesktopTests.Check(switches.Length==6&&switches.All(x=>x.Parent==downloads)&&switches.Any(x=>x.Text=="桌面通知")
                    &&!switches.Any(x=>x.Text=="蜜柑先选集"),"download preferences are grouped");
                var idleLabel=downloads.Controls.OfType<Label>().Single(l=>l.Text=="空闲判定（分钟）");
                DesktopTests.Check(switches.Where(x=>x.Text=="桌面通知"||x.Text=="升级简日双语").All(x=>x.Left==idleLabel.Left&&x.Right==idleLabel.Right),
                    "third column switches share the stepper column");
                foreach(var toggle in switches){
                    using var surface=new Bitmap(toggle.Width,toggle.Height);
                    using var g=Graphics.FromImage(surface);
                    g.Clear(Color.Fuchsia);
                    using var paint=new PaintEventArgs(g,toggle.ClientRectangle);
                    typeof(SwitchBox).GetMethod("OnPaint",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.Invoke(toggle,[paint]);
                    DesktopTests.Check(surface.GetPixel(toggle.Width-4,3).ToArgb()==settings.BackColor.ToArgb(),"toggle repaints stale background behind label");
                }
                var threshold=downloads.Controls.OfType<ChoiceBar>().Single(b=>b.AccessibleName=="换源阈值");
                DesktopTests.Check(threshold.SelectedIndex==(prefs.SimplifiedFloor==5?2:1),"settings restore speed selection");
                threshold.Controls.OfType<SoftButton>().Single(b=>b.Text==(enable?"5 MiB/s":"2 MiB/s")).PerformClick();
                var parallel=downloads.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<TextBox>()).Single(t=>t.AccessibleName=="同时下载（集）");
                if(!save){
                    parallel.Text="100";
                    downloads.Controls.OfType<SoftButton>().Single(b=>b.AccessibleName=="增加同时下载（集）").PerformClick();
                    DesktopTests.Check(parallel.Text=="12","parallelism upper bound");
                    parallel.Text="0";
                    downloads.Controls.OfType<SoftButton>().Single(b=>b.AccessibleName=="减少同时下载（集）").PerformClick();
                    DesktopTests.Check(parallel.Text=="1","single download mode");
                    parallel.Text="3";
                }
                Go("扩展");
                var manager=Page("扩展");
                var enabled=manager.Controls.OfType<SwitchBox>().Single(c=>c.Text=="启用蜜柑扩展");
                bool Exposed()=>manager.Controls.Cast<Control>().Any(c=>c.Visible&&c.Text=="个人 RSS 订阅");
                DesktopTests.Check(Exposed()==prefs.MikanEnabled,"subscription controls follow saved setting");
                enabled.Checked=enable;
                CheckPage(manager);
                DesktopTests.Check(manager.Controls.OfType<SwitchBox>().Single(c=>c.Text=="蜜柑先选集").Visible==enable,
                    "mikan episode choice lives beside the extension switch");
                DesktopTests.Check(manager.Controls.OfType<SwitchBox>().Single(c=>c.Text=="蜜柑先选集").Left==
                    manager.Controls.OfType<SoftButton>().Single(b=>b.Text=="比特彗星路径…").Left,
                    "mikan episode choice shares the second column");
                DesktopTests.Check(manager.Controls.OfType<Label>().Single(l=>l.Text=="迅雷").Visible==!enable,"extension rows follow RSS switch");
                DesktopTests.Check(Exposed()==enable,"manager toggles subscription settings");
                using(var snap=new Bitmap(settings.Width,settings.Height)){
                    settings.DrawToBitmap(snap,settings.ClientRectangle);snap.Save("extensions.png",ImageFormat.Png);
                }
                var saveButton=settings.Controls.OfType<SoftButton>().Single(b=>b.Text=="保存");
                DesktopTests.Check(saveButton.Top>manager.Bottom&&saveButton.Bottom<=settings.ClientSize.Height&&
                    manager.Controls.Cast<Control>().All(c=>!c.Visible||c.Bottom<=manager.Height),"footer remains below visible options after extension change");
                Go("下载");
                CheckPage(downloads);
                DesktopTests.Check(threshold.SelectedIndex==(enable?2:0)&&parallel.Text==(save?config.FastJobs.ToString():"3"),"tabs retain unsaved download settings");
                if(save)saveButton.PerformClick();
                else settings.Close();
            }));
            Settings();
        }
        var beforeCancel=config;
        ConfigureExtension(true,false);
        DesktopTests.Check(config==beforeCancel,"cancel preserves download configuration");
        DesktopTests.Check(!prefs.MikanEnabled&&prefs.SimplifiedFloor==3,"cancel discards staged extension and speed");
        File.WriteAllText($"calendar/mikan-{Quarter(DateTime.Today)}.html",
            """<div data-dayofweek="2"><li><a href="/Home/Bangumi/21">测试乙</a></li></div>""");
        bool MikanButton()=>calendarPanel.Controls.OfType<SoftButton>().Any(b=>b.Visible&&b.Text=="打开蜜柑");
        ConfigureExtension(true,true);
        DesktopTests.Check(LibraryPrefs.Read().MikanEnabled&&MikanButton(),"enable persists and shows calendar entry");
        ConfigureExtension(false,true);
        DesktopTests.Check(LibraryPrefs.Read().SimplifiedFloor==2,"settings save 2 MiB/s");
        DesktopTests.Check(!LibraryPrefs.Read().MikanEnabled&&!MikanButton(),"disable persists and hides calendar entry");
        void SaveFailure(){
            BeginInvoke((Action)(()=>{
                var settings=OwnedForms.Single(x=>x.Text=="设置");
                var downloads=settings.Controls.OfType<Panel>().Single(c=>c.AccessibleName=="下载");
                var notices=downloads.Controls.OfType<SwitchBox>().Single(c=>c.Text=="桌面通知");
                DesktopTests.Check(File.Exists("library.json"),"preferences file exists before the rejected save");
                bool original=prefs.DesktopNotices;
                notices.Checked=!original;
                bool rejected=false,rolled=false;string unexpected="";
                File.SetAttributes("library.json",File.GetAttributes("library.json")|FileAttributes.ReadOnly);
                try{settings.Controls.OfType<SoftButton>().Single(b=>b.Text=="保存").PerformClick();}
                catch(Exception ex)when(ex is UnauthorizedAccessException or IOException){
                    rejected=true;rolled=notices.Checked==original&&prefs.DesktopNotices==original;
                }
                catch(Exception ex){unexpected=ex.GetType().Name;}
                finally{
                    File.SetAttributes("library.json",File.GetAttributes("library.json")&~FileAttributes.ReadOnly);
                    settings.Close();
                }
                DesktopTests.Check(rejected,"read-only preferences reject the save");
                DesktopTests.Check(unexpected=="","rejected save surfaces an IO error, saw "+unexpected);
                DesktopTests.Check(rolled,"rejected save rolls the notification switch back to the stored value");
                DesktopTests.Check(LibraryPrefs.Read().DesktopNotices==original,"rejected save leaves stored preferences untouched");
            }));
            Settings();
        }
        SaveFailure();
        navigation[1].PerformClick();
        SelectDay(-1);
        var files=cache!=null&&Directory.Exists(cache)?Directory.GetFiles(cache,"*.jpg"):[];
        int i=0;
        foreach(var p in shelf.Controls.OfType<Poster>()){
            if(i<files.Length)p.Cover=covers[p.Id]=Image.FromFile(files[i++]);
        }
        foreach(var j in state.Jobs.Values)tasks[j.Hash]=new(j.Hash,j.Title,j.Episode<3?"stoppedUP":j.Episode==3?"downloading":"queuedDL",j.Episode<3?1:.18,10000,"",j.Folder,1000);
        status.Text="18:35 已同步";modeName.Text="1 MiB/s  ·  同时下 2 集";Render();
        ShowInTaskbar=false;Opacity=0;Show();Application.DoEvents();PerformLayout();
        if(Environment.GetEnvironmentVariable("MIKU_BENCH_CALENDAR")=="1"){
            var timer=System.Diagnostics.Stopwatch.StartNew();
            for(int j=0;j<300;j++)Render();
            Console.WriteLine($"300 library updates: {timer.Elapsed.TotalMilliseconds:F1} ms");
        }
        void Snapshot(string file){
            using var bitmap=new Bitmap(Width,Height);
            DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));
            bitmap.Save(file+".png",ImageFormat.Png);
        }
        void SearchTest(string name){
            var frame=(SearchField)search.Parent!;
            Application.DoEvents();
            DesktopTests.Check(search.Left>=frame.LogicalToDeviceUnits(32)&&search.Right<=frame.Width-frame.LogicalToDeviceUnits(search.TextLength==0?59:33)
                &&Math.Abs(2*search.Top+search.Height-frame.Height)<=1,"search alignment "+name);
            using var b=new Bitmap(frame.Width,frame.Height);
            frame.DrawToBitmap(b,frame.ClientRectangle);b.Save(name+".png",ImageFormat.Png);
        }
        foreach(bool dark in new[]{true,false}){
            SetTheme(dark);
            var buttons=Controls.OfType<SoftButton>().Where(x=>x.Visible).ToArray();
            using var bg=new Bitmap(ClientSize.Width,ClientSize.Height);
            using(var g=Graphics.FromImage(bg))DrawSurface(g);
            foreach(var b in buttons){
                using var pixels=new Bitmap(b.Width,b.Height);
                b.DrawToBitmap(pixels,b.ClientRectangle);
                bool Matches(int x,int y){
                    var expected=bg.GetPixel(b.Left+x,b.Top+y);var color=pixels.GetPixel(x,y);
                    return Math.Abs(expected.R-color.R)+Math.Abs(expected.G-color.G)+Math.Abs(expected.B-color.B)<10;
                }
                if(!Matches(0,0)||!Matches(b.Width-1,b.Height-1)||!Matches(b.Width-1,2))
                    throw new InvalidDataException("button edge "+b.Text);
        if(b==appearance||b.Text=="新番表")pixels.Save((dark?"dark-":"light-")+(b==appearance?"theme":"calendar")+".png",ImageFormat.Png);
            }
            DesktopTests.Check(buttons.Length>8,"button pixels match surface "+dark);
            foreach(var sidebarSwitch in new[]{floatButton,syncButton}){
                bool original=sidebarSwitch.Checked;
                foreach(bool on in new[]{true,false}){
                    sidebarSwitch.Checked=on;
                    using var pixels=new Bitmap(sidebarSwitch.Width,sidebarSwitch.Height);
                    sidebarSwitch.DrawToBitmap(pixels,sidebarSwitch.ClientRectangle);
                    foreach(int x in new[]{0,sidebarSwitch.Width-1})foreach(int y in new[]{0,sidebarSwitch.Height-1})
                        DesktopTests.Check(pixels.GetPixel(x,y)==bg.GetPixel(sidebarSwitch.Left+x,sidebarSwitch.Top+y),"switch corner matches sidebar "+dark+" "+on);
                }
                sidebarSwitch.Checked=original;
            }
            if(dark){
                using var face=new Bitmap(art.Width,art.Height);
                art.DrawToBitmap(face,art.ClientRectangle);
                face.Save("avatar-dark.png",ImageFormat.Png);
                // Every row crossing the top-left arc must start with a partly
                // white pixel. A hard Region clip jumps straight to pure white.
                int blended=0;
                for(int y=2;y<art.Height/4;y++){
                    for(int x=0;x<art.Width/2;x++){
                        var c=face.GetPixel(x,y);
                        if(Math.Max(c.R,Math.Max(c.G,c.B))>70){
                            if(c.R<245||c.G<245||c.B<245)blended++;
                            break;
                        }
                    }
                }
                Console.WriteLine($"avatar rim blended rows={blended}/{art.Height/4-2}");
                DesktopTests.Check(blended>art.Height/8,"avatar rounded rim is anti-aliased");
            }
        }
        ExerciseWindowAndFloat();
        ExerciseFloatTheme();
        Switch(true);ExerciseEpisodePlan();
        PickSeason();
        PickSeason();
        DesktopTests.Check(seasonPopup==null,"second quarter click closes");
        PickDay();PickDay();
        DesktopTests.Check(dayPopup==null,"second weekday click closes");
        PickSeason();
        var dropdown=seasonPopup!;
        // The quarter picker is a button panel again, so its keys are hosted
        // controls rather than menu rows.
        var quarterPanel=(Panel)((ToolStripControlHost)dropdown.Items[0]).Control;
        var quarterKeys=quarterPanel.Controls.OfType<SoftButton>().ToArray();
        DesktopTests.Check(dropdown.Visible&&quarterKeys.Length==7&&quarterKeys.All(b=>quarterPanel.ClientRectangle.Contains(b.Bounds)),"quarter popup fits");
        quarterKeys.Single(b=>b.Text=="全部季度").PerformClick();
        IndexSeason(202607,[new("8000","春日来信","",2,""),new("8002","像风一样","",1,"")]);
        IndexSeason(202610,[new("8000","春日来信","",3,""),new("8001","城市的另一面","",2,"")]);
        SelectSeason(202607);
        SelectDay(2);
        DesktopTests.Check(shelf.Controls.OfType<Poster>().Single().Id=="8000","library summer Tuesday");
        DesktopTests.Check(summary.Text=="1 部  ·  2 集可播放","library summary counts only the filtered shelf");
        SelectSeason(202610);
        DirectStore.All["820000000"]=new(){Id="820000000",Title="直连",Day=2,Season=202610};
        DesktopTests.Check(VisibleShow("820000000","直连"),"direct subscription matches its own quarter and weekday");
        DirectStore.All["820000000"].Season=202607;
        DesktopTests.Check(!VisibleShow("820000000","直连"),"direct subscription outside selected quarter");
        DirectStore.All.Remove("820000000");
        DesktopTests.Check(shelf.Controls.OfType<Poster>().Single().Id=="8001","library autumn Tuesday");
        search.Text="春日";
        DesktopTests.Check(!shelf.Controls.OfType<Poster>().Any(),"combined search and schedule");
        search.Clear();SelectDay(-1);SelectSeason(0);
        DesktopTests.Check(shelf.Controls.Count==8,"unlisted shows retained");
        {
            if(Environment.GetEnvironmentVariable("MIKU_SAMPLE") is string sample)
                File.Copy(Path.Combine(sample,"mikan-202610.html"),"calendar/mikan-202610.html",true);
            else File.WriteAllText("calendar/mikan-202610.html","<div data-dayofweek=\"2\">"+
                string.Concat(Enumerable.Range(4058,36).Select(id=>$"<li><a href=\"/Home/Bangumi/{id}\">{(id==4058?"乱世千金":"示例")} {id}</a></li>"))+"</div>");
            File.SetLastWriteTimeUtc("calendar/mikan-202610.html",DateTime.UtcNow);
            bool passed=false;
            string? destination=null;
            OpenCalendarLink=url=>destination=url;
            prefs.MikanEnabled=true;prefs.CalendarSource="mikan";
            CalendarView();
            var dialog=calendarPanel;
            var panel=calendarGrid;
            var load=reloadCalendar!(new DateTime(2026,10,1));
            var deadline=Environment.TickCount64+6000;
            while(!load.IsCompleted&&Environment.TickCount64<deadline){Application.DoEvents();Thread.Sleep(5);}
            DesktopTests.Check(load.IsCompletedSuccessfully&&panel.Items.Count>0,"embedded calendar loads cached season");
            try{
                var controls=dialog.Controls.OfType<SoftButton>().ToArray();
                var labels=controls.Select(b=>b.Text).ToArray();
                bool fit=controls.All(b=>dialog.ClientRectangle.Contains(b.Bounds)&&
                    TextRenderer.MeasureText(b.Text,b.Font).Width<b.Width&&
                    controls.All(other=>other==b||!b.Bounds.IntersectsWith(other.Bounds)));
                var tuesday=controls.Single(b=>b.Text=="周二");
                var all=controls.Single(b=>b.Text=="全部");
                var original=panel.Items.ToArray();
                var box=calendarQuery;
                box.Text="乱世千金";
                DesktopTests.Check(panel.Items.Single().Id=="4058","calendar title search");
                box.Text=" A&B + 中文 ";
                box.Focus();
                typeof(TextBox).GetMethod("OnKeyDown",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(box,[new KeyEventArgs(Keys.Enter)]);
                var history=OwnedForms.OfType<HistoryForm>().Single();
                DesktopTests.Check(destination==null&&history.Visible&&panel.Items.Count==0,"Enter opens history without replacing current results");
                HistoryChecks(history);
                history.Close();
                box.Clear();
                var keyFlags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
                // There is no keyboard cursor any more: a key press must not open
                // a title, move a selection or scroll the grid.
                string? opened=null;
                panel.OpenTitle=id=>opened=id;
                typeof(CalendarGrid).GetMethod("OnKeyDown",keyFlags)!.Invoke(panel,[new KeyEventArgs(Keys.End)]);
                typeof(CalendarGrid).GetMethod("OnKeyDown",keyFlags)!.Invoke(panel,[new KeyEventArgs(Keys.Enter)]);
                DesktopTests.Check(opened==null,"calendar takes no keyboard selection");
                tuesday.PerformClick();
                bool hidden=panel.Items.All(a=>a.Day==2);
                all.PerformClick();
                DesktopTests.Check(hidden&&original.SequenceEqual(panel.Items)&&panel.Controls.Count==0,
                    "calendar returns in order without per-title controls");
                if(Environment.GetEnvironmentVariable("MIKU_BENCH_CALENDAR")=="1"){
                    var watch=System.Diagnostics.Stopwatch.StartNew();
                    for(int k=0;k<10;k++){tuesday.PerformClick();all.PerformClick();}
                    Console.WriteLine($"10 calendar filter round trips {watch.Elapsed.TotalMilliseconds:F1} ms");
                    if(files.Length>=8){
                        var mock=original.Take(8).Select((item,n)=>item with{Id=(8000+n).ToString()}).ToArray();
                        int priorTiles=panel.TileCount;
                        panel.LoadImages=true;panel.Bind(mock);
                        using var draw=new Bitmap(panel.Width,panel.Height);
                        panel.DrawToBitmap(draw,panel.ClientRectangle);
                        int built=panel.TileCount;
                        DesktopTests.Check(built-priorTiles==8&&panel.ImageCount==8,"calendar rasterises visible cached covers");
                        panel.Bind([]);
                        DesktopTests.Check(panel.TileCount==built,"empty search preserves warm tiles");
                        panel.Bind(mock);
                        var filtered=mock.Take(4).ToArray();
                        panel.Bind(filtered);
                        panel.DrawToBitmap(draw,panel.ClientRectangle);
                        DesktopTests.Check(panel.TileCount==built&&panel.ImageCount==0,"weekday filter reuses rasterised cards without reloading covers");
                        panel.Bind(mock);
                        panel.DrawToBitmap(draw,panel.ClientRectangle);
                        watch.Restart();
                        for(int j=0;j<10;j++)panel.DrawToBitmap(draw,panel.ClientRectangle);
                        Console.WriteLine($"10 cached frames with 8 covers {watch.Elapsed.TotalMilliseconds:F1} ms");
                        watch.Restart();
                        for(int j=0;j<10;j++){
                            panel.Bind(filtered);panel.DrawToBitmap(draw,panel.ClientRectangle);
                            panel.Bind(mock);panel.DrawToBitmap(draw,panel.ClientRectangle);
                        }
                        Console.WriteLine($"10 weekday filter+repaint round trips {watch.Elapsed.TotalMilliseconds:F1} ms");
                        panel.LoadImages=false;panel.Bind(original);
                    }
                }
                tuesday.PerformClick();
                var posters=panel.Items;
                var target=posters.Single(p=>p.Id=="4058");
                var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
                var r=panel.Card(Array.IndexOf(posters.ToArray(),target));
                typeof(CalendarGrid).GetMethod("OnMouseMove",flags)!.Invoke(panel,[new MouseEventArgs(MouseButtons.None,0,r.Left+5,r.Top+5,0)]);
                bool hovered=calendarInfo.Text==target.Name&&calendarInfo.Text.Contains("乱世千金");
                typeof(CalendarGrid).GetMethod("OnMouseLeave",flags)!.Invoke(panel,[EventArgs.Empty]);
                bool left=calendarInfo.Text.StartsWith($"共 {posters.Count} 部");
                using var snapshot=new Bitmap(dialog.Width,dialog.Height);
                dialog.DrawToBitmap(snapshot,dialog.ClientRectangle with {Width=dialog.Width,Height=dialog.Height});
                snapshot.Save("calendar.png",ImageFormat.Png);
                var expected=Seasons.Parse(File.ReadAllText("calendar/mikan-202610.html")).Where(x=>x.Day==2).Select(x=>x.Id);
                passed=hovered&&left&&fit&&new[]{"冬季","春季","夏季","秋季"}.All(label=>labels.Count(x=>x==label)==1)&&
                    controls.Count(b=>b.AccessibleName?.EndsWith("月")==true)==4&&expected.SequenceEqual(posters.Select(p=>p.Id));
            }finally{OpenCalendarLink=Open;prefs.MikanEnabled=false;prefs.CalendarSource="yuc";Switch(true);}
            DesktopTests.Check(passed,"four seasons, Tuesday filter, full title on hover, visible bounds");
        }
        Console.WriteLine("Clients "+External.Installed(ExternalKind.Thunder)+" "+External.Installed(ExternalKind.BitComet));
        pause.Focus();SearchTest("empty");Snapshot("day");SetTheme(true);SearchTest("dark");
        search.Focus();search.Text="春日";SearchTest("typing");
        search.Clear();pause.Focus();SearchTest("cleared");Snapshot("night");SetTheme(false);
        DesktopTests.Check(BackColor==paper&&search.ForeColor==ink&&shelf.Controls.Count==8,"theme roundtrip");
        Switch(false);_=jobs.Handle;Render();
        var bar=jobActions.Where(b=>b.Top>=jobs.Bottom).OrderBy(b=>b.Left).ToArray();
        var add=jobActions.Where(b=>b.Bottom<=jobs.Top).OrderBy(b=>b.Left).ToArray();
        var sites=Controls.OfType<SoftButton>().Single(b=>b.Text=="资源站");
        DesktopTests.Check(bar.Length+add.Length==jobActions.Count&&add.Select(b=>b.Text).SequenceEqual(["添加磁链"])
            &&add.All(b=>b.Visible)&&sites.Visible,"direct download actions and resource sites");
        var normalWindowSize=Size;
        Size=MinimumSize;
        DesktopTests.Check(add[0].Left>priorityHint.Right&&add[0].Right<=jobs.Right+2
            &&search.Parent!.Right<refresh.Left&&pause.Right<sites.Left,"small window toolbar fits");
        Size=normalWindowSize;
        foreach(var button in add.Append(sites)){
            string? title=null;
            BeginInvoke((Action)(()=>{
                var modal=OwnedForms.Single(w=>w.Visible&&w.Modal);
                title=modal.Text;
                modal.Close();
            }));
            button.PerformClick();
            DesktopTests.Check(title==button.Text,"opens "+button.Text);
        }
        Switch(true);
        DesktopTests.Check(add.All(b=>!b.Visible)&&sites.Visible,"hide add actions outside downloads");
        Switch(false);
        DesktopTests.Check(bar.All(b=>b.Visible)&&bar.Zip(bar.Skip(1)).All(pair=>pair.First.Right<pair.Second.Left)
            &&bar[^1].Text=="打开目录","queue actions fit with directory last");
        bool downloadsVisible=false;
        BeginInvoke((Action)(()=>{
            var form=OwnedForms.Single(w=>w.Text=="设置");
            downloadsVisible=form.Controls.OfType<Panel>().Any(c=>c.AccessibleName=="下载"&&c.Visible);
            form.Close();
        }));
        jobActions.Single(b=>b.Text=="下载设置").PerformClick();
        DesktopTests.Check(downloadsVisible,"queue opens download settings directly");
        jobs.Items[0].Selected=jobs.Items[1].Selected=true;
        var prev=Selected().Select(x=>x.Hash).Order().ToArray();
        Render();
        DesktopTests.Check(prev.Length==2&&prev.SequenceEqual(Selected().Select(x=>x.Hash).Order()),"multi-selection retained after refresh");
        search.Text="春日";
        DesktopTests.Check(jobs.Items.Count==6,"search");
        search.Clear();
        void Key(Keys key){Message m=default;ProcessCmdKey(ref m,key);}
        Key(Keys.Escape);
        int changes=0;
        jobs.ItemSelectionChanged+=(_,_)=>changes++;
        void TapRow(int index){
            var r=jobs.Items[index].Bounds;
            var xy=(IntPtr)(((r.Top+r.Height/2)<<16)|(r.Left+10));
            SendMessageW(jobs.Handle,0x201,1,xy);
            SendMessageW(jobs.Handle,0x202,0,xy);
        }
        TapRow(0);TapRow(1);
        DesktopTests.Check(changes==2,"native clicks change exactly two rows without clearing prior selection");
        DesktopTests.Check(MarkedJobs().Length==2&&jobActions[0].Text=="移除所选","two rapid clicks keep both rows");
        var context=jobs.ContextMenuStrip!;
        void Right(int index){
            var rect=jobs.Items[index].Bounds;
            var xy=(IntPtr)(((rect.Top+rect.Height/2)<<16)|10);
            SendMessageW(jobs.Handle,0x204,2,xy);
            SendMessageW(jobs.Handle,0x205,0,xy);
        }
        Right(1);
        DesktopTests.Check(context.Visible&&context.Items[0].Text=="已选 2 项下载"&&jobs.Items[1].Focused&&MarkedJobs().Length==2,"right click inside group");
        using(var shot=new Bitmap(context.Width,context.Height)){
            context.DrawToBitmap(shot,context.ClientRectangle);
            shot.Save("queue-menu.png",ImageFormat.Png);
        }
        context.Close();
        Right(2);
        DesktopTests.Check(context.Visible&&jobs.Items[2].Focused&&jobs.Items[2].Selected&&MarkedJobs().Length==1&&
            !context.Items.Cast<ToolStripItem>().Any(i=>i.Available&&i.Text!.Contains("停止边看")),"right click replaces selection, no ordinary stop");
        SelectJobs(false);
        context.Items[^2].PerformClick();
        DesktopTests.Check(status.Text.Contains("重新打开菜单"),"stale menu never clears all");
        context.Close();
        jobs.Items[2].Focused=true;
        SendMessageW(jobs.Handle,0x7B,jobs.Handle,-1);
        DesktopTests.Check(context.Visible&&jobs.Items[2].Selected&&MarkedJobs().Length==1,"keyboard menu targets focus");
        BeginInvoke((Action)(()=>{
            var d=OwnedForms.Single(x=>x.Text=="移除并删除文件");
            var box=d.Controls.OfType<CheckBox>().Single();
            var action=d.Controls.OfType<SoftButton>().Single(x=>x.Text=="移除并回收文件");
            DesktopTests.Check(!box.Checked&&!action.Enabled&&d.ActiveControl==d.CancelButton,"recycle requires explicit opt-in");
            using(var initial=new Bitmap(d.Width,d.Height)){
                d.DrawToBitmap(initial,new Rectangle(Point.Empty,d.Size));
                initial.Save("queue-initial.png",ImageFormat.Png);
            }
            box.Checked=true;
            DesktopTests.Check(action.Enabled&&d.AcceptButton==d.CancelButton,"recycle still defaults to cancel");
            using var image=new Bitmap(d.Width,d.Height);
            d.DrawToBitmap(image,new Rectangle(Point.Empty,d.Size));
            image.Save("queue-recycle.png",ImageFormat.Png);
            d.DialogResult=DialogResult.Cancel;
        }));
        context.Items[^1].PerformClick();
        context.Close();
        jobs.Focus();
        Key(Keys.Shift|Keys.F10);
        DesktopTests.Check(context.Visible&&jobs.Items[2].Selected,"Shift F10 keeps selected row");
        BeginInvoke((Action)(()=>{
            var d=OwnedForms.Single(x=>x.Text=="移除任务");
            DesktopTests.Check(!d.Controls.OfType<CheckBox>().Single().Visible&&d.AcceptButton==d.CancelButton,"keep-only command has no recycle switch");
            d.DialogResult=DialogResult.Cancel;
        }));
        context.Items[^2].PerformClick();
        context.Close();
        SelectJobs(false);TapRow(0);TapRow(1);
        void MovingTap(int index,int move){
            var r=jobs.Items[index].Bounds;
            int x=jobs.ClientSize.Width/2;
            var xy=(IntPtr)(((r.Top+r.Height/2)<<16)|x);
            SendMessageW(jobs.Handle,0x201,1,xy);
            SendMessageW(jobs.Handle,0x200,1,xy+move);
            SendMessageW(jobs.Handle,0x202,0,xy+move);
        }
        var mayDrag=jobs.CanDragRow;
        jobs.CanDragRow=_=>false;
        MovingTap(2,LogicalToDeviceUnits(18));
        DesktopTests.Check(MarkedJobs().Length==3&&jobs.Items[2].Selected,"non-draggable row keeps a moving click");
        jobs.CanDragRow=_=>true;
        MovingTap(2,LogicalToDeviceUnits(5));
        DesktopTests.Check(MarkedJobs().Length==2&&!jobs.Items[2].Selected,"minor jitter still picks draggable rows");
        jobs.CanDragRow=mayDrag;
        DesktopTests.Check(jobs.Columns.Cast<ColumnHeader>().Sum(c=>c.Width)==jobs.ClientSize.Width,"queue has no native header gap with scrollbar");
        ToggleJob(jobs.Items[0]);
        DesktopTests.Check(MarkedJobs().Single().Hash==jobs.Items[1].Name,"second click deselects only its row");
        Key(Keys.Escape);
        search.Text="春日";
        DesktopTests.Check(jobs.Columns.Cast<ColumnHeader>().Sum(c=>c.Width)==jobs.ClientSize.Width,"short queue header fills right edge after filter");
        selectJobs.PerformClick();
        DesktopTests.Check(MarkedJobs().Length==6&&selectJobs.Text=="取消全选","button selects only filtered jobs");
        selectJobs.PerformClick();
        DesktopTests.Check(MarkedJobs().Length==0&&selectJobs.Text=="全选","clear all visible marks");
        Key(Keys.Control|Keys.A);
        DesktopTests.Check(MarkedJobs().Length==6&&MarkedJobs().All(j=>j.Name=="春日来信"),"select all respects title filter");
        Key(Keys.Escape);
        DesktopTests.Check(search.Text==""&&MarkedJobs().Length==6,"first escape only clears search");
        DesktopTests.Check(jobActions[2].Enabled,"pause is enabled for the active selected episode");
        Snapshot("downloads");
        Key(Keys.Escape);
        DesktopTests.Check(MarkedJobs().Length==0&&jobActions[0].Text=="清空全部","second escape clears selection and labels global action");
        DesktopTests.Check(!jobActions[0].Bounds.IntersectsWith(jobActions[1].Bounds),"download actions do not overlap");
        void CancelDelete(bool all){
            Form? shown=null;
            int count=state.Jobs.Count;
            BeginInvoke((Action)(()=>{
                var d=shown=OwnedForms.Single(x=>x.Text==(all?"清空全部任务":"移除任务"));
                DesktopTests.Check(!d.Controls.OfType<CheckBox>().Single().Checked,"deletion defaults to keep files");
                var cancel=(SoftButton)d.CancelButton!;
                DesktopTests.Check(d.ActiveControl==cancel&&d.AcceptButton==cancel&&cancel.Text.Contains("Enter"),"delete defaults to cancel");
                DesktopTests.Check(d.Controls.OfType<Label>().Any(x=>x.Text.Contains(all?$"全部 {count} 项":"所选 1 项")),"explicit delete scope");
                if(all)DesktopTests.Check(d.Controls.OfType<Label>().Any(x=>x.Text.Contains($"筛选外的 {count-6} 项")),"hidden tasks called out");
                using var bitmap=new Bitmap(d.Width,d.Height);
                d.DrawToBitmap(bitmap,new Rectangle(0,0,d.Width,d.Height));
                bitmap.Save(all?"delete-all.png":"delete-one.png",ImageFormat.Png);
                var enter=Message.Create(cancel.Handle,0x100,(IntPtr)Keys.Enter,0);
                DesktopTests.Check(cancel.PreProcessMessage(ref enter)&&d.DialogResult==DialogResult.Cancel,"Enter cancels removal");
            }));
            jobs.Focus();
            if(all)DesktopTests.Check(ClearCompletedDownloads().IsCompletedSuccessfully,"clear cancellation completes");
            else Key(Keys.Delete);
            DesktopTests.Check(shown is {IsDisposed:true,DialogResult:DialogResult.Cancel}&&state.Jobs.Count==count&&!working,
                "cancel closes the actual dialog and preserves downloads");
        }
        search.Text="春日";
        DesktopTests.Check(visibleJobCount==6&&MarkedJobs().Length==0&&jobActions[0].Enabled,"six visible and none selected before global clear");
        Snapshot("before-clear");
        CancelDelete(true);
        ToggleJob(jobs.Items[0]);
        DesktopTests.Check(MarkedJobs().Length==1&&jobActions[0].Text=="移除所选","one selected before deletion");
        Snapshot("before-delete");
        CancelDelete(false);
        Key(Keys.Escape);Key(Keys.Escape);
        Switch(true);Hide();
    }

    internal void CheckClearUI(){
        ShowInTaskbar=false;Opacity=0;Show();Switch(false);Application.DoEvents();
        void Capture(string name){
            using var image=new Bitmap(Width,Height);
            DrawToBitmap(image,new Rectangle(0,0,Width,Height));
            image.Save(name+".png",ImageFormat.Png);
        }
        Capture("empty-downloads");
        DesktopTests.Check(state.Jobs.Count==0&&!jobActions[0].Enabled&&!selectJobs.Enabled&&
            !jobActions[1].Enabled&&!jobActions[2].Enabled&&jobActions[7].Enabled,"empty list disables only unavailable task actions");
        Switch(true);
        var hint=shelf.Controls.OfType<Label>().Single().Text;
        DesktopTests.Check(hint.Contains("去新番表追番")&&hint.Contains(planButton.Text)&&!hint.Contains("下方")&&
            shelf.Controls.OfType<SoftButton>().Any(b=>b.Visible&&b.Text=="去新番表追番"),"empty guide matches visible controls");
        Capture("empty-shelf");
        Switch(false);
        var series=new Series("8011","0","春日来信");
        state.Jobs["8011-1"]=new("8011-1",series.Name,1,"剧集 1",1.ToString("x40"),state.FolderFor(series));
        Render();
        DesktopTests.Check(jobActions[0].Enabled&&!pause.Danger,"clear available and pause reversible");
        SelectJobs(true);
        var blank=(IntPtr)(((jobs.ClientSize.Height-3)<<16)|10);
        SendMessageW(jobs.Handle,0x204,2,blank);
        SendMessageW(jobs.Handle,0x205,0,blank);
        DesktopTests.Check(!jobs.ContextMenuStrip!.Visible&&MarkedJobs().Length==1,"blank right click keeps selection without menu");
        search.Text="无匹配";
        DesktopTests.Check(!jobActions[0].Enabled&&state.Jobs.Count==1,"zero search results protect hidden tasks");
        search.Clear();
        DesktopTests.Check(jobActions[0].Enabled,"clearing filter restores action");
        Hide();
    }

    void ExerciseEpisodePlan(){
        bool paused=state.DownloadsPaused;
        state.DownloadsPaused=true;
        var eps=new List<Episode>();
        foreach(string id in new[]{"9100","9101"})
            for(int i=1;i<=3;i++)eps.Add(new(id+"-"+i,id,"测试番剧 "+id,i,"测试标题",id+i,null,null));
        BeginInvoke((Action)(()=>{
            var f=Application.OpenForms.Cast<Form>().Single(x=>x.Text=="选集下载");
            var scope=f.Controls.OfType<ComboBox>().Single();
            var latest=f.Controls.OfType<CheckBox>().Single(b=>b.Text=="只追最新集");
            var list=f.Controls.OfType<ListView>().Single();
            var r=list.Items[0].Bounds;
            var xy=(IntPtr)(((r.Top+r.Height/2)<<16)|(list.ClientSize.Width-30));
            void TapTitle(){
                SendMessageW(list.Handle,0x201,1,xy);
                SendMessageW(list.Handle,0x200,1,xy+5);
                SendMessageW(list.Handle,0x202,0,xy+5);
            }
            TapTitle();
            DesktopTests.Check(list.CheckedItems.Count==1&&list.Items[0].Checked,"episode toggle works in final column");
            TapTitle();
            DesktopTests.Check(list.CheckedItems.Count==0,"episode row unchecks exactly once");
            scope.SelectedIndex=1;
            void Click()=>typeof(CheckBox).GetMethod("OnClick",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.Invoke(latest,[EventArgs.Empty]);
            Click();
            DesktopTests.Check(list.CheckedItems.Count==1&&((Episode)list.CheckedItems[0].Tag!).Key=="9100-3","first selection only checks the newest episode of this show");
            Click();DesktopTests.Check(!latest.Checked,"latest can be switched off");
            Click();scope.SelectedIndex=2;
            DesktopTests.Check(!latest.Checked,"other title remains independent");
            scope.SelectedIndex=0;
            DesktopTests.Check(latest.CheckState==CheckState.Indeterminate,"multi-title mixed rules");
            using var shot=new Bitmap(f.Width,f.Height);
            f.DrawToBitmap(shot,new Rectangle(0,0,f.Width,f.Height));shot.Save("plan.png",ImageFormat.Png);
            f.Controls.OfType<SoftButton>().Single(b=>b.Text=="保存计划").PerformClick();
        }));
        SelectEpisodes(false,false,["9100","9101"],eps);
        var persisted=LibraryPrefs.Read();
        DesktopTests.Check(state.DownloadsPaused&&persisted.LatestOnly.SetEquals(["9100"])&&persisted.Requested.SetEquals(["9100-3"]),"paused selections survive restart without resuming");
        state.DownloadsPaused=paused;
    }
    internal void ExerciseWindowAndFloat(){
        var start=ClientSize;
        var startState=WindowState;
        void LayoutAt(int w,int h,string name,bool maximized=false){
            if(maximized)WindowState=FormWindowState.Maximized;
            else{WindowState=FormWindowState.Normal;ClientSize=new Size(LogicalToDeviceUnits(w),LogicalToDeviceUnits(h));}
            Application.DoEvents();PerformLayout();Application.DoEvents();
            using var shot=new Bitmap(Width,Height);
            DrawToBitmap(shot,new Rectangle(0,0,Width,Height));
            shot.Save("window-"+name+".png",ImageFormat.Png);
            var visible=Controls.Cast<Control>().Where(c=>c.Visible).ToArray();
            var outside=visible.Where(c=>!ClientRectangle.Contains(c.Bounds))
                .Select(c=>c.GetType().Name+"["+c.Text.Replace("\n"," ")+"]"+c.Bounds).ToArray();
            DesktopTests.Check(outside.Length==0,"window layout contains controls @"+name+(outside.Length>0?" -> "+string.Join("; ",outside):""));
            var buttons=visible.OfType<SoftButton>().ToArray();
            var overlap=new List<string>();
            for(int a=0;a<buttons.Length;a++)for(int b=a+1;b<buttons.Length;b++)
                if(buttons[a].Bounds.IntersectsWith(buttons[b].Bounds))overlap.Add(buttons[a].Text+" × "+buttons[b].Text);
            DesktopTests.Check(overlap.Count==0,"window buttons do not overlap @"+name+(overlap.Count>0?" -> "+string.Join("; ",overlap):""));
            Console.WriteLine($"window {name}: client={ClientSize} window={Size} state={WindowState}");
        }
        try{
            CalendarView();
            LayoutAt(MinWidth,MinHeight,"calendar-min");
            DesktopTests.Check(calendarPanel.Controls.Cast<Control>().All(c=>calendarPanel.ClientRectangle.Contains(c.Bounds)),"minimum calendar bounds");
            SetTheme(true);LayoutAt(1240,760,"calendar-wide");SetTheme(false);
            Switch(true);
            LayoutAt(MinWidth,MinHeight,"min");
            LayoutAt(DesignWidth,DesignHeight,"default");
            LayoutAt(1240,760,"wide");
            LayoutAt(0,0,"maximized",true);
            Switch(false);LayoutAt(MinWidth,MinHeight,"queue-min");
            for(int pass=1;pass<=3;pass++){
                var sw=System.Diagnostics.Stopwatch.StartNew();
                for(int i=0;i<10;i++){CalendarView();Switch(true);Switch(false);}
                Console.WriteLine($"30 page switches {sw.Elapsed.TotalMilliseconds:F1} ms (run {pass})");
            }
            // A theme switch must not leave a window on screen whose Visible
            // property says it is hidden: releasing WM_SETREDRAW shows a held
            // window again, which painted the previous page's buttons over the
            // current one.
            foreach(var page in new[]{Page.Calendar,Page.Library,Page.Downloads}){
                SelectPage(page);SetTheme(true);SetTheme(false);
                DesktopTests.Check(OrphanCount(this)==0,"theme switch leaves no hidden window on screen @"+page);
            }
            ExerciseThemeFrames();
            Switch(false);
            DesktopTests.Check(Visible&&jobs.Visible&&!shelf.Visible&&!calendarPanel.Visible,"repeated navigation ends on queue");
        }finally{
            WindowState=FormWindowState.Normal;Application.DoEvents();ClientSize=start;WindowState=startState;Application.DoEvents();
        }
        bool showMain=false,hideBall=false,exitCalled=false;
        using var fw=new FloatWindow(()=>showMain=true,()=>hideBall=true,exit:()=>exitCalled=true);
        fw.Show();Application.DoEvents();
        using(var modal=new Form{Opacity=0,ShowInTaskbar=false}){
            bool ballEnabled=false,parentDisabled=false;
            modal.Shown+=(_,_)=>modal.BeginInvoke((Action)(()=>{
                ballEnabled=FloatWindow.IsWindowEnabled(fw.Handle);
                parentDisabled=!FloatWindow.IsWindowEnabled(Handle);
                modal.Close();
            }));
            modal.ShowDialog(this);
            DesktopTests.Check(ballEnabled&&parentDisabled,"floating window remains interactive with a modal sheet");
        }
        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        object? Field(string name)=>typeof(FloatWindow).GetField(name,flags)!.GetValue(fw);
        int Prop(string name)=>(int)typeof(FloatWindow).GetProperty(name,flags)!.GetValue(fw)!;
        int CardY(int logicalY)=>fw.LogicalToDeviceUnits(logicalY);
        void Call(string name,params object?[] args)=>typeof(FloatWindow).GetMethod(name,flags)!.Invoke(fw,args);
        void SnapshotFrame(string name){
            using var frame=new Bitmap(fw.ClientSize.Width,fw.ClientSize.Height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(frame))fw.DrawFrame(g);
            frame.Save("float-"+name+".png",ImageFormat.Png);
            bool isMini=(bool)Field("mini")!;
            int opaqueX=isMini?fw.LogicalToDeviceUnits(276):fw.Width/2;
            DesktopTests.Check(frame.GetPixel(0,0).A==0&&frame.GetPixel(opaqueX,CardY(44)).A>200,
                "float frame is transparent at the corner and opaque in the body "+name);
            if(isMini)DesktopTests.Check(frame.GetPixel(fw.Width/2,CardY(44)).A==0,"collapsed ball keeps the card-sized canvas transparent outside the circle");
        }
        byte[] SummaryFrame(double episodeProgress){
            fw.UpdateStats(7,46,.27,1048576,[new FloatEpisode("示例番剧",12,episodeProgress,1048576)]);
            using var frame=new Bitmap(fw.ClientSize.Width,fw.ClientSize.Height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(frame))fw.DrawFrame(g);
            using var stream=new MemoryStream();frame.Save(stream,ImageFormat.Png);return System.Security.Cryptography.SHA256.HashData(stream.ToArray());
        }
        DesktopTests.Check(SummaryFrame(.96).SequenceEqual(SummaryFrame(.12)),
            "compact floating summary renders aggregate progress, not the first active episode");
        fw.UpdateStats(0,0,0,0);
        void Click(int logicalX,int logicalY){
            var p=new Point(fw.LogicalToDeviceUnits(logicalX),CardY(logicalY));
            Call("OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,p.X,p.Y,0));
            Call("OnMouseUp",new MouseEventArgs(MouseButtons.Left,1,p.X,p.Y,0));
            Application.DoEvents();
            var until=Environment.TickCount64+1500;
            while((bool)Field("morphing")! && Environment.TickCount64<until){Application.DoEvents();Thread.Sleep(8);}
            Application.DoEvents();
            DesktopTests.Check(!(bool)Field("morphing")!,"float morph animation settles");
        }
        try{
            DesktopTests.Check(!(bool)Field("mini")!&&!(bool)Field("expanded")!&&
                fw.ClientSize==new Size(fw.LogicalToDeviceUnits(320),Prop("CardPx")),
                "compact summary opens without a transparent vertical extension");
            SnapshotFrame("summary");
            var cardCanvas=new Size(fw.LogicalToDeviceUnits(320),fw.LogicalToDeviceUnits(88));
            using(var layer=new Bitmap(cardCanvas.Width,cardCanvas.Height,PixelFormat.Format32bppPArgb))
            using(var frame=new Bitmap(cardCanvas.Width,cardCanvas.Height,PixelFormat.Format32bppPArgb)){
                using var g=Graphics.FromImage(frame);
                bool stable=true;
                for(int i=0;i<=24;i++){
                    float p=i/24f;
                    g.Clear(Color.Transparent);fw.DrawMotion(g,layer,p,0);
                    int cx=(int)Math.Round((276-235*p)*cardCanvas.Width/320);
                    stable&=frame.GetPixel(cx,cardCanvas.Height/2).A==255;
                    for(int x=0;x<cardCanvas.Width;x+=4)
                        if(Math.Abs(x-cx)>fw.LogicalToDeviceUnits(40)&&frame.GetPixel(x,cardCanvas.Height/2).A>0)stable=false;
                }
                DesktopTests.Check(stable,"smooth transition has one opaque avatar throughout 25 frames");
            }
            var summaryRect=new Rectangle(fw.Location,fw.ClientSize);
            Click(160,40);
            DesktopTests.Check((bool)Field("mini")!&&fw.ClientSize==new Size(fw.LogicalToDeviceUnits(320),Prop("CardPx")),
                "left click folds the summary into a 76px avatar ball on the fixed card canvas");
            DesktopTests.Check(fw.Bounds==summaryRect,
                "collapsing keeps the exact window rectangle; only content moves");
            SnapshotFrame("ball");
            DesktopTests.Check(Field("portrait") is Bitmap && Field("downloadingPortrait") is Bitmap,
                "both floating faces are embedded");
            fw.UpdateStats(0,1,.5,1024,[new FloatEpisode("示例番剧",1,.5,1024)]);
            SnapshotFrame("ball-active");
            fw.UpdateStats(0,1,.5,0);
            SnapshotFrame("ball-idle");
            DesktopTests.Check(!File.ReadAllBytes("float-ball.png").SequenceEqual(File.ReadAllBytes("float-ball-active.png"))
                && File.ReadAllBytes("float-ball.png").SequenceEqual(File.ReadAllBytes("float-ball-idle.png")),
                "ball swaps on download and returns to the idle face without a resize");
            Click(276,44);
            DesktopTests.Check(!(bool)Field("mini")!&&!(bool)Field("expanded")!,"left click restores the previous summary state");
            DesktopTests.Check(fw.Bounds==summaryRect,"expanding back never resizes the floating window");
            var summaryAgain=fw.RealBounds;
            bool Anchored()=>fw.RealBounds.Right==summaryAgain.Right&&
                ((bool)Field("alignBottom")!?fw.RealBounds.Bottom==summaryAgain.Bottom:fw.RealBounds.Top==summaryAgain.Top)&&
                fw.RealBounds.Height==Prop("ContentPx");
            Click(270,65);
            DesktopTests.Check(!(bool)Field("mini")! && (bool)Field("expanded")!,"details button expands the card");
            DesktopTests.Check(Anchored(),
                "details expansion also keeps the nearest screen-edge anchor");
            var rows=Enumerable.Range(1,20).Select(n=>new FloatEpisode("示例番剧",n,n/20.0,n*1024)).ToArray();
            fw.UpdateStats(0,20,.5,1048576,rows);Application.DoEvents();
            DesktopTests.Check((int)Field("capacity")!>=6&&Prop("Pages")>=2,"float details adapt capacity to the working area");
            SnapshotFrame("details");
            Call("OnMouseWheel",new MouseEventArgs(MouseButtons.None,0,10,10,-120));
            DesktopTests.Check((int)Field("page")! == 1,"mouse wheel moves to the next details page");
            SnapshotFrame("details-page2");
            Call("OnMouseWheel",new MouseEventArgs(MouseButtons.None,0,10,10,120));
            DesktopTests.Check((int)Field("page")! == 0,"mouse wheel returns to the previous details page");
            var menu=fw.ContextMenuStrip??throw new InvalidDataException("float context menu missing");
            void OpenMenu()=>menu.GetType().GetMethod("OnOpening",flags)!.Invoke(menu,[new System.ComponentModel.CancelEventArgs()]);
            OpenMenu();
            var items=menu.Items.OfType<ToolStripMenuItem>().ToArray();
            DesktopTests.Check(items.Length==5&&items[4].Text=="退出米库追番"&&items[0].Text=="打开米库追番"&&items[1].Text=="缩为小球"&&items[2].Text=="收起详情"&&items[3].Text=="隐藏悬浮窗",
                "float context menu offers open, fold, details and hide");
            items[0].PerformClick();
            DesktopTests.Check(showMain,"float context menu opens the main window");
            items[3].PerformClick();
            DesktopTests.Check(hideBall&&!exitCalled,"float context menu hides the ball");
            items[4].PerformClick();DesktopTests.Check(exitCalled,"floating exit invokes the main quit handler");
            Click(160,40);
            DesktopTests.Check((bool)Field("mini")!,"summary click folds again for menu text check");
            OpenMenu();items=menu.Items.OfType<ToolStripMenuItem>().ToArray();
            DesktopTests.Check(items[1].Text=="展开悬浮窗"&&items[2].Text=="展开详情","mini context menu offers restore and details");
            Click(276,44);
            DesktopTests.Check(!(bool)Field("mini")!&&(bool)Field("expanded")!,"clicking the mini ball returns to the previous expanded details state");
            Click(160,40);
            DesktopTests.Check((bool)Field("mini")!,"mini ball is ready for the context-menu details path");
            OpenMenu();items=menu.Items.OfType<ToolStripMenuItem>().ToArray();
            DesktopTests.Check(items[2].Text=="展开详情","mini context menu offers expanding details");
            items[2].PerformClick();Application.DoEvents();
            var settle=Environment.TickCount64+1500;
            while((bool)Field("morphing")!&&Environment.TickCount64<settle){Application.DoEvents();Thread.Sleep(8);}
            Application.DoEvents();
            DesktopTests.Check(!(bool)Field("mini")!&&(bool)Field("expanded")!&&
                Anchored()&&Prop("ContentPx")>fw.LogicalToDeviceUnits(88),
                "展开详情 from the mini ball restores the card, shows the details drawer and keeps the anchored edge");
            SnapshotFrame("mini-details");
        }finally{fw.Hide();}
    }
}
