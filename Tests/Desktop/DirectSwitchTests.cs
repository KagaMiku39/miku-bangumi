using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;

static partial class DesktopTests {
    sealed class SwitchQb:HttpMessageHandler {
        internal List<Transfer> Tasks=[];
        internal int Adds,Stops,Unexpected,Steps;
        internal string StopBody="";
        internal long Limit;
        internal Action<string>? OnRequest;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
            string path=request.RequestUri!.AbsolutePath;
            var response=new HttpResponseMessage();
            switch(path){
                case "/transfer/info":response.Content=JsonContent.Create(new{dl_rate_limit=Limit,connection_status="connected"});break;
                case "/torrents/info":response.Content=JsonContent.Create(Tasks.ToArray());break;
                case "/torrents/add":Adds++;response.Content=new StringContent("Ok.");break;
                case "/torrents/increasePrio":
                    if(request.Content!.ReadAsStringAsync(token).GetAwaiter().GetResult()!="hashes="+Tasks[1].hash)Unexpected++;
                    Steps++;break;
                case "/torrents/stop":Stops++;StopBody=request.Content!.ReadAsStringAsync(token).GetAwaiter().GetResult();break;
                default:Unexpected++;throw new InvalidDataException(path);
            }
            OnRequest?.Invoke(path);
            return Task.FromResult(response);
        }
    }

    static Task RunSwitchCases()=>Task.Run(async()=>{
        string cwd=Directory.GetCurrentDirectory();
        string root=Directory.CreateDirectory("switch-tests").FullName;
        try{
            var timedOut=Desk.SwitchFailure(new Job("1-2","示例番剧",2,"","hash",""),new TaskCanceledException());
            Check(!timedOut.Warning&&timedOut.Message=="换源 · 示例番剧 第 2 集 · 检查超时，稍后复查",
                "switch timeout is a normal retry note, not a sticky unfinished warning");
            var failed=Desk.SwitchFailure(new Job("1-2","示例番剧",2,"","hash",""),new InvalidDataException());
            Check(failed.Warning&&failed.Message=="换源检查未完成 · 示例番剧 第 2 集 · InvalidDataException",
                "unexpected switch failures remain visible warnings without losing their type");
            var watch=new DirectSwitchWatch();
            for(int i=0;i<=40;i++){
                watch.Observe("test",true,i*3000);
                if(i==39)Check(!watch.Ready("test",117000),"B0 waits full interval");
            }
            Check(watch.Ready("test",120000)&&!watch.Ready("test",131000),"B0 continuous 120 seconds and freshness");
            watch.Observe("test",true,131000);
            Check(!watch.Ready("test",131000),"B0 gap resets");
            watch.Observe("test",false,132000);watch.Observe("test",true,135000);
            Check(!watch.Ready("test",135000)&&new LibraryPrefs().AutoSwitchWeakSource,"B0 interruption and enabled default");
            const string info="d6:lengthi100e4:name5:a.mkv12:piece lengthi100e6:pieces20:12345678901234567890e";
            byte[] seed=Encoding.ASCII.GetBytes("d4:info"+info+"e");
            string hash=Convert.ToHexStringLower(SHA1.HashData(Encoding.ASCII.GetBytes(info)));
            const string title="月光旅人 第二季";
            var index=new AliasIndex("8001",title);
            var candidate=new DirectRelease("NYAA","[New] 月光旅人 S02E03 [简][1080p]",hash,"","",3,300,400L<<20,5);
            const long Mi=1048576;
            foreach(int floor in new[]{2,3,5}){
                Check(!SourceTrial.Faster(floor*Mi,0,10*Mi,90*Mi,20*Mi,0,floor),"trial floor protected "+floor);
                Check(SourceTrial.Faster(Mi,Mi,2*Mi,90*Mi,90*Mi,2,floor),"trial bilingual +1 "+floor);
                Check(!SourceTrial.Faster(Mi,Mi,2*Mi-1,90*Mi,90*Mi,1,floor),"trial traditional absolute "+floor);
            }
            Check(!SourceTrial.Faster(Mi,Mi,3*Mi,10*Mi,300*Mi,0,3),"trial won't lose late progress");
            Check(!SourceTrial.Faster(Mi,Mi,2*Mi,100*Mi,180*Mi,0,3),"trial has ETA safety margin");
            Check(!SourceTrial.Faster(Mi,Mi,4*Mi,0,20*Mi,0,3),"completed never restarts");
            Check(!SourceTrial.Faster(0,0,0,1000,1000,0,3),"dead alternative rejected");
            var slow=new Transfer("old","old","stalledDL",.001,0,"","C:\\tmp",900000,downloaded:1000);
            Check(SourceTrial.Weak(slow,0,3)&&!SourceTrial.Weak(slow,null,3),"partial needs rolling measurement");
            foreach(string phase in new[]{"stoppedDL","queuedDL","checkingDL","error","missingFiles","pausedDL"})
                Check(!SourceTrial.Weak(slow with{state=phase},0,3),"no trial while "+phase);
            var run=new WeakRun();
            for(int n=0;n<60;n++)run.Observe("o",slow,true,n*3000);
            Check(!run.Ready("o",177000)&&run.Observe("o",slow,true,180000),"partial waits uninterrupted 180s");
            Check(!run.Observe("o",slow,true,191000),"partial polling gap resets");
            Check(Desk.SeriesGaps([23,46],46,n=>n>=22).SequenceEqual(Enumerable.Range(1,21))&&Desk.EpisodeSpan([1,2,3,5,6,9])=="1–3、5–6、9","season gap summary");
            var history=new DirectSpeeds("seed-guard.json");
            var alternate=candidate with{Title="[G] 月光旅人 S02E03 [1080p][CHS/CHT&JPN]",Score=200,Hash=new('c',40),Seeders=30,TorrentUrl="https://nyaa.si/download/1.torrent"};
            Check(Desk.SimplifiedDual(alternate.Title)&&history.Pick([candidate with{Seeders=0},alternate],3)==alternate&&
                history.Pick([candidate with{Seeders=1},alternate],3)==alternate,"active simplified Japanese beats zero/sparse swarm");
            Check(Desk.SeedFallback(candidate,[candidate,alternate with{Episode=2},alternate with{Seeders=0}],_=>false)==null&&
                Desk.SeedFallback(candidate,[alternate],_=>true)==null&&Desk.SeedFallback(candidate,[alternate],_=>false)==alternate,
                "metadata retry only on same episode new seeded hash");
            var bonusIndex=new AliasIndex("8002","月光旅人");
            foreach(string tag in new[]{"OVA","SP02","OAD","特典","18.5","NCOP","ED"}){
                var bonusTitle=$"[G][月光旅人][1080p][{tag}][CHS]";
                Check(Desk.ExtraTag(bonusIndex,bonusTitle)!=null&&Desk.ExtraTag(bonusIndex,bonusTitle.Replace("月光旅人","月光旅人 第二季"))==null,"same season bonus "+tag);
            }
            foreach(string tag in new[]{"12.5","第12.5话","EP012.5","１２．５"})
                Check(Desk.ExtraTag(bonusIndex,$"月光旅人 [{tag}][1080p][CHS]")?.Label=="12.5","canonical half "+tag);
            foreach(string tag in new[]{"OP","ED","NCOP01","NCED2"})
                Check(Desk.ExtraTag(bonusIndex,$"月光旅人 [{tag}][1080p][10bit][無字幕]")!=null,"raw music "+tag);
            foreach(string tag in new[]{"SP","OAD","OVA","12.5","特典"})
                Check(Desk.ExtraTag(bonusIndex,$"月光旅人 [{tag}][1080p][无字幕]")==null,"spoken bonus needs subtitles "+tag);
            Check(Desk.ExtraTag(bonusIndex,"月光旅人 [SP01][OVA][1080p][CHS]")==null,"ambiguous extras");
            foreach(string tag in new[]{"OVA","OAD","SP02","12.5","NCOP","NCED"}){
                string lang=tag.StartsWith("NC")?"无字幕":"CHS";
                var rss=System.Text.Encoding.UTF8.GetBytes($"<rss><item><title>月光旅人 [{tag}][1080p][{lang}]</title><link>https://nyaa.si/download/1.torrent</link><infoHash>{new string('a',40)}</infoHash></item></rss>");
                Check(Desk.ParseNyaa(bonusIndex,rss).Count==0&&Desk.ParseNyaa(bonusIndex,rss,extrasOnly:true).Single() is
                    {Episode:0,ExtraLabel:not null},"extras only via supplement feed "+tag);
            }
            foreach(string kind in new[]{"OVA","OAD","SP","特典"}){
                string separate=$"[G] 月光旅人 [{kind}][01][1080p]";
                Check(Desk.ExtraTag(bonusIndex,separate+"[CHS]")?.Label==kind+"1"&&
                    Desk.ExtraTag(bonusIndex,separate)==null,"separate bonus number requires subtitles "+kind);
            }
            Check(Desk.ExtraTag(bonusIndex,"[G] 月光旅人 [OVA][1080p][01][CHS]")?.Label=="OVA1"&&
                Desk.ExtraTag(bonusIndex,"[G] 月光旅人 [OVA][2160p][01][CHS]")==null&&
                Desk.ExtraTag(bonusIndex,"[G] 月光旅人 [OVA][1080p][01][02][CHS]")==null,"keep metadata when extracting one bonus track");
            foreach(string half in new[]{"第2.5回","2.5v2"})
                Check(Desk.ExtraTag(bonusIndex,$"[G] 月光旅人 - {half} [1080p][CHS]")?.Label=="2.5","half variant "+half);
            Check(Desk.ExtraOrder(null)<Desk.ExtraOrder("OVA")&&Desk.ExtraOrder("特典")<Desk.ExtraOrder("NCOP")&&Desk.ExtraOrder("OP")<Desk.ExtraOrder("ED"),"bonus playback order");
            Check(Desk.ExtraTag(bonusIndex,"月光旅人 [OP][01][1080p][CHS]")?.Label=="OP1"&&
                bonusIndex.Analyze("月光旅人 [OP][01][1080p][CHS]").episode==0,"separate track is not an episode");
            Check(Desk.ExtraTag(bonusIndex,"月光旅人 [OP] S01E02 [1080p]")==null,"raw music cannot claim numbered release");
            var schedule=new State();
            schedule.Jobs["1-extra-012.5"]=new("1-extra-012.5","月光旅人",0,"","bonus",slow.save_path);
            Check(Desk.HasExtra(schedule,"1","12.5",bonusIndex)&&!Desk.HasExtra(schedule,"2","12.5",bonusIndex),"legacy padded half remains reserved per show");
            schedule.Jobs["1-extra-OVA"]=new("1-extra-OVA","月光旅人",0,"[G] 月光旅人 [OVA][01][1080p][CHS]","old-ova",slow.save_path);
            Check(Desk.HasExtra(schedule,"1","OVA1",bonusIndex)&&!Desk.HasExtra(schedule,"1","OVA2",bonusIndex)&&
                !Desk.HasExtra(schedule,"2","OVA1",bonusIndex),"legacy bare bonus key covers only its numbered track");
            schedule.Jobs["1-46"]=new("1-46","月光旅人",46,"","old",slow.save_path);
            var latest=new Dictionary<string,Transfer>{{"old",slow with{progress=1,state="stoppedUP"}}};
            Check(Desk.LatestComplete("1",46,schedule,latest)&&!Desk.LatestComplete("1",47,schedule,latest),"latest first without episodes 1-45");
            latest["old"]=slow;
            Check(!Desk.LatestComplete("1",46,schedule,latest),"extras wait for latest");
            foreach(var tag in new[]{"[11][CHS/CHT]+[NCOP_ED_01]","[11/NCOPED_02][CHS/CHT&JPN]"}){
                string original="[G][月光旅人][1080p]"+tag;
                var episode=candidate with{Title=original,Episode=11};
                string[] paths=["show[11][1080p].mkv","show[11][1080p].chs.ass","show[NCOP_ED_01].mp4"];
                Check(bonusIndex.Analyze(Desk.EpisodeTitle(original)).episode==11&&Desk.EpisodeFiles(episode,paths)!.SequenceEqual(paths.Take(2)),"split credits "+tag);
                try{Desk.EpisodeFiles(episode,[..paths,"other[12][1080p].mp4"]);Check(false,"wrong episode");}catch(InvalidDataException){Check(true,"other episode rejected");}
            }
            foreach(string scenario in new[]{"chain","lostReceipt","badReceipt","restartPaused","restartStall","manualQueue","success","episode","plan","backfill","partial","almostDone","oldPaused","save","commit","stop","timeout","failure","pause","quit","unsubscribe",
                "manual","blocked","override","limit","progress","bytes","duplicate","existing","folder","late","wrong","content",
                "pausedNew","noBytes","Prepared","Submitted","Verified","missing","changed","interrupted","shared","weak","limitedNew"}){
                Directory.SetCurrentDirectory(Directory.CreateDirectory(Path.Combine(root,scenario)).FullName);
                string library=Directory.CreateDirectory("Anime").FullName;
                string folder=Directory.CreateDirectory(Path.Combine(library,title)).FullName;
                string sentinel=Path.Combine(folder,"keep.mkv");
                File.WriteAllText(sentinel,"keep");
                var old=new Job("8001-3",title,3,"[Old] 月光旅人 S02E03 [简][1080p]",new('a',40),folder,
                    Size:400L<<20,Origin:scenario switch{"manual"=>JobOrigin.ManualMagnet,"plan"=>JobOrigin.ManualPlan,"backfill"=>JobOrigin.Backfill,"episode" or "partial" or "almostDone"=>JobOrigin.DirectSelection,_=>JobOrigin.AutoFollow});
                var zero=new Transfer(old.Hash,"old","stalledDL",0,0,sentinel,folder,100);
                var state=new State();state.Jobs[old.Key]=old;state.Save();
                var shadow=new DirectShadow();
                shadow.Observe([old],new Dictionary<string,Transfer>{{old.Hash,zero}});
                shadow.Outcomes[old.Hash].ActiveSeconds=152;
                shadow.Outcomes[old.Hash].ZeroSeconds=152;
                shadow.Outcomes[old.Hash].AdviceCount=2;
                var files=new DirectSwitchFiles(Path.GetFullPath("journal"));
                var qb=new SwitchQb{Tasks=[zero]};
                using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
                var client=new Downloader(http,()=>true,()=>throw new Exception(),()=>throw new Exception(),_=>Task.CompletedTask);
                List<string> warnings=[];
                bool allowed=true;
                void Save(){
                    var record=state.DirectSwitches[old.Key];
                    if(scenario=="save"&&record.Phase==DirectSwitchPhase.Prepared||
                        scenario=="commit"&&record.Phase==DirectSwitchPhase.Switched)throw new IOException();
                    state.Save();
                }
                long tick=0;
                DirectSwitchEngine Engine()=>new(state,shadow,files,client,Save,warnings.Add,()=>tick);
                var engine=Engine();
                DirectRelease? Pick(Transfer t,params DirectRelease[] rows)=>DirectSwitchPolicy.Choose(old,t,index,rows,
                    _=>0,h=>engine.Used(qb.Tasks,h));
                if(scenario=="success"){
                    Check(Pick(zero,candidate)==candidate,"B0 NYAA candidate meets minimum gain");
                    var traditional=candidate with{Title=candidate.Title.Replace("简","繁"),Score=100,Seeders=100};
                    DirectRelease? Faster(double? speed)=>DirectSwitchPolicy.Choose(old,zero,index,[traditional],
                        _=>0,_=>false,r=>DirectSpeeds.Beats(0,speed,r.Score/100,3));
                    Check(Faster(null)==null&&Faster(.99)==null&&Faster(1)==traditional,"zero-byte fallback still needs evidence for a different language");
                    foreach(var r in new[]{candidate with{Source="AnimeGarden"},candidate with{Seeders=4},candidate with{Episode=4},
                        candidate with{Hash=old.Hash.ToUpperInvariant()},candidate with{Title=candidate.Title.Replace("S02","S03")},
                        candidate with{Title=candidate.Title.Replace("简","繁"),Score=100,Seeders=100}})
                        Check(Pick(zero,r)==null,"B0 rejects source, seeds, episode, hash, season or language");
                    Check(Pick(zero with{num_seeds=4},candidate)==null&&
                        Pick(zero,candidate,candidate with{Hash=old.Hash,Seeders=7})==null,"B0 requires utility margin against both sources");
                    var meta=zero with{state="metaDL"};
                    var bilingual=candidate with{Title=candidate.Title.Replace("简","简日双语"),Score=200,Seeders=100};
                    Check(DirectSwitchPolicy.ActiveZero(meta)&&Pick(meta,bilingual)==bilingual&&Pick(meta,traditional)==null&&
                        Pick(zero,bilingual)==null&&!DirectSwitchPolicy.ActiveZero(meta with{downloaded=1}),
                        "metadata timeout accepts seeded simplified bilingual only before data arrives");
                    foreach(string mode in new[]{"pausedDL","stoppedDL","queuedDL","checkingDL","error","missingFiles","forcedMetaDL"})
                        Check(!DirectSwitchPolicy.ActiveZero(zero with{state=mode}),"B0 excludes "+mode);
                    Check(!DirectSwitchPolicy.ActiveZero(zero with{dl_limit=50})&&!DirectSwitchPolicy.ActiveZero(zero with{progress=double.NaN})&&
                        !DirectSwitchPolicy.ActiveZero(zero with{completed=1})&&!DirectSwitchPolicy.ActiveZero(zero with{downloaded_session=1}),
                        "B0 rejects per-task cap, invalid and nonzero counters");
                }
                if(scenario=="manual")Check(!engine.Owned(old),"manual magnet excluded");
                if(scenario=="blocked")state.Blocked.Add("8001");
                if(scenario=="override")state.AutomaticOrder.Add(old.Hash);
                if(scenario=="limit")qb.Limit=2048;
                if(scenario=="weak")shadow.Outcomes[old.Hash].ZeroSeconds=119;
                if(scenario=="progress")qb.Tasks[0]=zero with{progress=0.001};
                if(scenario=="bytes")qb.Tasks[0]=zero with{downloaded=1};
                if(scenario=="duplicate")state.Jobs["8001-4"]=old with{Hash=hash.ToUpperInvariant(),Key="8001-4"};
                if(scenario=="existing")qb.Tasks.Add(zero with{hash=hash.ToUpperInvariant()});
                if(scenario=="folder")Directory.CreateDirectory(DirectSwitchFiles.Folder(library,old,hash));
                if(scenario=="quit")allowed=false;
                bool durable=false;
                qb.OnRequest=path=>{
                    if(path=="/transfer/info"&&scenario=="pause")state.DownloadsPaused=true;
                    if(path=="/torrents/info"&&scenario=="unsubscribe")allowed=false;
                    if(path=="/torrents/stop"&&scenario=="stop")throw new HttpRequestException();
                    if(path!="/torrents/add")return;
                    var saved=State.Read().DirectSwitches[old.Key];
                    var next=saved.NewJob;
                    durable=saved.OldJob==old&&saved.Phase==DirectSwitchPhase.Prepared&&files.Matches(saved)&&
                        Directory.Exists(next.Folder)&&next.Folder!=folder&&next.Folder.Contains(hash)&&next.Folder.Contains(old.Key);
                    if(scenario=="failure")throw new HttpRequestException();
                    if(scenario=="timeout")throw new TaskCanceledException();
                    if(scenario=="interrupted")allowed=false;
                    qb.Tasks.Add(zero with{hash=next.Hash,save_path=next.Folder,content_path=Path.Combine(next.Folder,"a.mkv"),
                        downloaded=20,progress=.2,state="downloading"});
                    if(scenario is "lostReceipt" or "badReceipt")throw new TaskCanceledException();
                };
                if(scenario=="chain"){
                    qb.Tasks[0]=zero with{progress=.015,downloaded=6*Mi,completed=6*Mi,amount_left=394*Mi,dlspeed=8192};
                    for(int n=1;n<=3;n++){
                        var payload=info.Replace("a.mkv",n+".mkv");
                        var trialHash=Convert.ToHexStringLower(SHA1.HashData(Encoding.ASCII.GetBytes(payload)));
                        var row=candidate with{Hash=trialHash};
                        await engine.Submit(library,old,row,Encoding.ASCII.GetBytes("d4:info"+payload+"e"),()=>true,t=>true,8192);
                        var entry=state.DirectSwitches[old.Key];
                        Check(entry.Attempt==n&&entry.Phase==DirectSwitchPhase.Submitted&&qb.Adds==n,"chain submits distinct attempt "+n);
                        if(n<3){
                            state.DirectSwitches[old.Key]=entry=entry with{AttemptUtc=DateTime.UtcNow.AddMinutes(-4)};
                            qb.Tasks[n]=qb.Tasks[n] with{state="stalledDL",downloaded=0,progress=0};
                            await engine.Reconcile(library,entry,await client.List(),()=>true);
                            Check(qb.StopBody=="hashes="+trialHash&&state.Jobs[old.Key]==old&&engine.NextAttempt(old,DateTime.UtcNow)==0,"chain rejects dead trial with cooldown "+n);
                            qb.Tasks[n]=qb.Tasks[n] with{state="stoppedDL"};
                            state.DirectSwitches[old.Key]=state.DirectSwitches[old.Key] with{AttemptUtc=DateTime.UtcNow.AddMinutes(-6)};
                            state.Save();state=State.Read();engine=Engine();
                            Check(engine.Used([],trialHash)&&engine.NextAttempt(old,DateTime.UtcNow)==n+1,"chain persists and excludes failed hash "+n);
                        }else{
                            for(int i=0;i<=10;i++){
                                tick+=3000;
                                qb.Tasks[n]=qb.Tasks[n] with{downloaded=1+3*Mi*i,amount_left=400*Mi-3*Mi*i,dlspeed=Mi};
                                await engine.Reconcile(library,entry,await client.List(),()=>true);
                            }
                            var final=State.Read();
                            Check(final.Jobs[old.Key].Hash==trialHash&&final.PastTrials.Count==2&&qb.StopBody=="hashes="+old.Hash&&qb.Stops==3&&
                                qb.Unexpected==0&&File.ReadAllText(sentinel)=="keep","chain third trial cuts over without losing old bytes");
                        }
                    }
                    continue;
                }
                bool partial=scenario is "partial" or "almostDone" or "manualQueue";
                if(scenario is "partial" or "manualQueue")state.AutomaticOrder.Add(old.Hash);
                if(partial)qb.Tasks[0]=zero with{progress=scenario=="almostDone"?.99:.4,downloaded=4000000,completed=4000000,
                    amount_left=scenario=="almostDone"?1000:300000000,dlspeed=100000};
                Task Submit()=>engine.Submit(library,old,candidate,seed,()=>allowed,t=>Pick(t,candidate)!=null,partial?100000:null);
                await Submit();
                Check(qb.Unexpected==0&&qb.Stops==0&&state.Jobs[old.Key]==old,"B0 retains old until verified "+scenario);
                if(scenario is "pause" or "quit" or "unsubscribe" or "manual" or "blocked" or "override" or "limit" or
                    "progress" or "bytes" or "duplicate" or "existing" or "weak"){
                    Check(qb.Adds==0&&!files.Attempted(old),"B0 no submission "+scenario);
                    if(scenario is "progress" or "bytes"){
                        qb.Tasks[0]=zero;
                        Check(!Engine().Zero(old,zero),"B0 permanent progress veto after reset "+scenario);
                    }
                    continue;
                }
                if(scenario is "save" or "folder"){
                    Check(qb.Adds==0&&files.Attempted(old)&&warnings.Count>0,"B0 fail closed "+scenario);continue;
                }
                Check(durable&&qb.Adds==1,"B0 snapshot and exclusive path before POST "+scenario);
                if(scenario is "timeout" or "failure"){
                    await Submit();
                    Check(qb.Adds==1&&warnings.Count==1&&State.Read().DirectSwitches[old.Key].Phase==DirectSwitchPhase.Uncertain,
                        "B0 uncertain never retries "+scenario);
                    var listing=qb.Tasks.ToDictionary(t=>t.hash);
                    for(tick=0;tick<=120000;tick+=3000)engine.ObserveReceipts(library,listing,true);
                    engine.ObserveReceipts(library,listing,false);
                    for(;tick<=300000;tick+=3000)engine.ObserveReceipts(library,listing,true);
                    Check(state.DirectSwitches[old.Key].AwaitingReceipt,"offline gap resets missing receipt clock");
                    if(scenario=="failure")File.WriteAllText(Path.Combine(state.DirectSwitches[old.Key].NewJob.Folder,"partial"),"keep");
                    engine.ObserveReceipts(library,listing,true);
                    Check(engine.NextAttempt(old,DateTime.UtcNow.AddMinutes(7))==(scenario=="failure"?0:2)&&qb.Adds==1&&qb.Stops==0,
                        "only empty isolated missing trial permits a distinct next source "+scenario);continue;
                }
                var change=State.Read().DirectSwitches[old.Key];
                if(scenario is "lostReceipt" or "badReceipt" or "restartPaused" or "restartStall" or "manualQueue"){
                    if(scenario=="manualQueue"){
                        state.Save();state=State.Read();engine=Engine();
                        qb.Tasks[0]=qb.Tasks[0] with{priority=3};qb.Tasks[1]=qb.Tasks[1] with{priority=11,state="queuedDL"};
                        await engine.Reconcile(library,change,await client.List(),()=>true);
                        Check(qb.Steps==6&&qb.Stops==0,"manual trial bounds priority requests per poll");
                        qb.Tasks[1]=qb.Tasks[1] with{priority=5};
                        await engine.Reconcile(library,change,await client.List(),()=>true);
                        Check(qb.Steps==8&&qb.Unexpected==0&&state.AutomaticOrder.SequenceEqual([old.Hash]),"trial never jumps above original position");
                        qb.Tasks[1]=qb.Tasks[1] with{priority=3,state="downloading"};
                        qb.Tasks[0]=qb.Tasks[0] with{priority=4,state="queuedDL"};
                    }else{
                        state=State.Read();engine=Engine();
                        if(scenario is "lostReceipt" or "badReceipt"){
                            await engine.Reconcile(library,change,[qb.Tasks[0]],()=>true);
                            Check(change.AwaitingReceipt&&!change.Pending()&&qb.Stops==0&&engine.NextAttempt(old,DateTime.UtcNow.AddHours(1))==0,"lost reply never replays or blocks other episodes");
                            if(scenario=="badReceipt")qb.Tasks[1]=qb.Tasks[1] with{save_path=folder};
                        }
                        if(scenario=="restartPaused")state.DownloadsPaused=true;
                        if(scenario=="restartStall"){
                            qb.Tasks[1]=qb.Tasks[1] with{state="stalledDL"};
                            state.DirectSwitches[old.Key]=change=change with{AttemptUtc=DateTime.UtcNow.AddMinutes(-4)};
                        }
                        await engine.Reconcile(library,change,await client.List(),()=>!state.DownloadsPaused);
                        var closed=State.Read().DirectSwitches[old.Key];
                        Check(qb.Adds==1&&qb.Unexpected==0&&state.Jobs[old.Key]==old&&!closed.AwaitingReceipt&&File.ReadAllText(sentinel)=="keep","late receipt preserves original "+scenario);
                        Check(scenario=="badReceipt"?qb.Stops==0&&closed.Phase==DirectSwitchPhase.Uncertain:
                            qb.Stops==1&&qb.StopBody=="hashes="+hash&&closed.Phase==DirectSwitchPhase.KeptOriginal&&engine.NextAttempt(old,DateTime.UtcNow.AddMinutes(6))==2,
                            "retire only verified trial after restart "+scenario);
                        continue;
                    }
                }
                Check(change.Phase==DirectSwitchPhase.Submitted,"B0 submitted "+scenario);
                bool restart=Enum.TryParse<DirectSwitchPhase>(scenario,out var phase);
                if(restart){
                    state.DirectSwitches[old.Key]=change with{Phase=phase};state.Save();
                    state=State.Read();engine=Engine();
                }
                if(scenario=="late")qb.Tasks[0]=zero with{downloaded=1,dlspeed=4000000};
                if(scenario=="oldPaused")qb.Tasks[0]=zero with{state="stoppedDL"};
                if(scenario=="wrong")qb.Tasks[1]=qb.Tasks[1] with{save_path=folder};
                if(scenario=="content")qb.Tasks[1]=qb.Tasks[1] with{content_path=sentinel};
                if(scenario=="pausedNew")qb.Tasks[1]=qb.Tasks[1] with{state="stoppedDL"};
                if(scenario=="limitedNew")qb.Tasks[1]=qb.Tasks[1] with{dl_limit=500};
                if(scenario=="shared")qb.Tasks.Add(qb.Tasks[1] with{hash=new string('d',40)});
                if(scenario=="changed")allowed=false;
                if(scenario=="missing")qb.Tasks.RemoveAt(1);
                if(scenario=="noBytes")qb.Tasks[1]=qb.Tasks[1] with{downloaded=0};
                async Task Verify()=>await engine.Reconcile(library,state.DirectSwitches[old.Key],await client.List(),()=>allowed);
                await Verify();
                if(scenario=="almostDone")state.DirectSwitches[old.Key]=change with{AttemptUtc=DateTime.UtcNow.AddMinutes(-4)};
                for(int i=1;i<=10;i++){
                    tick+=3000;
                    if(qb.Tasks.Count>1&&scenario!="noBytes")
                        qb.Tasks[1]=qb.Tasks[1] with{downloaded=20+3000000L*i,amount_left=100000000,dlspeed=1000000};
                    await Verify();
                    if(i<10&&scenario is "episode" or "partial" or "plan" or "backfill")
                        Check(state.Jobs[old.Key]==old&&qb.Stops==0,"sample before cutover "+scenario);
                }
                var result=State.Read();var record=result.DirectSwitches[old.Key];
                Check(File.ReadAllText(sentinel)=="keep"&&qb.Adds==1&&qb.Unexpected==0&&record.OldJob==old,
                    "B0 old archive and file intact, no Start/delete/replay "+scenario);
                if(scenario=="missing"){
                    Check(record.AwaitingReceipt&&!record.Pending()&&qb.Stops==0,"missing reply releases trial slot without replay");
                    qb.Tasks.Add(zero with{hash=hash,save_path=record.NewJob.Folder,content_path=Path.Combine(record.NewJob.Folder,"a.mkv")});
                    await Verify();
                    Check(qb.Stops==1&&qb.StopBody=="hashes="+hash&&qb.Adds==1&&State.Read().DirectSwitches[old.Key].Phase==DirectSwitchPhase.KeptOriginal,
                        "late qB list confirms candidate after acknowledged add");continue;
                }
                if(scenario=="noBytes"){
                    Check(qb.Stops==0&&record.Phase==DirectSwitchPhase.Submitted,"B0 progress alone insufficient");continue;
                }
                if(scenario is "changed" or "interrupted" or "late" or "oldPaused" or "almostDone" or "pausedNew"){
                    Check(record.Phase==DirectSwitchPhase.KeptOriginal&&result.Jobs[old.Key]==old&&
                        (scenario=="pausedNew"?qb.Stops==0:qb.Stops==1&&qb.StopBody=="hashes="+hash),
                        "retain old and stop only our trial "+scenario);
                    continue;
                }
                if(restart||scenario is "manualQueue" or "success" or "stop" or "episode" or "plan" or "backfill" or "partial"){
                    Check(result.Jobs[old.Key]==record.NewJob&&record.Phase==DirectSwitchPhase.Switched&&qb.Stops==(restart?0:1)&&
                        (restart||qb.StopBody=="hashes="+old.Hash)&&
                        (record.LastError.Length>0)==(restart||scenario=="stop"),"B0 atomic cutover and Stop policy "+scenario);
                    if(scenario is "partial" or "manualQueue")Check(result.AutomaticOrder.SequenceEqual([hash]),"measured trial preserves manual queue identity");
                    if(scenario=="success"){
                        var now=DateTime.UtcNow;
                        var next=record.NewJob;
                        Check(engine.NextAttempt(next,now)==0&&engine.NextAttempt(next,now.AddMinutes(6))==2&&
                            engine.NextAttempt(old,now.AddMinutes(6))==0,"cooldown, then recheck only current mapping");
                        foreach(var uncertain in new[]{DirectSwitchPhase.Uncertain,DirectSwitchPhase.Submitted,DirectSwitchPhase.Prepared}){
                            state.DirectSwitches[old.Key]=record with{Phase=uncertain};
                            Check(engine.NextAttempt(next,now.AddHours(1))==0,"do not retry "+uncertain);
                        }
                        state.DirectSwitches[old.Key]=record;
                        var second=new DirectSwitch(next,next with{Hash=new string('c',40)},DirectSwitchPhase.KeptOriginal,now){Attempt=2};
                        files.Reserve(second);
                        Check(engine.NextAttempt(next,now.AddHours(1))==0,"incomplete second reservation blocks rollback");
                        state.PastTrials.Add(record);state.DirectSwitches[old.Key]=second;state.Save();
                        Check(State.Read().PastTrials.Count==1&&engine.NextAttempt(next,now.AddHours(1))==3&&
                            engine.Used([],old.Hash)&&engine.Used([],second.NewJob.Hash),"rejected trial does not block a distinct third source");
                        var third=second with{Attempt=3,NewJob=next with{Hash=new string('d',40)}};
                        files.Reserve(third);state.DirectSwitches[old.Key]=third;
                        Check(engine.NextAttempt(next,now.AddHours(3))==0,"trial cap survives cooldown");
                    }
                    var restored=new DirectShadow();
                    Check(restored.Outcomes[old.Hash].Result=="superseded"&&
                        restored.Outcomes[hash] is {Result:"active",Samples:0,Bytes:0,ActiveSeconds:0,AdviceCount:0,FirstByteMs:-1},
                        "B0 shadow starts clean "+scenario);
                    state=new State();state.Jobs[old.Key]=old;engine=Engine();qb.Tasks=[zero];
                    await Submit();
                    Check(qb.Adds==1&&files.Attempted(old)&&engine.Used([],hash),"B0 backup rollback cannot replay or reuse hash");
                    bool duplicate=false;
                    try{files.Reserve(record);}catch(IOException){duplicate=true;}
                    Check(duplicate&&files.Matches(record),"B0 CreateNew never overwrites the episode token");
                }else Check(result.Jobs[old.Key]==old&&record.Phase==DirectSwitchPhase.Uncertain&&qb.Stops==0&&warnings.Count>0,
                    "B0 manual reconciliation "+scenario);
            }
        }finally{Directory.SetCurrentDirectory(cwd);}
    });
}

partial class Desk {
    internal void ExerciseSwitchGates(){
        void Gate(bool expected,string label)=>DesktopTests.Check(SwitchAllowed()==expected,"B0 desktop gate "+label);
        applied=config.Get(true);checkAgain=DateTime.UtcNow.AddSeconds(30);
        prefs.AutoSwitchWeakSource=false;Gate(false,"off");
        prefs.AutoSwitchWeakSource=true;Gate(true,"full speed idle");
        working=true;Gate(false,"working");working=false;
        busy=true;Gate(false,"sync");busy=false;
        DirectPlanStore.Data.Active=true;Gate(false,"active plan");DirectPlanStore.Data.Active=false;
        directPlanning=true;Gate(false,"plan polling");directPlanning=false;
        directWorking=true;Gate(false,"direct submission");directWorking=false;
        applied=config.Get(false);Gate(false,"limited");applied=config.Get(true);
        state.DownloadsPaused=true;Gate(false,"paused");state.DownloadsPaused=false;
        quit=true;Gate(false,"quit");quit=false;
        var sub=DirectStore.All["8000"];
        var job=state.Jobs["8000-1"] with{Name=sub.Title,Origin=JobOrigin.AutoFollow};
        DesktopTests.Check(Subscribed(job,sub)&&!Subscribed(job,new(){Id=sub.Id,Title=sub.Title}),"B0 requires original subscription instance");
        state.Jobs[job.Key]=job;
        var task=new Transfer(job.Hash,"old","queuedDL",.1,0,"",job.Folder,1);
        RememberDirectData([task]);
        DesktopTests.Check(!SwitchEngine.Zero(job,task with{progress=0,state="downloading"}),"B0 queued progress blocks later reset");
        prefs.AutoSwitchWeakSource=false;
    }
}
