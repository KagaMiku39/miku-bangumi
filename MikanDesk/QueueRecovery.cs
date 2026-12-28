// A transient metadata delay is normal. Only intervene if every occupied slot
// has been unproductive for two minutes, and a different queued job has peers
// or announces. Never start/stop, re-source, or take over an external download.
sealed class QueueRecovery {
    long since=-1,last=-1,next;
    Dictionary<string,long> baseline=new();
    readonly Dictionary<string,long> tried=new();
    public void Clear(){since=last=-1;baseline.Clear();}
    internal string? Observe(IEnumerable<Transfer> rows,int slots,long now,Func<Transfer,bool> allowed){
        var items=rows.Where(t=>t.progress<1&&t.priority>0).ToArray();
        var active=items.Where(t=>t.state is "downloading" or "metaDL" or "stalledDL").ToArray();
        var candidate=items.Where(t=>t.state=="queuedDL"&&(t.trackers_count>0||t.num_seeds>0)
                &&allowed(t)&&tried.GetValueOrDefault(t.hash)<=now)
            .OrderBy(t=>t.priority).FirstOrDefault();
        if(slots<2||active.Length!=slots||candidate==null||now<next||
            active.Any(t=>!allowed(t)||t.dlspeed>=65536||t.num_seeds>0&&t.progress>=.95)){
            Clear();return null;
        }
        if(since<0||now<last||now-last>12000||baseline.Count!=active.Length||
            active.Any(t=>!baseline.TryGetValue(t.hash,out var b)||t.downloaded<b||
                t.downloaded-b>Math.Max(262144,32768*(now-since)/1000))){
            since=now;
            baseline=active.ToDictionary(t=>t.hash,t=>t.downloaded);
        }
        last=now;
        if(now-since<120000)return null;
        Clear();next=now+30000;
        foreach(var hash in tried.Where(p=>p.Value<=now).Select(p=>p.Key).ToArray())tried.Remove(hash);
        tried[candidate.hash]=now+600000;
        return candidate.hash;
    }
}
partial class Desk {
    readonly QueueRecovery recovery=new();
    // These public indexes return a BTIH without an announce list. Only the
    // vetted public-index path receives public trackers. A user's own magnet,
    // a private torrent, or an existing job is never augmented.
    internal static string CatalogMagnet(DirectRelease r){
        if(r.Source is not ("AnimeGarden" or "爱恋动漫" or "漫猫动漫" or "末日动漫" or "Bangumi.moe" or "蜜柑计划" or "AniBT"))return r.Magnet;
        if(r.Hash.Length!=40||!r.Hash.All(Uri.IsHexDigit)||!TryMagnetHash(r.Magnet,out var key)||
            !key.Equals(r.Hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        return "magnet:?xt=urn:btih:"+key+"&tr="+Uri.EscapeDataString("udp://tracker.opentrackr.org:1337/announce")+
            "&tr="+Uri.EscapeDataString("udp://open.stealth.si:80/announce")+
            "&tr="+Uri.EscapeDataString("udp://tracker.torrent.eu.org:451/announce");
    }
    async Task RecoverBlockedQueue(){
        bool Blocked()=>!StableLink||Paused||working||busy||directWorking||directPlanning||quit||switchRunning||
            applied?.Down!=0||!config.Adaptive||state.AutomaticOrder.Count>0||DirectPlanStore.Data.Active;
        if(Blocked()){recovery.Clear();return;}
        var owned=state.Jobs.Values.Where(j=>!j.Local&&j.Origin is JobOrigin.DirectSelection or JobOrigin.AutoFollow)
            .Where(j=>tasks.TryGetValue(j.Hash,out var t)&&Own(j,t)).Select(j=>j.Hash).ToHashSet();
        var hash=recovery.Observe(tasks.Values,applied!.Jobs,Environment.TickCount64,t=>owned.Contains(t.hash));
        if(hash==null||Blocked())return;
        try{
            var job=state.Jobs.Values.First(j=>j.Hash==hash);
            var live=await client.List();
            if(Blocked()||!live.Any(t=>t.hash==hash&&Own(job,t)&&t.state=="queuedDL"&&t.priority>0)||
                live.Any(t=>t.dlspeed>=65536||t.state is "downloading" or "metaDL" or "stalledDL"&&!owned.Contains(t.hash)))return;
            await client.Prioritize(hash);
            nextPromote=Environment.TickCount64+120000;
            Sync.Note($"排队调整 · 全部下载位持续低速，试下 {job.Name} 第 {job.Episode} 集");
        }catch(Exception ex){Sync.Note("排队调整 · "+Sync.Explain(ex));}
    }
}
