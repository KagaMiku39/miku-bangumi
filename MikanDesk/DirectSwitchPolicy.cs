// Conservative B0 gate. This is only the decision function; no caller may
// switch a task unless every condition is true and the user enabled the option.
static class DirectSwitchPolicy {
    internal const double ZeroSeconds=120;
    internal static bool CanSwitch(bool enabled,Job? job,Transfer? task,DirectShadow.Outcome? seen,
        bool paused,bool working,bool planActive,int previousAttempts,bool candidateAlreadyUsed){
        if(!enabled||paused||working||planActive||previousAttempts!=0||candidateAlreadyUsed)return false;
        if(job==null||!SourceTrial.Supported(job))return false;
        if(!ActiveZero(task))return false;
        return seen!=null&&seen.Result=="active"&&seen.Bytes==0&&seen.FirstByteMs<0&&seen.ZeroSeconds>=ZeroSeconds;
    }
    internal static bool ActiveZero(Transfer? t)=>t is {
        progress:0,downloaded:0,completed:0,downloaded_session:0,dlspeed:0,dl_limit:0 or -1,
        state:"downloading" or "forcedDL" or "stalledDL" or "metaDL"};

    internal static bool Used(State state,IEnumerable<Transfer> tasks,string hash){
        bool Match(string other)=>hash.Equals(other,StringComparison.OrdinalIgnoreCase);
        return tasks.Any(t=>Match(t.hash))||state.Jobs.Values.Any(j=>Match(j.Hash))||
            state.DirectAddIntents.Values.Any(intent=>Match(intent.Release.Hash))||
            state.ExternalJobs.Keys.Any(Match)||state.Replaced.Values.Any(j=>Match(j.Hash))||
            state.DirectSwitches.Values.Concat(state.PastTrials).Any(s=>Match(s.NewJob.Hash)||Match(s.OldJob.Hash));
    }

    // Six utility points correspond to doubling (1 + seeders). Use the stronger
    // of qB's connected seeders and the old release's current NYAA report.
    internal const double MinimumGain=6;
    internal static DirectRelease? Choose(Job job,Transfer old,AliasIndex index,IReadOnlyList<DirectRelease> rows,
        Func<string,double> bonus,Func<string,bool> used,Func<DirectRelease,bool>? fasterTranslation=null,bool measuredTrial=false){
        var prior=index.Analyze(Desk.EpisodeTitle(job.Title));
        // A validated sidecar release has no Chinese tag in its video title.
        // Require the exact verified foreign alias and episode before recovery.
        if(measuredTrial&&job.MatchChinese&&prior.episode==0&&index.ForeignSubject!=null&&
            SubtitleCatalog.Key(Path.GetFileNameWithoutExtension(job.Title)) is {Season:1} k&&
            k.Number==job.Episode&&index.MatchesStem(k.Name))prior=(job.Episode,300);
        if(prior.episode!=job.Episode||prior.score<100||job.Episode<=0)return null;
        bool Original(DirectRelease r)=>job.Hash.Equals(r.Hash,StringComparison.OrdinalIgnoreCase);
        int swarm=rows.Where(r=>Original(r)&&r.Source=="NYAA").Select(r=>r.Seeders).DefaultIfEmpty().Max();
        swarm=Math.Max(swarm,(int)Math.Clamp(old.num_seeds,0,int.MaxValue-1));
        double Utility(DirectRelease r)=>Desk.DirectUtility(r)+bonus(r.Title);
        double baseline=Utility(new("NYAA",job.Title,job.Hash,"","",job.Episode,prior.score,job.Size,swarm));
        return rows.Where(r=>r.Source=="NYAA"&&r.Episode==job.Episode&&r.Seeders>=(measuredTrial?1:5)&&
            (measuredTrial&&r.Score>=100||r.Score/100>=prior.score/100||prior.score>=300&&fasterTranslation?.Invoke(r)==true||
                old.state=="metaDL"&&ActiveZero(old)&&r.Score/100==2&&Desk.SimplifiedDual(r.Title))&&
            !Original(r)&&r.Hash.Length==40&&r.Hash.All(char.IsAsciiHexDigit)&&
            index.Analyze(Desk.EpisodeTitle(r.Title))==(r.Episode,r.Score)&&(measuredTrial||Utility(r)>=baseline+MinimumGain)&&!used(r.Hash))
            .OrderByDescending(Utility).ThenByDescending(r=>r.Seeders).FirstOrDefault();
    }
}

// Only a downloaded payload that failed local validation is quarantined.
// A failed HTTP request, including a broken compressed stream, is retryable.
sealed class SwitchSeedChecks(Func<long> clock){
    readonly Dictionary<string,long> retryAt=new(StringComparer.OrdinalIgnoreCase);
    internal bool Deferred(string hash)=>retryAt.TryGetValue(hash,out var until)&&clock()<until;
    internal void Validate(DirectRelease release,byte[] seed){
        try{
            var meta=TorrentGuard.Inspect(seed,release.Hash,selective:true);
            Desk.EpisodeFiles(release,meta.Files);
        }catch(InvalidDataException){
            if(retryAt.Count>=256)retryAt.Remove(retryAt.MinBy(pair=>pair.Value).Key);
            retryAt[release.Hash]=clock()+15*60*1000;
            throw;
        }
    }
}

// Process-local, monotonic. A lost poll, sleep or restart cannot contribute
// time to a later run. The aggregate shadow still serves read-only advice.
sealed class DirectSwitchWatch {
    readonly Dictionary<string,(long Start,long Last)> samples=new();
    internal void Reset()=>samples.Clear();
    internal void Observe(string hash,bool valid,long now){
        if(!valid){samples.Remove(hash);return;}
        samples[hash]=samples.TryGetValue(hash,out var prior)&&now-prior.Last is >=0 and <=10000
            ?(prior.Start,now):(now,now);
    }
    internal bool Ready(string hash,long now)=>samples.TryGetValue(hash,out var run)&&
        now-run.Last is >=0 and <=10000&&run.Last-run.Start>=DirectSwitchPolicy.ZeroSeconds*1000;
}
