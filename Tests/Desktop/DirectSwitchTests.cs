using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;

static partial class DesktopTests {
    sealed class SwitchQb:HttpMessageHandler {
        internal List<Transfer> Tasks=[];
        internal int Adds,Stops,Unexpected;
        internal string StopBody="";
        internal long Limit;
        internal Action<string>? OnRequest;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
            string path=request.RequestUri!.AbsolutePath;
            var response=new HttpResponseMessage();
            switch(path){
                case "/transfer/info":response.Content=JsonContent.Create(new{dl_rate_limit=Limit});break;
                case "/torrents/info":response.Content=JsonContent.Create(Tasks.ToArray());break;
                case "/torrents/add":Adds++;response.Content=new StringContent("Ok.");break;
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
            foreach(string scenario in new[]{"success","save","commit","stop","timeout","failure","pause","quit","unsubscribe",
                "manual","blocked","override","limit","progress","bytes","duplicate","existing","folder","late","wrong","content",
                "pausedNew","noBytes","Prepared","Submitted","Verified","missing","changed","interrupted","shared","weak","limitedNew"}){
                Directory.SetCurrentDirectory(Directory.CreateDirectory(Path.Combine(root,scenario)).FullName);
                string library=Directory.CreateDirectory("Anime").FullName;
                string folder=Directory.CreateDirectory(Path.Combine(library,title)).FullName;
                string sentinel=Path.Combine(folder,"keep.mkv");
                File.WriteAllText(sentinel,"keep");
                var old=new Job("8001-3",title,3,"[Old] 月光旅人 S02E03 [简][1080p]",new('a',40),folder,
                    Size:400L<<20,Origin:scenario=="manual"?JobOrigin.ManualPlan:JobOrigin.AutoFollow);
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
                DirectSwitchEngine Engine()=>new(state,shadow,files,client,Save,warnings.Add);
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
                if(scenario=="manual")Check(!engine.Owned(old),"manual plan excluded");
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
                    qb.Tasks.Add(zero with{hash=hash,save_path=next.Folder,content_path=Path.Combine(next.Folder,"a.mkv"),
                        downloaded=20,progress=.2,state="downloading"});
                };
                Task Submit()=>engine.Submit(library,old,candidate,seed,()=>allowed,t=>Pick(t,candidate)!=null);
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
                if(scenario is "timeout" or "failure" or "interrupted"){
                    await Submit();
                    Check(qb.Adds==1&&warnings.Count==1&&State.Read().DirectSwitches[old.Key].Phase==DirectSwitchPhase.Uncertain,
                        "B0 uncertain never retries "+scenario);continue;
                }
                var change=State.Read().DirectSwitches[old.Key];
                Check(change.Phase==DirectSwitchPhase.Submitted,"B0 submitted "+scenario);
                bool restart=Enum.TryParse<DirectSwitchPhase>(scenario,out var phase);
                if(restart){
                    state.DirectSwitches[old.Key]=change with{Phase=phase};state.Save();
                    state=State.Read();engine=Engine();
                }
                if(scenario=="late")qb.Tasks[0]=zero with{downloaded=1};
                if(scenario=="wrong")qb.Tasks[1]=qb.Tasks[1] with{save_path=folder};
                if(scenario=="content")qb.Tasks[1]=qb.Tasks[1] with{content_path=sentinel};
                if(scenario=="pausedNew")qb.Tasks[1]=qb.Tasks[1] with{state="stoppedDL"};
                if(scenario=="limitedNew")qb.Tasks[1]=qb.Tasks[1] with{dl_limit=500};
                if(scenario=="shared")qb.Tasks.Add(qb.Tasks[1] with{hash=new string('d',40)});
                if(scenario=="changed")allowed=false;
                if(scenario=="missing")qb.Tasks.RemoveAt(1);
                if(scenario=="noBytes")qb.Tasks[1]=qb.Tasks[1] with{downloaded=0};
                async Task Verify()=>await engine.Reconcile(library,state.DirectSwitches[old.Key],await client.List(),()=>allowed);
                await Verify();await Verify();
                var result=State.Read();var record=result.DirectSwitches[old.Key];
                Check(File.ReadAllText(sentinel)=="keep"&&qb.Adds==1&&qb.Unexpected==0&&record.OldJob==old,
                    "B0 old archive and file intact, no Start/delete/replay "+scenario);
                if(scenario=="noBytes"){
                    Check(qb.Stops==0&&record.Phase==DirectSwitchPhase.Submitted,"B0 progress alone insufficient");continue;
                }
                if(restart||scenario is "success" or "stop"){
                    Check(result.Jobs[old.Key]==record.NewJob&&record.Phase==DirectSwitchPhase.Switched&&qb.Stops==(restart?0:1)&&
                        (restart||qb.StopBody=="hashes="+old.Hash)&&
                        (record.LastError.Length>0)==(restart||scenario=="stop"),"B0 atomic cutover and Stop policy "+scenario);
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
