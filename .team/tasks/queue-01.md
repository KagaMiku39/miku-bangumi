审查以下 C# 逻辑。限额为 12 并发中最多 2 部新番优先，每部只取最新集，其他保持补番。每 120 秒重新运行一次。queuedDL 的 priority 是从 1 开始的原生队列序号，每次 topPrio 将单个任务置顶。Active 包含 downloading 和 stalledDL。请给一个跨轮次边界反例和最小修复建议，不超过 250 字。

// Promote only the most recent episode of each followed series. The rest keep
// their native queue order. Old jobs lack a Mikan date, so use the torrent's date.
static class RecentEpisodes {
    internal static DateOnly? Date(Job job,Transfer t){
        if(job.ReleaseDay!=null)return job.ReleaseDay;
        if(t.creation_date is <=0 or >253402214399)return null;
        return DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(t.creation_date).LocalDateTime);
    }
    internal static string[] Candidates(IEnumerable<Job> jobs,IReadOnlyDictionary<string,Transfer> tasks,
        Func<Job,Transfer,bool> owned,int slots,DateOnly today){
        int limit=slots>=6?2:1;
        var recent=new List<(Transfer Task,DateOnly Day)>();
        foreach(var group in jobs.GroupBy(j=>j.Key.Split('-')[0])){
            var j=group.MaxBy(j=>j.Episode)!;
            if(!tasks.TryGetValue(j.Hash,out var t)||!SlotPolicy.Backlog(t)||!owned(j,t))continue;
            if(Date(j,t) is not {} day||day>today||today.DayNumber-day.DayNumber>=7)continue;
            recent.Add((t,day));
        }
        int free=limit-recent.Count(item=>SlotPolicy.Active(item.Task));
        if(free<=0)return [];
        return recent.Where(item=>item.Task.state=="queuedDL"&&item.Task.priority>limit)
            .OrderByDescending(item=>item.Day).ThenBy(item=>item.Task.priority)
            .Take(free).Reverse().Select(item=>item.Task.hash).ToArray();
    }
}

