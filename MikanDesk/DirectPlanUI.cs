partial class Desk {
    void PlanDownloads(){
        if(directWorking||directPlanning||busy||working){status.Text="正在处理任务，请稍后再试。";return;}
        DirectPlanStore.EnsureOrder();
        var cfg=DirectPlanStore.Data;
        var order=cfg.ShowOrder.ToList();
        var selected=DirectPlanScope(order,picked);
        if(selected.Count==0){
            status.Text=picked.Count==0?"请先在新番表点封面追番。":"所选番剧中没有直连追番，无法创建计划。请选择直连番剧或按 Esc 清空选择。";
            return;
        }
        var overrides=new Dictionary<string,string>(cfg.Directions);
        using var f=Dialog("下载计划",656,536);
        Say(f,"下载范围",24,18,90,30,true);
        var scope=Put(f,new ComboBox{AccessibleName="下载范围",DropDownStyle=ComboBoxStyle.DropDownList},122,20,510,32);
        if(picked.Count>0)scope.Items.Add($"已选 {picked.Count} 部 · 参与计划的直连追番 {selected.Count} 部");
        if(picked.Count==0||selected.Count<order.Count)scope.Items.Add($"全部直连追番 · {order.Count} 部");
        scope.SelectedIndex=0;
        Say(f,"下载方式",24,62,90,30,true);
        var strategy=Put(f,new ComboBox{AccessibleName="下载方式",DropDownStyle=ComboBoxStyle.DropDownList},122,64,244,32);
        strategy.Items.AddRange(["多部并发","按番逐部"]);strategy.SelectedIndex=cfg.Strategy=="sequential"?1:0;
        var direction=Put(f,new ComboBox{AccessibleName="默认集序",DropDownStyle=ComboBoxStyle.DropDownList},380,64,252,32);
        direction.Items.AddRange(["最新集优先","最早集优先"]);direction.SelectedIndex=cfg.NewestFirst?0:1;
        var hint=Say(f,"",24,101,608,28);
        Say(f,"番剧顺序",24,139,160,30,true);
        var list=Put(f,new ListBox{AccessibleName="番剧顺序",IntegralHeight=false,BackColor=soft,ForeColor=ink,BorderStyle=BorderStyle.None,HorizontalScrollbar=true},24,180,468,202);
        var visible=new List<string>();
        string? Current()=>list.SelectedIndex>=0?visible[list.SelectedIndex]:null;
        bool Desc(string id)=>overrides.TryGetValue(id,out var mode)?mode=="desc":direction.SelectedIndex==0;
        void MoveBy(int delta){
            int i=list.SelectedIndex,j=i+delta;
            if(i<0||j<0||j>=visible.Count)return;
            int a=order.IndexOf(visible[i]),b=order.IndexOf(visible[j]);
            (order[a],order[b])=(order[b],order[a]);RefreshList();
        }
        var up=Command(f,"上移",508,180,124,()=>MoveBy(-1));
        var down=Command(f,"下移",508,225,124,()=>MoveBy(1));
        Command(f,"反转集序",508,278,124,()=>{if(Current() is string id){overrides[id]=Desc(id)?"asc":"desc";RefreshList();}});
        var reset=Command(f,"跟随默认",508,323,124,()=>{if(Current() is string id){overrides.Remove(id);RefreshList();}});
        void Buttons(){
            up.Enabled=list.SelectedIndex>0;down.Enabled=list.SelectedIndex>=0&&list.SelectedIndex+1<visible.Count;
            reset.Enabled=Current() is string id&&overrides.ContainsKey(id);
        }
        void RefreshList(){
            string? keep=Current();
            list.BeginUpdate();list.Items.Clear();
            visible=order.Where(id=>scope.SelectedIndex>0||selected.Contains(id)).ToList();
            foreach(string id in visible){
                string label=Desc(id)?"新 → 旧":"旧 → 新";
                list.Items.Add($" {list.Items.Count+1:00}    {label}    {(overrides.ContainsKey(id)?"单独":"默认")}    {DirectStore.All[id].Title}");
            }
            list.EndUpdate();list.SelectedIndex=keep==null?0:Math.Max(0,visible.IndexOf(keep));
            hint.Text=Paused?"下载已暂停，请先在主窗口继续下载。":strategy.SelectedIndex==0?"每部同时下载一集，全部完成后再下载下一轮。":"从上到下逐部下载，每次只下一集。";
        }
        list.SelectedIndexChanged+=(_,_)=>Buttons();
        foreach(var c in new[]{scope,strategy,direction})c.SelectedIndexChanged+=(_,_)=>RefreshList();
        RefreshList();
        var backfill=Put(f,new CheckBox{Text="空闲补位：最新集全部先并发；30秒后仍低于17MiB/s时提前补下一轮，最多8并发",Checked=cfg.Backfill},24,390,608,30);
        Say(f,cfg.Active?$"当前计划剩余 {cfg.Queue.Count} 集。替换或结束计划会保留已添加的任务。":"下载 1080p 中文字幕版，跳过已完成和单独暂停的集数。",24,422,608,30);
        if(cfg.Active)Command(f,"结束计划",24,472,112,()=>{
            if(directPlanning||directWorking){hint.Text="正在添加任务，请稍后重试。";return;}
            cfg.Active=false;cfg.Queue.Clear();DirectPlanStore.Save();status.Text="计划已结束，已添加的任务保留。";f.Close();
        });
        Command(f,"取消",380,472,98,f.Close);
        var start=Command(f,cfg.Active?"替换计划":"开始下载",492,472,140,()=>{
            if(Paused||directWorking||directPlanning||busy||working){hint.Text=Paused?"请先在主窗口继续下载。":"正在处理任务，请稍后重试。";return;}
            cfg.Backfill=backfill.Checked;DirectPlanStore.Save();f.Close();
            _=StartDirectPlan(visible.ToArray(),strategy.SelectedIndex==0?"waves":"sequential",direction.SelectedIndex==0,order,overrides);
        },true);
        if(Paused){start.Enabled=false;hint.Text="下载已暂停，请先在主窗口继续下载。";}
        ScaleDialog(f);if(testing)f.Opacity=0;f.ShowDialog(this);
    }
}
