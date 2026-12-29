using System.Text;
using System.Text.Json;

sealed record FloatProgress(string Label,int Done,int Total,double Fraction);
sealed record PackSchedule(HashSet<string> Held,string[] Pause,string[] Resume);

// A pack is a consecutive block of 12 main episodes. The scheduler may let
// episodes within the current pack finish in any order, but holds every later
// pack until the current one finishes. Manual queue ordering is an explicit
// override and releases automatic holds.
static class PackOrder {
    internal const int PackSize=12;
    static string ShowKey(Job j){
        int split=j.Key.IndexOf('-');
        return split>0?j.Key[..split]:j.Key;
    }
    internal static int PackIndex(int episode)=>episode>0?(episode-1)/PackSize:-1;
    internal static string PackRange(int pack)=>$"第{pack*PackSize+1}–{(pack+1)*PackSize}集";
    static bool Stopped(string state)=>state is "stoppedDL" or "pausedDL" or "error" or "missingFiles";

    internal static (FloatProgress Overall,FloatProgress? Series,FloatProgress? Pack) Progress(
        IEnumerable<Job> jobs,IReadOnlyDictionary<string,Transfer> tasks,Func<Job,Transfer,bool> own){
        var all=jobs.ToArray();
        double Value(Job j)=>j.Local?1:tasks.TryGetValue(j.Hash,out var t)&&own(j,t)?Math.Clamp(t.progress,0,1):0;
        FloatProgress Scope(string label,IEnumerable<Job> source){
            var rows=source.ToArray();
            return new(label,rows.Count(j=>Value(j)>=1),rows.Length,rows.Length==0?0:rows.Sum(Value)/rows.Length);
        }
        var overall=Scope("整体进度",all);
        var focus=all.Where(j=>!j.Local&&tasks.TryGetValue(j.Hash,out var t)&&own(j,t)&&t.priority>0)
            .OrderBy(j=>tasks[j.Hash].priority).FirstOrDefault(j=>Value(j)<1)
            ??all.Where(j=>Value(j)<1).OrderByDescending(j=>j.Episode).FirstOrDefault()
            ??all.OrderByDescending(j=>j.Episode).FirstOrDefault();
        if(focus==null)return (overall,null,null);
        string id=ShowKey(focus);
        var show=all.Where(j=>ShowKey(j)==id).ToArray();
        var series=Scope("本番进度",show);
        int pack=focus.Episode>0?PackIndex(focus.Episode):
            show.Where(j=>j.Episode>0&&Value(j)<1).Select(j=>PackIndex(j.Episode)).DefaultIfEmpty(-1).Min();
        if(pack<0)return (overall,series,null);
        var current=Scope($"本包 · {PackRange(pack)}",show.Where(j=>j.Episode>0&&PackIndex(j.Episode)==pack));
        return (overall,series,current);
    }

    internal static PackSchedule Schedule(IEnumerable<Job> jobs,IReadOnlyDictionary<string,Transfer> tasks,
        Func<Job,Transfer,bool> own,IReadOnlySet<string> held,bool automatic){
        var next=new HashSet<string>(held,StringComparer.OrdinalIgnoreCase);
        if(!automatic){
            var release=tasks.Values.Where(t=>next.Contains(t.hash)&&t.progress<1).Select(t=>t.hash).ToArray();
            next.Clear();
            return new(next,[],release);
        }
        var owned=jobs.Where(j=>!j.Local&&j.Episode>0&&tasks.TryGetValue(j.Hash,out var t)&&own(j,t))
            .Select(j=>(Job:j,Task:tasks[j.Hash])).ToArray();
        foreach(string hash in next.ToArray()){
            var row=owned.FirstOrDefault(x=>x.Task.hash.Equals(hash,StringComparison.OrdinalIgnoreCase));
            if(row.Job==null||row.Task.progress>=1)next.Remove(hash);
        }
        var pauses=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var resumes=new List<string>();
        foreach(var group in owned.GroupBy(x=>ShowKey(x.Job))){
            int current=group.Where(x=>x.Task.progress<1).Select(x=>PackIndex(x.Job.Episode)).DefaultIfEmpty(int.MaxValue).Min();
            if(current==int.MaxValue)continue;
            foreach(var (job,t) in group.Where(x=>x.Task.progress<1)){
                int pack=PackIndex(job.Episode);
                bool isHeld=next.Contains(t.hash);
                if(pack>current){
                    // Never claim a task the user paused themselves. Once the
                    // scheduler has held it, keep holding across polls/restarts.
                    if(isHeld){if(!Stopped(t.state))pauses.Add(t.hash);}
                    else if(!Stopped(t.state)){next.Add(t.hash);pauses.Add(t.hash);}
                }else if(pack==current&&isHeld){
                    next.Remove(t.hash);
                    if(Stopped(t.state)&&t.state is not ("error" or "missingFiles"))resumes.Add(t.hash);
                }
            }
        }
        return new(next,pauses.OrderBy(x=>x,StringComparer.Ordinal).ToArray(),resumes.OrderBy(x=>x,StringComparer.Ordinal).ToArray());
    }
}

static class PackHoldStore {
    const string FileName="pack-holds.json";
    static HashSet<string> held=Load();
    internal static IReadOnlySet<string> Held=>held;
    internal static HashSet<string> Copy()=>new(held,StringComparer.OrdinalIgnoreCase);
    static HashSet<string> Load(){
        try{
            if(!File.Exists(FileName))return new(StringComparer.OrdinalIgnoreCase);
            var rows=JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(FileName))??[];
            return new(rows.Where(x=>!string.IsNullOrWhiteSpace(x)),StringComparer.OrdinalIgnoreCase);
        }catch(Exception ex)when(ex is IOException or JsonException or UnauthorizedAccessException){
            return new(StringComparer.OrdinalIgnoreCase);
        }
    }
    internal static void Save(HashSet<string> value){
        string tmp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                JsonSerializer.Serialize(stream,value.OrderBy(x=>x).ToArray());stream.Flush(true);
            }
            File.Move(tmp,FileName,true);
            held=new HashSet<string>(value,StringComparer.OrdinalIgnoreCase);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}

partial class Desk {
    async Task ReleasePackHolds(IEnumerable<string> ids){
        var shows=ids.ToHashSet();
        var selected=PackHoldStore.Held.Where(hash=>state.Jobs.Values.Any(j=>Shows(j)&&j.Hash.Equals(hash,StringComparison.OrdinalIgnoreCase))).ToArray();
        var stopped=selected.Where(hash=>tasks.TryGetValue(hash,out var t)&&t.state is "stoppedDL" or "pausedDL").ToArray();
        if(stopped.Length>0){
            await client.PauseSet(stopped,false);
            for(int i=0;i<16;i++){
                tasks=(await client.List()).ToDictionary(t=>t.hash);
                if(stopped.All(hash=>tasks.TryGetValue(hash,out var t)&&t.state is not ("stoppedDL" or "pausedDL")))break;
                await Task.Delay(i<2?100:250);
            }
        }
        foreach(string hash in selected)if(tasks.TryGetValue(hash,out var started)&&started.state is not ("stoppedDL" or "pausedDL"))
            tasks[hash]=started with{state="queuedDL"};
        var remaining=PackHoldStore.Copy();remaining.ExceptWith(selected);PackHoldStore.Save(remaining);
        bool Shows(Job j)=>j.Key.Length>0&&shows.Contains(j.Key.Split('-')[0]);
    }
    async Task AdvancePackSchedule(){
        if(Paused||busy||working||directWorking||directPlanning||DirectPlanStore.Data.Active)return;
        bool automatic=state.AutomaticOrder.Count==0;
        var plan=PackOrder.Schedule(state.Jobs.Values,tasks,Own,PackHoldStore.Held,automatic);
        if(plan.Pause.Length==0&&plan.Resume.Length==0&&plan.Held.SetEquals(PackHoldStore.Held))return;
        try{
            // Persist intent before the first mutation: a lost response may
            // already have paused a task, and a retry must still recognise it.
            var intended=PackHoldStore.Copy();intended.UnionWith(plan.Pause);intended.UnionWith(plan.Resume);
            PackHoldStore.Save(intended);
            if(plan.Pause.Length>0)await client.PauseSet(plan.Pause,true);
            if(Paused)return;
            if(plan.Resume.Length>0)await client.PauseSet(plan.Resume,false);
            PackHoldStore.Save(plan.Held);
            foreach(string hash in plan.Pause)
                if(tasks.TryGetValue(hash,out var paused))tasks[hash]=paused with{state="stoppedDL"};
            foreach(string hash in plan.Resume)
                if(tasks.TryGetValue(hash,out var started))tasks[hash]=started with{state="queuedDL"};
        }catch(Exception ex){Sync.Note("分组调度 · "+Sync.Explain(ex));}
    }
}
