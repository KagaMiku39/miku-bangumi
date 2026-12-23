static class QueuePriority {
    internal static bool Eligible(Job j,Transfer t)=>!j.Local&&j.Hash==t.hash&&
        j.Origin is JobOrigin.AutoFollow or JobOrigin.ManualMagnet or JobOrigin.ManualPlan or JobOrigin.DirectSelection&&
        t.priority>0&&t.progress<1&&t.state is "queuedDL" or "downloading" or "stalledDL" or "metaDL";

    internal static string[] Snapshot(IEnumerable<Transfer> tasks){
        var queue=tasks.Where(t=>t.priority>0).OrderBy(t=>t.priority).ToArray();
        if(queue.Where((t,i)=>t.priority!=i+1).Any())throw new InvalidDataException();
        return queue.Select(t=>t.hash).ToArray();
    }

    // Fill only the participating slots, even when other torrents are interleaved.
    internal static string[] Arrange(string[] queue,HashSet<string> movable,List<string> baseline,string? from,string? to){
        var group=queue.Where(movable.Contains).ToList();
        if(from==null){
            var saved=baseline.Where(movable.Contains).Distinct().ToList();
            return Fill(queue,saved.ToHashSet(),saved);
        }
        int index=group.IndexOf(to!);
        if(index<0||!group.Remove(from))throw new InvalidOperationException("提示：任务状态已变化，请重新拖动。");
        group.Insert(index,from);
        return Fill(queue,movable,group);
    }
    // Reorder already queued episodes for selected shows without re-adding or
    // restarting them. A chosen start begins the cycle for that direction;
    // episodes outside it follow afterwards so no existing work is dropped.
    // Selected shows occupy leading movable slots in round-robin order.
    internal static string[] OrderShows(string[] queue,IEnumerable<Job> jobs,HashSet<string> movable,
        IReadOnlyList<(string Id,int Start,bool Descending)> plans){
        var byHash=jobs.Where(j=>movable.Contains(j.Hash)).GroupBy(j=>j.Hash)
            .ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);
        var sequences=new List<List<string>>();
        var selected=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var plan in plans){
            var rows=byHash.Values.Where(j=>j.Key.StartsWith(plan.Id+"-",StringComparison.Ordinal))
                .Select(j=>(j.Hash,j.Episode)).Distinct().ToList();
            int startPack=PackOrder.PackIndex(plan.Start);
            var packs=rows.Where(x=>x.Episode>0).GroupBy(x=>PackOrder.PackIndex(x.Episode));
            IEnumerable<IGrouping<int,(string Hash,int Episode)>> orderedPacks=plan.Descending
                ?packs.OrderBy(g=>g.Key<=startPack?0:1).ThenByDescending(g=>g.Key)
                :packs.OrderBy(g=>g.Key>=startPack?0:1).ThenBy(g=>g.Key);
            var sequence=new List<string>();
            foreach(var pack in orderedPacks){
                var rowsInPack=pack.Key==startPack&&plan.Start>0
                    ?(plan.Descending?pack.OrderBy(x=>x.Episode<=plan.Start?0:1).ThenByDescending(x=>x.Episode)
                        :pack.OrderBy(x=>x.Episode>=plan.Start?0:1).ThenBy(x=>x.Episode))
                    :(plan.Descending?pack.OrderByDescending(x=>x.Episode):pack.OrderBy(x=>x.Episode));
                sequence.AddRange(rowsInPack.ThenBy(x=>x.Hash,StringComparer.OrdinalIgnoreCase).Select(x=>x.Hash));
            }
            sequence.AddRange(rows.Where(x=>x.Episode<=0).Select(x=>x.Hash).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase));
            if(sequence.Count==0)continue;
            sequences.Add(sequence);selected.UnionWith(sequence);
        }
        if(sequences.Count==0)return queue;
        var desired=new List<string>();
        for(int depth=0;sequences.Any(s=>depth<s.Count);depth++)
            foreach(var sequence in sequences)if(depth<sequence.Count)desired.Add(sequence[depth]);
        desired.AddRange(queue.Where(h=>movable.Contains(h)&&!selected.Contains(h)));
        return Fill(queue,movable,desired);
    }
    static string[] Fill(string[] queue,HashSet<string> slots,List<string> order){
        int i=0;
        return queue.Select(h=>slots.Contains(h)?order[i++]:h).ToArray();
    }

    // Fix the prefix one position at a time. To bring a fixed item forward,
    // move the movable items immediately before it down instead.
    internal static IEnumerable<(string Hash,bool Up)> Steps(string[] start,string[] target,HashSet<string> movable){
        var q=start.ToArray();
        for(int i=0;i<q.Length;i++){
            if(q[i]==target[i])continue;
            int end=Array.IndexOf(q,target[i],i);
            if(end<0)throw new InvalidDataException();
            bool up=movable.Contains(target[i]);
            for(int k=end;k>i;k--){
                string hash=q[up?k:k-1];
                if(!movable.Contains(hash))throw new InvalidDataException();
                (q[k-1],q[k])=(q[k],q[k-1]);
                yield return (hash,up);
            }
        }
    }

    internal static async Task Apply(Downloader client,string[] start,string[] target,HashSet<string> movable,
        Func<Dictionary<string,Transfer>,HashSet<string>> allowed,Action<Dictionary<string,Transfer>> commit){
        var expected=start.ToArray();
        var undo=new Stack<(string Hash,bool Up)>();
        void Swap(string hash,bool up){
            int i=Array.IndexOf(expected,hash),j=i+(up?-1:1);
            (expected[i],expected[j])=(expected[j],expected[i]);
        }
        async Task<Dictionary<string,Transfer>> Read(){
            var live=(await client.List()).ToDictionary(t=>t.hash);
            if(!movable.IsSubsetOf(allowed(live)))throw new InvalidDataException();
            return live;
        }
        async Task<Dictionary<string,Transfer>> Verify(){
            for(int i=0;;i++){
                var live=await Read();
                if(expected.SequenceEqual(Snapshot(live.Values)))return live;
                // qB can report its previous snapshot for over a second after a
                // successful priority change. Poll only, never repeat the POST.
                if(i>=16)throw new InvalidDataException();
                await Task.Delay(i<2?100:250);
            }
        }
        (string Hash,bool Up)? pending=null;
        try{
            Dictionary<string,Transfer>? latest=null;
            foreach(var step in Steps(start,target,movable)){
                pending=step;
                await client.StepPriority(step.Hash,step.Up);
                Swap(step.Hash,step.Up);
                latest=await Verify();
                undo.Push(step);pending=null;
            }
            commit(latest??await Verify());
        }catch(Exception error){
            try{
                // A lost response can mean the step already took effect. Never replay it.
                var actual=Snapshot((await Read()).Values);
                if(pending is {} p){
                    expected=start.ToArray();
                    foreach(var s in undo.Reverse())Swap(s.Hash,s.Up);
                    if(!expected.SequenceEqual(actual)){Swap(p.Hash,p.Up);undo.Push(p);}
                }
                if(!actual.SequenceEqual(expected))throw new InvalidDataException();
                foreach(var step in undo){
                    await client.StepPriority(step.Hash,!step.Up);
                    Swap(step.Hash,!step.Up);
                    await Verify();
                }
            }catch(Exception rollback){
                throw new InvalidOperationException("提示：无法确认队列回滚，请检查 qB 顺序。",new AggregateException(error,rollback));
            }
            throw new InvalidOperationException("提示：优先级调整失败，已核对原顺序。",error);
        }
    }
}

partial class Desk {
    HashSet<string> Movable(Dictionary<string,Transfer> live)=>state.Jobs.Values
        .Where(j=>!Paused&&live.TryGetValue(j.Hash,out var t)&&QueuePriority.Eligible(j,t)&&Own(j,t))
        .Select(j=>j.Hash).ToHashSet();

    string? dragging;
    Dictionary<string,int>? priorityPreview;
    int DisplayPriority(string hash)=>priorityPreview?.GetValueOrDefault(hash)??tasks[hash].priority;
    readonly Label priorityHint=new();
    void BindPriority(){
        Caption(priorityHint,"",554,75,110,35,muted,9);
        priorityHint.Visible=false;
        jobs.AllowDrop=true;
        jobs.CanDragRow=row=>!Paused&&row.Tag is Job j&&tasks.TryGetValue(j.Hash,out var t)&&QueuePriority.Eligible(j,t)&&Own(j,t);
        jobs.ItemDrag+=(_,e)=>{
            if(e.Button!=MouseButtons.Left||e.Item is not ListViewItem row||!Movable(tasks).Contains(row.Name))return;
            dragging=row.Name;
            try{jobs.DoDragDrop(new DataObject("MikuQueue",dragging),DragDropEffects.Move);}
            finally{dragging=null;}
        };
        string? Target(DragEventArgs e){
            if(dragging==null)return null;
            var pt=jobs.PointToClient(new Point(e.X,e.Y));
            var row=jobs.GetItemAt(pt.X,pt.Y);
            if(row==null||row.Name==dragging||!Movable(tasks).Contains(row.Name))return null;
            return row.Name;
        }
        jobs.DragOver+=(_,e)=>{
            var pt=jobs.PointToClient(new Point(e.X,e.Y));
            if(dragging!=null&&jobs.GetItemAt(pt.X,pt.Y) is {} row){
                if(pt.Y>jobs.ClientSize.Height-16&&row.Index+1<jobs.Items.Count)jobs.EnsureVisible(row.Index+1);
                if(pt.Y<40&&row.Index>0)jobs.EnsureVisible(row.Index-1);
            }
            e.Effect=Target(e)!=null?DragDropEffects.Move:DragDropEffects.None;
        };
        jobs.DragDrop+=(_,e)=>{if(Target(e) is {} to)_=ChangePriority(dragging,to);};
    }
    async Task ChangePriority(string? from,string? to){
        if(updating||directPlanning||directWorking||Paused){
            status.Text=Paused?"请先继续下载再调整顺序。":"正在刷新任务，请稍后再试。";return;
        }
        var original=state.AutomaticOrder;
        if(from==null&&original.Count==0)return;
        // Show a provisional drop immediately. Work reads a fresh queue and
        // redraws on all exits, including connection failure or a stale target.
        if(!busy&&!working&&from!=null&&to!=null){
            var current=Movable(tasks);
            if(current.Contains(from)&&current.Contains(to)){
                try{
                    var draft=QueuePriority.Arrange(QueuePriority.Snapshot(tasks.Values),current,original,from,to);
                    priorityPreview=draft.Select((hash,i)=>(hash,rank:i+1)).ToDictionary(x=>x.hash,x=>x.rank);
                    Render();
                }catch(InvalidDataException){ /* changing queue, wait for the server snapshot */ }
                finally{priorityPreview=null;}
            }
        }
        await Work(async()=>{
            var group=Movable(tasks);
            var start=QueuePriority.Snapshot(tasks.Values);
            if(from==null){
                group.IntersectWith(original);
                if(original.Any(h=>tasks.TryGetValue(h,out var t)&&t.progress<1&&!group.Contains(h))){
                    status.Text="部分任务暂停或不可调整，保留手排顺序，请稍后恢复。";return;
                }
            }
            var target=QueuePriority.Arrange(start,group,original,from,to);
            if(from!=null&&start.SequenceEqual(target))return;
            var saved=from==null?new List<string>():original.Union(start.Where(group.Contains)).ToList();
            status.Text="正在调整下载顺序…";
            // Only the view previews the move. Work renders the verified order on exit.
            priorityPreview=target.Select((hash,i)=>(hash,rank:i+1)).ToDictionary(x=>x.hash,x=>x.rank);
            try{
                Render();
                await QueuePriority.Apply(client,start,target,group,Movable,live=>{
                    state.AutomaticOrder=saved;
                    try{state.Save();}catch{state.AutomaticOrder=original;throw;}
                    tasks=live;
                });
            }finally{priorityPreview=null;}
            nextPromote=0;
            status.Text=from==null?"已恢复自动顺序":"优先级已手动调整";
        });
    }
}
