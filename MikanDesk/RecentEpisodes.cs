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
            var j=group.MaxBy(j=>j.Episode)!;
            if(manual?.Contains(j.Hash)==true||!tasks.TryGetValue(j.Hash,out var t)||!SlotPolicy.Backlog(t)||!owned(j,t))continue;
            if(Date(j,t) is not {} day||day>today||today.DayNumber-day.DayNumber>=7)continue;
            recent.Add((t,day));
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
