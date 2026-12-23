partial class Desk {
    bool JobBackedOrderable(string id)=>!DirectStore.All.ContainsKey(id)&&
        state.Jobs.Values.Any(j=>IdOf(j.Key)==id&&!j.Local);
    string JobBackedTitle(string id)=>state.Groups.Values.FirstOrDefault(g=>g.Id==id&&g.Group=="direct")?.Name
        ??state.Jobs.Values.First(j=>IdOf(j.Key)==id).Name;
    void PlanJobQueue(string[] ids){
        var episodes=state.Jobs.Values.Where(j=>ids.Contains(IdOf(j.Key))).Select(j=>j.Episode).ToArray();
        int low=episodes.Length==0?1:Math.Max(1,episodes.Min()),high=episodes.Length==0?low:Math.Max(low,episodes.Max());
        using var f=Dialog("下载顺序",480,296);
        Say(f,ids.Length==1?JobBackedTitle(ids[0]):$"已选 {ids.Length} 部番剧",24,10,432,34,true);
        Say(f,"调整已有任务的下载优先级，不重新下载，也不修改已完成、暂停、外部或特典任务。",24,47,432,42);
        Say(f,"起始集",24,102,92,32,true);
        var start=Put(f,new NumericUpDown{Minimum=low,Maximum=high,Value=DirectPlanStore.Data.NewestFirst?high:low,
            AccessibleName="起始集",TextAlign=HorizontalAlignment.Center,BorderStyle=BorderStyle.FixedSingle,BackColor=soft,ForeColor=ink},122,100,172,34);
        Say(f,"下载顺序",24,150,92,32,true);
        var direction=Put(f,new ChoiceBar("下载顺序",DirectPlanStore.Data.NewestFirst?1:0,"正序","倒序"),122,148,292,35);
        var hint=Say(f,"",24,196,432,30);
        void SyncHint()=>hint.Text=$"从第 {start.Value:0} 集开始{(direction.SelectedIndex==0?"正序（集数递增）":"倒序（集数递减）")}，其余已有任务排在其后。";
        start.ValueChanged+=(_,_)=>SyncHint();direction.SelectedIndexChanged+=(_,_)=>SyncHint();SyncHint();
        Command(f,"取消",247,242,104,f.Close);
        Command(f,"调整顺序",363,242,140,()=>{
            if(working||busy||directPlanning||directWorking||updating){hint.Text="正在处理其他任务，请稍后重试。";return;}
            if(Paused){hint.Text="请先继续下载，再调整队列顺序。";return;}
            int episode=(int)start.Value;bool descending=direction.SelectedIndex==1;
            f.Close();
            _=ApplyShowQueueOrder(ids,episode,descending);
        },true);
        ScaleDialog(f);if(testing)f.Opacity=0;f.ShowDialog(this);
    }
    async Task ApplyShowQueueOrder(string[] ids,int start,bool descending){
        if(directWorking||directPlanning||updating||Paused){
            status.Text=Paused?"请先继续下载，再调整队列顺序。":"正在处理其他任务，请稍后重试。";return;
        }
        await Work(async()=>{
            await ReleasePackHolds(ids);
            var group=Movable(tasks);
            var selected=state.Jobs.Values.Where(j=>ids.Contains(IdOf(j.Key))&&group.Contains(j.Hash)).ToArray();
            if(selected.Length==0){status.Text="没有可调整的排队任务（可能已完成、暂停或不属于当前下载器）。";return;}
            var current=QueuePriority.Snapshot(tasks.Values);
            var target=QueuePriority.OrderShows(current,state.Jobs.Values,group,
                ids.Select(id=>(id,start,descending)).ToArray());
            if(target.SequenceEqual(current)){status.Text="当前下载顺序已符合所选起始集和方向。";return;}
            var original=state.AutomaticOrder;
            var saved=target.ToList();
            status.Text="正在调整下载顺序…";
            try{
                await QueuePriority.Apply(client,current,target,group,Movable,live=>{
                    var before=state.AutomaticOrder;
                    state.AutomaticOrder=saved;
                    try{state.Save();}catch{state.AutomaticOrder=before;throw;}
                    tasks=live;
                });
            }catch{state.AutomaticOrder=original;throw;}
            nextPromote=0;
            status.Text=ids.Length==1?$"已调整《{JobBackedTitle(ids[0])}》下载顺序 · 从第 {start} 集起{(descending?"倒序":"正序")}":
                $"已调整 {ids.Length} 部番剧的下载顺序 · 从第 {start} 集起{(descending?"倒序":"正序")}";
        });
    }
}
