using System.Text.Json;

// Aggregate measurements. B0 maintains a separate uninterrupted sampling clock.
sealed class DirectShadow {
    internal sealed class Outcome {
        public string Hash {get;set;}="";
        public string Group {get;set;}="";
        public long Size {get;set;}
        public long Bytes {get;set;}
        public double ActiveSeconds {get;set;}
        public double ZeroSeconds {get;set;}
        public double FirstByteMs {get;set;}=-1;
        public int Samples {get;set;}
        public int MaxConcurrent {get;set;}
        public string Result {get;set;}="active";
        public string Hint {get;set;}="";
        public int AdviceCount {get;set;}
        public DateTime NextAdviceUtc {get;set;}
        public DateTime StartedUtc {get;set;}
        public DateTime FinishedUtc {get;set;}
    }
    sealed class Progress { public long Bytes; public DateTime AtUtc; }
    readonly string path;
    readonly Dictionary<string,Outcome> outcomes=new();
    readonly Dictionary<string,Progress> progress=new();
    internal DirectShadow(string path="direct-shadow.v1.json"){
        this.path=path;
        try{
            if(File.Exists(path)&&new FileInfo(path).Length<512000){
                var loaded=JsonSerializer.Deserialize<Dictionary<string,Outcome?>>(File.ReadAllBytes(path))??new();
                foreach(var pair in loaded){
                    if(pair.Value==null)continue;
                    pair.Value.Hash=pair.Key;
                    if(pair.Value.Result=="active"&&DateTime.UtcNow-pair.Value.StartedUtc>TimeSpan.FromHours(6))pair.Value.Result="interrupted";
                    outcomes[pair.Key]=pair.Value;
                }
            }
        }catch(Exception ex)when(ex is IOException or JsonException or UnauthorizedAccessException){}
    }
    internal IReadOnlyDictionary<string,Outcome> Outcomes=>outcomes;
    internal void Supersede(Job old,Job next,DateTime now){
        if(!outcomes.TryGetValue(old.Hash,out var previous))
            outcomes[old.Hash]=previous=new Outcome{Hash=old.Hash,Group=DirectSpeeds.Group(old.Title),Size=old.Size};
        Finalize(previous,"superseded",now);
        progress.Remove(old.Hash);progress.Remove(next.Hash);
        outcomes[next.Hash]=new Outcome{Hash=next.Hash,Group=DirectSpeeds.Group(next.Title),Size=next.Size,StartedUtc=now};
        Save();
    }
    internal void Observe(IEnumerable<Job> jobs,IDictionary<string,Transfer> tasks,DateTime? nowUtc=null){
        DateTime now=nowUtc??DateTime.UtcNow;
        var direct=jobs.Where(j=>!j.Local).DistinctBy(j=>j.Hash,StringComparer.OrdinalIgnoreCase)
            .ToDictionary(j=>j.Hash,StringComparer.OrdinalIgnoreCase);
        int concurrent=tasks.Values.Count(t=>t.progress<1&&t.state is "downloading" or "forcedDL" or "stalledDL");
        bool changed=false;
        foreach(var (hash,job) in direct){
            bool active=outcomes.TryGetValue(hash,out var a)&&a.Result=="active";
            if(!tasks.TryGetValue(hash,out var t)){
                if(active){Finalize(a!,"removed",now);changed=true;progress.Remove(hash);}
                continue;
            }
            bool terminal=t.progress>=1||t.state is "error" or "missingFiles" or "stoppedDL" or "pausedDL";
            bool downloading=t.state is "downloading" or "forcedDL" or "stalledDL" or "metaDL";
            if(terminal){
                if(active&&Consume(a!,t,now))changed=true;
                if(active){Finalize(a!,t.progress>=1?"complete":t.state,now);changed=true;}
                progress.Remove(hash);continue;
            }
            if(!downloading){progress.Remove(hash);continue;}
            if(!active){
                a=new Outcome{Hash=hash,Group=DirectSpeeds.Group(job.Title),Size=job.Size,StartedUtc=now,MaxConcurrent=concurrent};
                outcomes[hash]=a;active=true;changed=true;
            }
            a!.MaxConcurrent=Math.Max(a.MaxConcurrent,concurrent);
            if(progress.ContainsKey(hash))changed|=Consume(a,t,now);
            progress[hash]=new Progress{Bytes=t.downloaded,AtUtc=now};
        }
        if(changed)Save();
    }
    // A-policy only: return persistently weak active transfers for a read-only
    // re-query. Nothing here stops or replaces a task or touches downloaded data.
    internal IEnumerable<Outcome> WeakForReview(DateTime now,Func<string,bool>? belowFloor=null){
        foreach(var a in outcomes.Values){
            if(a.Result!="active"||a.ActiveSeconds<90||a.AdviceCount>0&&now<a.NextAdviceUtc)continue;
            double rate=a.Bytes/1048576d/a.ActiveSeconds;
            if(rate>=0.10&&belowFloor?.Invoke(a.Hash)!=true)continue;
            a.AdviceCount++;a.NextAdviceUtc=now.AddMinutes(Math.Min(60,5*Math.Pow(2,Math.Min(3,a.AdviceCount-1))));
            yield return a;
        }
    }
    internal void SetHint(string hash,string hint){if(outcomes.TryGetValue(hash,out var a)){a.Hint=hint;Save();}}
    bool Consume(Outcome a,Transfer t,DateTime now){
        if(!progress.TryGetValue(a.Hash,out var p))return false;
        double seconds=(now-p.AtUtc).TotalSeconds;
        if(seconds<=0||seconds>10){progress[a.Hash]=new Progress{Bytes=t.downloaded,AtUtc=now};return false;}
        long delta=Math.Max(0,t.downloaded-p.Bytes);
        a.Bytes+=delta;a.ActiveSeconds+=seconds;a.Samples++;
        if(delta==0||t.dlspeed<=0)a.ZeroSeconds+=seconds;
        if(a.FirstByteMs<0&&delta>0)a.FirstByteMs=(now-a.StartedUtc).TotalMilliseconds;
        progress[a.Hash]=new Progress{Bytes=t.downloaded,AtUtc=now};return true;
    }
    void Finalize(Outcome a,string result,DateTime now){a.Result=result;a.FinishedUtc=now;}
    void Save(){
        while(outcomes.Count>256)outcomes.Remove(outcomes.MinBy(p=>p.Value.FinishedUtc==default?p.Value.StartedUtc:p.Value.FinishedUtc).Key);
        try{
            string tmp=path+".tmp";
            using(var fs=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(fs,outcomes);fs.Flush(true);}
            File.Move(tmp,path,true);
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
    }
}
