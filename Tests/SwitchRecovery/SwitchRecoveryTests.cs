using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;

// Synthetic listings only. No installed profile, qB process or remote feeds.
static class SwitchRecoveryTests {
    const int Mi=1048576;
    // Even after 184 seconds the completed trial must clear the 64 KiB/s gate.
    const int VideoSize=16*Mi;
    static int passed;
    static void Check(bool value,string label){
        if(!value)throw new InvalidDataException(label);
        Console.WriteLine("ok "+label);
        passed++;
    }
    static async Task Main(){
        var root=Directory.CreateTempSubdirectory("Miku-Switch-");
        Directory.SetCurrentDirectory(root.FullName);
        await Discovery();
        foreach(string scenario in new[]{"success","zeroSeeds","weak","short","empty","unselected","multiple","incomplete","escape",
            "conflict","oldFinished","offline","restart","interrupted","queued","readLimit","reconnect","flapping","inconsistent"})
            await Trial(scenario);
        foreach(string read in new[]{"files","info"})
            foreach(string outcome in new[]{"recover","expire","noGrant"})
                await Trial(outcome+"-"+read,read,outcome);
        Console.WriteLine($"Switch recovery tests passed {passed}");
    }

    static async Task Discovery(){
        long now=0;
        var checks=new SwitchSeedChecks(()=>now);
        const string title="脑洞学生会";
        var job=new Job("101-11",title,11,"[Old] 脑洞学生会 [11][简][1080p]",new('a',40),"");
        var task=new Transfer(job.Hash,"","metaDL",0,0,"","",0);
        var aliases=new AliasIndex("101",title);
        DirectRelease Row(char hash,int seeds)=>new("NYAA","[New] 脑洞学生会 [11][简][1080p]",new(hash,40),"","",11,300,Mi,seeds);
        var good=Row('b',2);
        var reserved=Row('c',99);
        var state=new State();
        state.DirectAddIntents["202-11"]=new("202-11","202",title,reserved with{Hash=reserved.Hash.ToUpperInvariant()},
            "",JobOrigin.AutoFollow,false,false,false,true,false);
        Check(DirectSwitchPolicy.Used(state,[],reserved.Hash),"pending add reserves hash case-insensitively");
        var bad=new[]{Row('d',80),Row('e',70),Row('f',60)};
        foreach(var row in bad){
            try{checks.Validate(row,[1,2,3]);throw new Exception("accepted corrupt metadata");}
            catch(InvalidDataException){}
        }
        now=300000;
        DirectRelease? Pick(IReadOnlyList<DirectRelease> rows)=>DirectSwitchPolicy.Choose(job,task,aliases,rows,_=>0,
            h=>checks.Deferred(h)||DirectSwitchPolicy.Used(state,[],h),measuredTrial:true);
        int searches=0;
        Task<SearchResult> Feed(string error,params DirectRelease[] rows){
            searches++;
            return Task.FromResult(new SearchResult(rows.ToList(),error));
        }
        var result=await Desk.SearchUntilCandidate(rows=>Pick(rows)!=null,CancellationToken.None,
            ()=>Feed("超时",[reserved,..bad]),()=>Feed("连接失败",good with{Title="[Wrong] 脑洞学生会 第二季 [11][简][1080p]",Hash=new('1',40)}),
            ()=>Feed("",good),()=>throw new Exception("redundant query"));
        Check(searches==3&&Pick(result.Rows)==good&&result.Error=="超时，连接失败",
            "episode 11 skips three invalid hashes, pending add and wrong season, preserves partial errors");
        now=899999;
        Check(checks.Deferred(bad[0].Hash.ToUpperInvariant()),"invalid metadata cooldown spans later checks");
        now++;
        Check(!checks.Deferred(bad[0].Hash),"metadata cooldown expires");
        using var cancelled=new CancellationTokenSource();
        cancelled.Cancel();
        try{await Desk.SearchUntilCandidate(_=>false,cancelled.Token,()=>Feed(""));throw new Exception("ignored cancellation");}
        catch(OperationCanceledException){Check(searches==3,"cancelled before fallback");}
        using var timeout=new CancellationTokenSource();
        async Task<SearchResult> SlowSite(){
            timeout.Cancel();
            await Task.Delay(Timeout.Infinite,timeout.Token);
            throw new Exception("unexpected response");
        }
        try{await Desk.SearchUntilCandidate(_=>false,timeout.Token,SlowSite,()=>Feed(""));throw new Exception("ignored timeout");}
        catch(OperationCanceledException){
            var retry=await Desk.SearchUntilCandidate(rows=>Pick(rows)!=null,CancellationToken.None,()=>Feed("",good));
            Check(searches==4&&Pick(retry.Rows)==good&&!checks.Deferred(good.Hash),"site timeout permits next check");
        }

        const string season="名侦探 光之美少女";
        var index=new AliasIndex("202",season);
        var releases=Enumerable.Range(1,12).Select(ep=>good with{Episode=ep,Title=$"[New] {season} [{ep:00}][简][1080p]",
            Hash=ep.ToString("x40")}).ToList();
        foreach(var row in releases){
            var episode=job with{Key="202-"+row.Episode,Episode=row.Episode,Title=row.Title,Name=season};
            var chosen=DirectSwitchPolicy.Choose(episode,task,index,releases,_=>0,_=>false,measuredTrial:true);
            Check(chosen==row,$"synthetic season keeps episode {row.Episode} isolated");
        }
    }

    sealed class Qb(string scenario):HttpMessageHandler {
        internal List<Transfer> Rows=[];
        internal int Adds,Reads;
        internal string? TimeoutPath;
        internal int Timeouts;
        internal List<string> Stops=[];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
            if(request.RequestUri!.AbsolutePath==TimeoutPath){
                Timeouts++;
                throw new TaskCanceledException("completion read timed out");
            }
            switch(request.RequestUri!.AbsolutePath){
                case "/transfer/info":
                    if(scenario=="readLimit"&&Reads++==0)return new(){Content=JsonContent.Create(new{})};
                    return new(){Content=JsonContent.Create(new{dl_rate_limit=0,connection_status="connected"})};
                case "/torrents/info":return new(){Content=JsonContent.Create(Rows)};
                case "/torrents/add":
                    Adds++;
                    var next=State.Read().DirectSwitches["303-3"].NewJob;
                    Rows.Add(new(next.Hash,"new","downloading",0,0,Path.Combine(next.Folder,"a.mkv"),next.Folder,next.Size));
                    return new(){Content=new StringContent("Ok.")};
                case "/torrents/stop":Stops.Add(await request.Content!.ReadAsStringAsync(token));return new();
                case "/torrents/files":
                    if(scenario=="offline"&&Reads++==0)throw new HttpRequestException();
                    if(scenario=="oldFinished")Rows[0]=Rows[0] with{progress=1,amount_left=0,state="stoppedUP"};
                    var name=scenario=="escape"?"../old/keep.mkv":"a.mkv";
                    return new(){Content=JsonContent.Create(new[]{
                        new{name,size=VideoSize,priority=scenario=="unselected"?0:1,progress=1d},
                        new{name="b.mkv",size=Mi,priority=scenario=="multiple"?1:0,progress=1d},
                        new{name="s.ass",size=42,priority=scenario=="incomplete"?1:0,progress=0d}
                    })};
                default:throw new Exception("unexpected mutation or read");
            }
        }
    }
    static async Task Trial(string scenario,string? timeoutRead=null,string? outcome=null){
        string root=Directory.CreateDirectory(scenario).FullName;
        string folder=Directory.CreateDirectory(Path.Combine(root,"old")).FullName;
        string original=Path.Combine(folder,"keep.mkv");
        File.WriteAllText(original,"keep");
        var old=new Job("303-3","月光旅人",3,"[Old] 月光旅人 [03][简][1080p]",new('a',40),folder,Size:Mi,Origin:JobOrigin.AutoFollow);
        string info=$"d6:lengthi{VideoSize}e4:name5:a.mkv12:piece lengthi{VideoSize}e6:pieces20:12345678901234567890e";
        byte[] seed=Encoding.ASCII.GetBytes("d4:info"+info+"e");
        string hash=Convert.ToHexStringLower(SHA1.HashData(Encoding.ASCII.GetBytes(info)));
        var row=new DirectRelease("NYAA","[New] 月光旅人 [03][简][1080p]",hash,"","",3,300,VideoSize,2);
        var qb=new Qb(scenario);
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        var client=new Downloader(http,()=>true,()=>throw new Exception(),()=>throw new Exception(),_=>Task.CompletedTask,1);
        if(scenario=="readLimit"){
            try{await client.UnrestrictedDownload();throw new Exception("unknown profile treated as known");}
            catch(InvalidDataException){Check(await client.UnrestrictedDownload(),"missing limit then recovered");}
            return;
        }
        var state=new State();
        state.Jobs[old.Key]=old;
        var source=new Transfer(old.Hash,"old","metaDL",0,0,original,folder,0);
        if(scenario=="zeroSeeds")source=source with{state="stalledDL",amount_left=Mi,num_seeds=0};
        if(scenario=="weak")source=source with{state="downloading",amount_left=Mi/2,downloaded=Mi/2,progress=.5,dlspeed=8192};
        qb.Rows.Add(source);
        var shadow=new DirectShadow(Path.Combine(root,"shadow.json"));
        shadow.Observe([old],new Dictionary<string,Transfer>{{old.Hash,source}});
        shadow.Outcomes[old.Hash].ZeroSeconds=130;
        var files=new DirectSwitchFiles(Path.Combine(root,"journal"));
        long tick=0;
        DirectSwitchEngine Engine()=>new(state,shadow,files,client,state.Save,_=>{},()=>tick);
        var engine=Engine();
        async Task Submit()=>await engine.Submit(root,old,row,seed,()=>true,_=>true,source.dlspeed);
        await Submit();
        var change=state.DirectSwitches[old.Key];
        string video=Path.Combine(change.NewJob.Folder,"a.mkv");
        using(var output=File.Create(video))output.SetLength(scenario switch{"short"=>VideoSize-1,"empty"=>0,_=>VideoSize});
        var done=new Transfer(hash,"new","stoppedUP",1,0,video,change.NewJob.Folder,0,downloaded:VideoSize);
        qb.Rows[1]=done;
        if(qb.Adds!=1||qb.Rows.Count!=2||qb.Stops.Count!=0||state.Jobs[old.Key]!=old||
            change.Phase!=DirectSwitchPhase.Submitted||change.Partial!=(scenario=="weak"))
            throw new Exception("invalid state before trial "+scenario);
        async Task Poll()=>await engine.Reconcile(root,change,await client.List(),()=>true);
        if(timeoutRead!=null){
            async Task At(int seconds,bool fail){
                tick=seconds*1000L;
                state.DirectSwitches[old.Key]=change=state.DirectSwitches[old.Key] with{AttemptUtc=DateTime.UtcNow.AddSeconds(-seconds)};
                // Inject the failure only after the outer poll has supplied both rows.
                qb.TimeoutPath=fail?"/torrents/"+timeoutRead:null;
                await engine.Reconcile(root,change,qb.Rows.ToArray(),()=>true);
            }
            bool Preserved()=>qb.Adds==1&&qb.Stops.Count==0&&state.Jobs[old.Key]==old&&File.ReadAllText(original)=="keep";
            qb.Rows[1]=done with{state="downloading",progress=.5,downloaded=VideoSize/2,amount_left=VideoSize/2};
            if(outcome!="noGrant")engine.InterruptSample(lostPoll:true);
            await At(175,false);
            qb.Rows[1]=done;
            await At(181,true);
            var expected=outcome=="noGrant"?DirectSwitchPhase.Uncertain:DirectSwitchPhase.Submitted;
            Check(qb.Timeouts==1&&Preserved()&&state.DirectSwitches[old.Key].Phase==expected,
                scenario+" 181s completion read respects existing deadline");
            if(outcome=="recover"){
                await At(184,false);
                Check(qb.Adds==1&&qb.Stops.SequenceEqual(["hashes="+old.Hash])&&state.Jobs[old.Key].Hash==hash&&
                    State.Read().DirectSwitches[old.Key].Phase==DirectSwitchPhase.Switched&&File.ReadAllText(original)=="keep",
                    scenario+" 184s verified once before old task stops");
            }else{
                if(outcome=="expire"){
                    engine.InterruptSample(lostPoll:true);
                    await At(214,true);
                    Check(qb.Timeouts==2&&Preserved()&&state.DirectSwitches[old.Key].Pending(),scenario+" 214s still pending");
                    await At(215,true);
                }
                await At(218,false);
                Check(qb.Timeouts==(outcome=="expire"?3:1)&&Preserved()&&
                    State.Read().DirectSwitches[old.Key].Phase==DirectSwitchPhase.Uncertain,
                    scenario+" bounded exit without mutation or replay");
            }
            return;
        }
        if(scenario is "reconnect" or "flapping" or "inconsistent"){
            bool resume=scenario=="reconnect";
            state.DirectSwitches[old.Key]=change=change with{AttemptUtc=DateTime.UtcNow.AddMinutes(-5)};
            for(int i=0;i<=14;i++){
                tick=i*3000;
                if(i==0||scenario=="flapping")engine.InterruptSample(lostPoll:true);
                qb.Rows[1]=done with{state="downloading",progress=scenario=="inconsistent"?1:.5,
                    downloaded=1+i*250000,amount_left=Mi/2};
                await Poll();
                if(i<10&&state.DirectSwitches[old.Key]!=change)throw new Exception("premature cutover or timeout");
            }
            Check(qb.Adds==1&&state.Jobs[old.Key].Hash==(resume?hash:old.Hash)&&
                (scenario=="inconsistent"?qb.Stops.Count==0:qb.Stops.SequenceEqual(["hashes="+(resume?old.Hash:hash)]))&&
                !state.DirectSwitches[old.Key].Pending()&&File.ReadAllText(original)=="keep",
                "bounded post-outage comparison "+scenario);
            return;
        }
        if(scenario=="restart"){
            state=State.Read();engine=Engine();
            await Submit();
        }
        if(scenario=="conflict")state.DirectAddIntents["404-3"]=new("404-3","404","other",row,"",
            JobOrigin.AutoFollow,false,false,false,true,false);
        if(scenario=="offline"){
            await Poll();
            Check(state.DirectSwitches[old.Key]==change&&qb.Stops.Count==0,"file-list outage leaves trial pending");
        }
        if(scenario is "interrupted" or "queued"){
            for(int i=0;i<=16;i++){
                tick=i*3000;
                if(i==7&&scenario=="interrupted")engine.InterruptSample();
                qb.Rows[1]=done with{state=i==7&&scenario=="queued"?"queuedDL":"downloading",progress=.5,
                    downloaded=1+i*250000,amount_left=Mi};
                await Poll();
            }
            Check(state.Jobs[old.Key]==old&&qb.Stops.Count==0,"new 30s window after "+scenario);
            qb.Rows[1]=done;
            engine.InterruptSample();
        }
        await Poll();
        bool success=scenario is "success" or "zeroSeeds" or "weak" or "restart" or "offline" or "interrupted" or "queued";
        Check(state.Jobs[old.Key].Hash==(success?hash:old.Hash)&&qb.Adds==1&&File.ReadAllText(original)=="keep"&&
            (success&&scenario!="restart"?qb.Stops.SequenceEqual(["hashes="+old.Hash]):qb.Stops.Count==0)&&
            (success?state.DirectSwitches[old.Key].Phase==DirectSwitchPhase.Switched:!state.DirectSwitches[old.Key].Pending()),
            $"trial {scenario}: {source.state} -> {state.DirectSwitches[old.Key].Phase}, adds={qb.Adds}, stops={qb.Stops.Count}");
    }
}
