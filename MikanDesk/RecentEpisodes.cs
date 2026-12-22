// Promote only the most recent episode of each followed series. The rest keep
// their native queue order. Old jobs lack a Mikan date, so use the torrent's date.
static class RecentEpisodes {
    internal static DateOnly? Date(Job job,Transfer t){
        if(job.ReleaseDay!=null)return job.ReleaseDay;
        if(t.creation_date is <=0 or >253402214399)return null;
        return DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(t.creation_date).LocalDateTime);
    }
    internal static string[] Candidates(IEnumerable<Job> jobs,IReadOnlyDictionary<string,Transfer> tasks,
        Func<Job,Transfer,bool> owned,int slots,DateOnly today,IReadOnlyCollection<string>? manual=null){
        int limit=slots>=6?2:1;
        var recent=new List<(Transfer Task,DateOnly Day)>();
        foreach(var group in jobs.GroupBy(j=>j.Key.Split('-')[0])){
            bool Eligible(Job job,out Transfer task,out DateOnly day){
                task=null!;day=default;
                if(manual?.Contains(job.Hash)==true||!tasks.TryGetValue(job.Hash,out var t)||!SlotPolicy.Backlog(t)||!owned(job,t))return false;
                if(Date(job,t) is not {} value||value>today||today.DayNumber-value.DayNumber>=7)return false;
                task=t;day=value;return true;
            }
            var newest=group.MaxBy(j=>j.Episode)!;
            if(manual?.Contains(newest.Hash)==true)continue;
            if(Eligible(newest,out var t,out var day)){recent.Add((t,day));continue;}
            // If the newest episode is already complete (or otherwise not actionable),
            // the newest older queued backlog may still be promoted. A manual newest
            // episode keeps its whole show out of automatic promotion (above).
            var older=group.Where(j=>!ReferenceEquals(j,newest)).OrderByDescending(j=>j.Episode).FirstOrDefault(j=>Eligible(j,out _,out _));
            if(older!=null&&Eligible(older,out var fallback,out var fallbackDay))recent.Add((fallback,fallbackDay));
        }
        // A promoted episode may still be waiting in the top queue zone rather
        // than actively downloading. It already occupies one of the limited
        // priority places, so do not hand out the same place again next round.
        int used=recent.Count(item=>SlotPolicy.Active(item.Task)||
            item.Task.state=="queuedDL"&&item.Task.priority<=limit);
        int free=limit-used;
        if(free<=0)return [];
        return recent.Where(item=>item.Task.state=="queuedDL"&&item.Task.priority>limit)
            .OrderByDescending(item=>item.Day).ThenBy(item=>item.Task.priority)
            .Take(free).Reverse().Select(item=>item.Task.hash).ToArray();
    }
}
partial class Desk {
    long nextPromote;
    // Change qB priorities only. Preempted items remain queued, never manually stopped.
    async Task PrioritizeSync(List<string> keys){
        if(!config.RecentFirst||keys.Count==0||Paused||state.AutomaticOrder.Count!=0)return;
        await directSubmission.WaitAsync();
        try{
            var live=(await client.List()).ToDictionary(t=>t.hash);
            var heads=keys.Distinct().Select(key=>state.Jobs.GetValueOrDefault(key)).OfType<Job>()
                .Where(j=>!j.Local&&live.TryGetValue(j.Hash,out var t)&&Own(j,t)&&t.priority>0&&Active(t))
                .OrderByDescending(j=>DirectStore.All.TryGetValue(IdOf(j.Key),out var sub)&&sub.Baseline>=0&&j.Episode>sub.Baseline)
                .Select(j=>j.Hash).ToArray();
            if(heads.Length==0||heads.Select((hash,i)=>live[hash].priority==i+1).All(x=>x))return;
            foreach(var hash in heads.Reverse()){
                if(Paused||working||quit||!config.RecentFirst)return;
                await client.Prioritize(hash);
            }
            nextPromote=Environment.TickCount64+120000;
            tasks=(await client.List()).ToDictionary(t=>t.hash);
        }catch(Exception ex){Sync.Note("追更顺序 · "+Sync.Explain(ex));}
        finally{directSubmission.Release();}
    }
    async Task PromoteRecent(){
        if(!config.RecentFirst||Paused||busy||working||applied==null||Environment.TickCount64<nextPromote)return;
        var candidates=RecentEpisodes.Candidates(state.Jobs.Values,tasks,Own,applied.Jobs,DateOnly.FromDateTime(DateTime.Today),state.AutomaticOrder);
        if(candidates.Length==0)return;
        nextPromote=Environment.TickCount64+120000;
        try{
            foreach(string hash in candidates){
                if(Paused||busy||working||!config.RecentFirst)return;
                await client.Prioritize(hash);
            }
        }catch(Exception ex){Sync.Note("追更优先 · "+Sync.Explain(ex));}
    }
}
