// Extra download slots are meant to be a slow, sticky signal, not a reaction to one
// noisy speed sample. Low-speed time earns credit; a quick burst only drains it slowly.
record struct SlowCredit(double CreditMs,long At);
static class SlotPolicy {
    internal const int BaseJobs=12,MaxExtra=3;
    internal const long SlowMs=90000,CreditCapMs=SlowMs*2,MaxSampleMs=15000;
    internal const double RecoveryDrain=0.5;
    internal static bool Active(Transfer t)=>t.progress<1&&(t.state=="downloading"||t.state=="stalledDL");
    internal static bool Backlog(Transfer t)=>Active(t)||t.progress<1&&t.state=="queuedDL";
    internal static int Observe(IDictionary<string,SlowCredit> history,IEnumerable<Transfer> list,long now){
        var active=list.Where(Active).ToArray();
        var present=new HashSet<string>(active.Select(t=>t.hash),StringComparer.OrdinalIgnoreCase);
        foreach(var key in history.Keys.Where(k=>!present.Contains(k)).ToArray())history.Remove(key);
        foreach(var t in active){
            bool low=t.dlspeed<8192;
            if(!history.TryGetValue(t.hash,out var old)){
                if(low)history[t.hash]=new SlowCredit(0,now);
                continue;
            }
            long elapsed=Math.Clamp(now-old.At,0,MaxSampleMs);
            if(elapsed==0)continue;
            double credit=old.CreditMs+(low?elapsed:-elapsed*RecoveryDrain);
            if(credit<=0)history.Remove(t.hash);
            else history[t.hash]=new SlowCredit(Math.Min(credit,CreditCapMs),now);
        }
        return Qualified(history,active);
    }
    // Try at most two spare slots if the whole queue is starved at startup.
    // Keep the existing overall cap and cooldown. Never stop or reorder a task.
    internal static int Starved(IEnumerable<Transfer> list,ref long since,long now){
        var rows=list.ToArray();
        var active=rows.Where(Active).ToArray();
        int waiting=rows.Count(t=>t.state=="queuedDL"&&t.progress<1);
        if(active.Length<BaseJobs||waiting==0||active.Sum(t=>t.dlspeed)>=256*1024||
            active.Count(t=>t.dlspeed<8192)<BaseJobs/2){
            since=-1;return 0;
        }
        if(since<0)since=now;
        return now-since>=30000?Math.Min(2,waiting+active.Length-BaseJobs):0;
    }
    static int Qualified(IEnumerable<KeyValuePair<string,SlowCredit>> history,IEnumerable<Transfer> active){
        var hashes=active.Select(t=>t.hash).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Math.Min(MaxExtra,history.Count(p=>p.Value.CreditMs>=SlowMs&&hashes.Contains(p.Key)));
    }
    internal static int DesiredSlots(IReadOnlyDictionary<string,SlowCredit> history,IEnumerable<Transfer> list){
        var rows=list.ToArray();
        int backlog=rows.Count(Backlog);
        return Math.Min(Math.Max(0,backlog-BaseJobs),Qualified(history,rows.Where(Active)));
    }
}
