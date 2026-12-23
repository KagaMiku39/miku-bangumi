using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

static partial class DesktopTests {
    static string P54SwitchHash(string key)=>
        Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes("phase54-switch:"+key)));
    static void P54SwitchRequire(bool ok,string message){
        if(!ok)throw new InvalidDataException("phase54 switch fuzz: "+message);
    }

    // T3a: randomized candidates around the automatic-switch gate. The oracle
    // restates the existing B0 gate independently; this is a gate-consistency
    // fuzz, not a new switching policy.
    static void ExercisePhase54ChooseFuzz(){
        const int seed=540301;
        var rng=new Random(seed);
        var index=new AliasIndex("854300201","多源换源测试");
        int selected=0,rejected=0,totalRows=0,measuredCases=0;
        for(int c=0;c<2000;c++){
            int ep=rng.Next(1,25);
            string oldHash=P54SwitchHash($"old:{c}:{ep}");
            string jobTitle=$"[Group] 多源换源测试 - {ep:00} [1080p][简中]";
            P54SwitchRequire(index.Analyze(jobTitle)==(ep,300),"generated job title parses as simplified episode");
            var job=new Job("854300201-"+ep,"多源换源测试",ep,jobTitle,oldHash,@"C:\phase54\folder",Size:360L<<20,Origin:JobOrigin.AutoFollow);
            var old=new Transfer(oldHash,"old","stalledDL",0,0,"",@"C:\phase54\folder",360L<<20,priority:0,num_seeds:rng.Next(-2,200));
            bool measured=rng.Next(2)==0;
            if(measured)measuredCases++;
            bool allowFaster=rng.Next(2)==0;
            var rows=new List<DirectRelease>();
            var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var faster=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string NextHash()=>P54SwitchHash($"row:{c}:{rows.Count}:{rng.Next()}");
            string GoodTitle()=>$"[Group] 多源换源测试 - {ep:00} [1080p][简中]";
            DirectRelease Row(string title,string hash,string source,int episode,int score,int seeders,long size)=>
                new(source,title,hash,source=="NYAA"?"https://nyaa.si/download/phase54.torrent":"",
                    "magnet:?xt=urn:btih:"+hash,episode,score,size,seeders);
            int count=rng.Next(0,41);
            for(int n=0;n<count;n++){
                int kind=rng.Next(100);
                string h=NextHash();
                if(kind<32){
                    rows.Add(Row(GoodTitle(),h,"NYAA",ep,300,rng.Next(0,150),rng.Next(280,650)<<20));
                }else if(kind<44){
                    rows.Add(Row(GoodTitle(),h,Desk.P54Sources[rng.Next(Desk.P54Sources.Length)],ep,300,rng.Next(50,500),rng.Next(280,500)<<20));
                }else if(kind<54){
                    int wrong=ep==1?2:ep-1;
                    rows.Add(Row($"[Group] 多源换源测试 - {wrong:00} [1080p][简中]",h,"NYAA",wrong,300,99,320L<<20));
                }else if(kind<64){
                    rows.Add(Row(GoodTitle(),h,"NYAA",ep,300,rng.Next(0,5),320L<<20));
                }else if(kind<72){
                    rows.Add(Row(GoodTitle(),oldHash.ToUpperInvariant(),"NYAA",ep,300,99,320L<<20));
                }else if(kind<80){
                    used.Add(h);
                    rows.Add(Row(GoodTitle(),h,"NYAA",ep,300,99,320L<<20));
                }else if(kind<90){
                    bool dual=rng.Next(2)==0;
                    string lang=dual?"简日":"繁體";
                    int score=dual?200:100;
                    if(allowFaster&&rng.Next(2)==0)faster.Add(h);
                    rows.Add(Row($"[Group] 多源换源测试 - {ep:00} [1080p][{lang}]",h,"NYAA",ep,score,rng.Next(1,150),rng.Next(300,450)<<20));
                }else if(kind<95){
                    rows.Add(Row($"[Group] 多源换源测试 - {ep:00} [1080p][繁體]",h,"NYAA",ep,300,99,320L<<20));
                }else{
                    h=n%2==0?new string('z',40):new string('a',39);
                    rows.Add(Row(GoodTitle(),h,"NYAA",ep,300,99,320L<<20));
                }
            }
            totalRows+=rows.Count;
            int prior=index.Analyze(Desk.EpisodeTitle(job.Title)).score;
            int swarm=rows.Where(r=>r.Hash.Equals(oldHash,StringComparison.OrdinalIgnoreCase)&&r.Source=="NYAA")
                .Select(r=>r.Seeders).DefaultIfEmpty().Max();
            swarm=Math.Max(swarm,(int)Math.Clamp(old.num_seeds,0,int.MaxValue-1));
            double Utility(DirectRelease r)=>Desk.DirectUtility(r);
            double baseline=Utility(new("NYAA",job.Title,oldHash,"","",ep,prior,job.Size,swarm));
            bool Eligible(DirectRelease r){
                if(r.Source!="NYAA"||r.Episode!=ep||r.Seeders<(measured?1:5))return false;
                if(!((measured&&r.Score>=100)||r.Score/100>=prior/100||prior>=300&&faster.Contains(r.Hash)))return false;
                if(r.Hash.Equals(oldHash,StringComparison.OrdinalIgnoreCase))return false;
                if(r.Hash.Length!=40||!r.Hash.All(char.IsAsciiHexDigit))return false;
                if(index.Analyze(Desk.EpisodeTitle(r.Title))!=(r.Episode,r.Score))return false;
                if(!measured&&Utility(r)<baseline+DirectSwitchPolicy.MinimumGain)return false;
                if(used.Contains(r.Hash))return false;
                return true;
            }
            var expected=rows.Where(Eligible).OrderByDescending(Utility).ThenByDescending(r=>r.Seeders).FirstOrDefault();
            var got=DirectSwitchPolicy.Choose(job,old,index,rows,_=>0,used.Contains,h=>faster.Contains(h.Hash),measured);
            if(got!=expected)
                throw new InvalidDataException(
                    $"phase54 switch choose fuzz seed={seed} case={c} measured={measured} candidates={rows.Count} "+
                    $"expected={(expected==null?"null":expected.Source+":"+expected.Hash)} got={(got==null?"null":got.Source+":"+got.Hash)}");
            if(got==null)rejected++;else selected++;
        }
        DesktopTests.Check(selected>0&&rejected>0,
            $"phase54 switch policy fuzz seed={seed} cases=2000 selected={selected} rejected={rejected} candidate_rows={totalRows} measured_cases={measuredCases}");
    }

    static void ExercisePhase54SwitchUsedMatrix(){
        const string low="a0123456789abcdef0123456789abcdef01234567";
        string upper=low.ToUpperInvariant(),other=new string('c',40);
        Job Make(string hash,string key="854300301-1")=>
            new(key,"多源换源测试",1,"[G] 多源换源测试 - 01 [1080p][简中]",hash,@"C:\phase54\folder",Origin:JobOrigin.AutoFollow);
        var job=Make(low);
        var task=new Transfer(low,"t","downloading",0,0,"",@"C:\phase54\folder",100);
        var state=new State();
        var noTasks=Array.Empty<Transfer>();
        P54SwitchRequire(!DirectSwitchPolicy.Used(state,noTasks,low),"empty state cannot use hash");
        P54SwitchRequire(DirectSwitchPolicy.Used(state,new[]{task},upper)&&!DirectSwitchPolicy.Used(state,new[]{task},other),"task hash case-insensitive");
        state.Jobs[job.Key]=job;
        P54SwitchRequire(DirectSwitchPolicy.Used(state,noTasks,upper),"job hash case-insensitive");
        state.Jobs.Clear();state.ExternalJobs[upper]="external";
        P54SwitchRequire(DirectSwitchPolicy.Used(state,noTasks,low),"external job hash case-insensitive");
        state.ExternalJobs.Clear();state.Replaced[job.Key]=job;
        P54SwitchRequire(DirectSwitchPolicy.Used(state,noTasks,upper),"replaced job hash case-insensitive");
        state.Replaced.Clear();
        var oldJob=Make(new string('b',40));var newJob=Make(low);
        var change=new DirectSwitch(oldJob,newJob,DirectSwitchPhase.Prepared,DateTime.UtcNow);
        state.DirectSwitches[oldJob.Key]=change;
        P54SwitchRequire(DirectSwitchPolicy.Used(state,noTasks,upper)&&DirectSwitchPolicy.Used(state,noTasks,new string('B',40)),
            "DirectSwitches both hashes case-insensitive");
        state.DirectSwitches.Clear();state.PastTrials.Add(change);
        P54SwitchRequire(DirectSwitchPolicy.Used(state,noTasks,upper)&&DirectSwitchPolicy.Used(state,noTasks,new string('B',40)),
            "PastTrials both hashes case-insensitive");
        DesktopTests.Check(true,"phase54 switch Used matrix: task/job/external/replaced/direct-switch/past-trial hashes all case-insensitive");
    }

    // T3b: clock/validity/byte-regression event streams for the two monotonic
    // readiness windows, checked against a simple independent model.
    static void ExercisePhase54WatchFuzz(){
        const int seedWatch=540302,seedWeak=540303;
        var rng=new Random(seedWatch);
        var watch=new DirectSwitchWatch();
        var samples=new Dictionary<string,(long Start,long Last)>();
        string[] keys={"a","b","c","d"};
        long now=1_000_000_000;
        int ready=0,notReady=0;
        for(int i=0;i<6000;i++){
            now+=rng.Next(0,9000);
            if(rng.Next(60)==0)now+=rng.Next(10000,30000);
            if(rng.Next(80)==0)now-=rng.Next(0,20000);
            foreach(string key in keys){
                bool valid=rng.Next(100)<90;
                watch.Observe(key,valid,now);
                if(!valid)samples.Remove(key);
                else if(samples.TryGetValue(key,out var prior)&&now-prior.Last is >=0 and <=10000)samples[key]=(prior.Start,now);
                else samples[key]=(now,now);
                bool expected=samples.TryGetValue(key,out var run)&&now-run.Last is >=0 and <=10000&&run.Last-run.Start>=120000;
                if(watch.Ready(key,now)!=expected)
                    throw new InvalidDataException($"phase54 switch watch fuzz seed={seedWatch} event={i} key={key} now={now} expected={expected}");
                if(expected)ready++;else notReady++;
            }
        }
        DesktopTests.Check(ready>0&&notReady>0,
            $"phase54 switch watch fuzz seed={seedWatch} ticks=6000 ready_observations={ready} not_ready={notReady}");

        var rng2=new Random(seedWeak);
        var weak=new WeakRun();
        var runs=new Dictionary<string,(long Start,long Last,long Bytes)>();
        var downloads=new Dictionary<string,long>();
        keys=["x","y","z"];
        now=1_000_000_000;
        ready=0;notReady=0;
        for(int i=0;i<6000;i++){
            now+=rng2.Next(0,9000);
            if(rng2.Next(100)==0)now+=rng2.Next(10000,30000);
            if(rng2.Next(150)==0)now-=rng2.Next(0,20000);
            foreach(string key in keys){
                bool valid=rng2.Next(100)<96;
                long bytes=downloads.GetValueOrDefault(key);
                if(rng2.Next(8)==0)bytes+=rng2.Next(0,8_000_000);
                if(rng2.Next(64)==0&&bytes>0)bytes=bytes/2;
                downloads[key]=bytes;
                var task=valid?new Transfer(key,"weak","downloading",.2,1024,"",@"C:\phase54\folder",100,downloaded:bytes):null;
                bool got=weak.Observe(key,task,valid,now);
                bool expected;
                if(!valid||task==null){
                    runs.Remove(key);expected=false;
                }else{
                    long start=runs.TryGetValue(key,out var prior)&&now-prior.Last is >=0 and <=10000&&task.downloaded>=prior.Bytes?prior.Start:now;
                    runs[key]=(start,now,task.downloaded);
                    expected=now-start>=180000;
                }
                if(got!=expected)
                    throw new InvalidDataException($"phase54 weak-run fuzz seed={seedWeak} event={i} key={key} now={now} expected={expected} actual={got}");
                bool readyNow=runs.TryGetValue(key,out var r)&&now-r.Last is >=0 and <=10000&&r.Last-r.Start>=180000;
                if(weak.Ready(key,now)!=readyNow)
                    throw new InvalidDataException($"phase54 weak-run ready fuzz seed={seedWeak} event={i} key={key} expected={readyNow}");
                if(got)ready++;else notReady++;
            }
        }
        DesktopTests.Check(ready>0&&notReady>0,
            $"phase54 weak-run fuzz seed={seedWeak} ticks=6000 ready_events={ready} resets_or_not_ready={notReady}");
    }

    static void ExercisePhase54SourceSwitchFuzz(){
        ExercisePhase54ChooseFuzz();
        ExercisePhase54SwitchUsedMatrix();
        ExercisePhase54WatchFuzz();
    }
}
