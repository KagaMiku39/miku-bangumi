partial class Desk {
    internal static void MovePlanRow(List<string> order,List<string> visible,int from,int to){
        var slots=visible.Select(id=>order.IndexOf(id)).ToArray();
        var moved=visible.ToList();
        moved.RemoveAt(from);moved.Insert(to,visible[from]);
        for(int i=0;i<slots.Length;i++)order[slots[i]]=moved[i];
    }
    void PlanDownloads(){
        if(directWorking||directPlanning||busy||working){status.Text="正在处理任务，请稍后再试。";return;}
        DirectPlanStore.EnsureOrder();
        var cfg=DirectPlanStore.Data;
        var order=cfg.ShowOrder.ToList();
        var selected=DirectPlanScope(order,picked);
        if(selected.Count==0){
            status.Text=picked.Count==0?"请先在新番表右键封面追番。":"所选番剧中没有直连追番，无法创建计划。请选择直连番剧或按 Esc 清空选择。";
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
        strategy.Items.AddRange(["多部同时下载","逐部下载"]);strategy.SelectedIndex=cfg.Strategy=="sequential"?1:0;
        var direction=Put(f,new ComboBox{AccessibleName="默认集序",DropDownStyle=ComboBoxStyle.DropDownList},380,64,252,32);
        direction.Items.AddRange(["最新集优先","最早集优先"]);direction.SelectedIndex=cfg.NewestFirst?0:1;
        var hint=Say(f,"",24,101,608,28);
        Say(f,"番剧顺序   ·   拖动调整，自动保存",24,139,460,30,true);
        var list=Put(f,new ListBox{AccessibleName="番剧顺序",IntegralHeight=false,BackColor=soft,ForeColor=ink,BorderStyle=BorderStyle.None,HorizontalScrollbar=true},24,180,468,202);
        var visible=new List<string>();
        string? Current()=>list.SelectedIndex>=0?visible[list.SelectedIndex]:null;
        bool Desc(string id)=>overrides.TryGetValue(id,out var mode)?mode=="desc":direction.SelectedIndex==0;
        void SaveOrder(){
            var prior=cfg.ShowOrder;var dirs=cfg.Directions;
            cfg.ShowOrder=order.ToList();cfg.Directions=new(overrides);
            try{DirectPlanStore.Save();}
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){
                cfg.ShowOrder=prior;cfg.Directions=dirs;
                order=prior.ToList();overrides=new(dirs);
                RefreshList();hint.Text="无法保存顺序，请检查磁盘空间和写入权限。";
            }
        }
        void MoveRow(int i,int j){
            if(i<0||j<0||j>=visible.Count)return;
            list.SelectedIndex=i;
            MovePlanRow(order,visible,i,j);RefreshList();SaveOrder();
        }
        void MoveBy(int delta)=>MoveRow(list.SelectedIndex,list.SelectedIndex+delta);
        const string dragFormat="MikuPlanRow";
        int source=-1;
        Rectangle threshold=Rectangle.Empty;
        list.AllowDrop=true;
        list.MouseDown+=(_,e)=>{
            source=e.Button==MouseButtons.Left?list.IndexFromPoint(e.Location):-1;
            var size=SystemInformation.DragSize;
            threshold=new Rectangle(e.X-size.Width/2,e.Y-size.Height/2,size.Width,size.Height);
        };
        list.MouseUp+=(_,_)=>source=-1;
        list.MouseMove+=(_,e)=>{
            if(source<0||e.Button!=MouseButtons.Left||threshold.Contains(e.Location))return;
            try{list.DoDragDrop(new DataObject(dragFormat,"move"),DragDropEffects.Move);}
            finally{source=-1;}
        };
        int Target(DragEventArgs e){
            if(source<0||e.Data?.GetDataPresent(dragFormat)!=true)return -1;
            var p=list.PointToClient(new Point(e.X,e.Y));
            if(!list.ClientRectangle.Contains(p))return -1;
            int index=list.IndexFromPoint(p);
            return index<0?visible.Count-1:index;
        }
        void Preview(object? sender,DragEventArgs e){
            int target=Target(e);
            e.Effect=target<0?DragDropEffects.None:DragDropEffects.Move;
            if(target<0)return;
            list.SelectedIndex=target;
            int page=Math.Max(1,list.ClientSize.Height/list.ItemHeight);
            if(target==list.TopIndex&&target>0)list.TopIndex--;
            else if(target>=list.TopIndex+page-1&&target<visible.Count-1)list.TopIndex++;
        }
        list.DragEnter+=Preview;list.DragOver+=Preview;
        list.DragDrop+=(_,e)=>MoveRow(source,Target(e));
        var up=Command(f,"上移",508,180,124,()=>MoveBy(-1));
        var down=Command(f,"下移",508,225,124,()=>MoveBy(1));
        Command(f,"切换集序",508,278,124,()=>{if(Current() is string id){overrides[id]=Desc(id)?"asc":"desc";RefreshList();SaveOrder();}});
        var reset=Command(f,"跟随默认",508,323,124,()=>{if(Current() is string id){overrides.Remove(id);RefreshList();SaveOrder();}});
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
            hint.Text=Paused?"下载已暂停，请先在主窗口继续下载。":strategy.SelectedIndex==0?"每轮每部各下一集，按下方顺序加入。":"按列表顺序逐部下载，每次只下一集。";
        }
        list.SelectedIndexChanged+=(_,_)=>Buttons();
        foreach(var c in new[]{scope,strategy,direction})c.SelectedIndexChanged+=(_,_)=>RefreshList();
        RefreshList();
        var backfill=Put(f,new CheckBox{Text="网速有余量时，提前下载下一轮（最多 8 个任务同时下载）",Checked=cfg.Backfill},24,390,608,30);
        void BackfillMode()=>backfill.Enabled=strategy.SelectedIndex==0;
        strategy.SelectedIndexChanged+=(_,_)=>BackfillMode();BackfillMode();
        using var planTip=new ToolTip();
        planTip.SetToolTip(backfill,"不限速时，每轮开始 30 秒后若总速度低于 17 MiB/s，每 10 秒最多补一集。");
        Say(f,cfg.Active?$"当前计划剩余 {cfg.Queue.Count} 集。替换或结束计划会保留已添加的任务。":"下载 1080p 中文字幕版，跳过已完成和单独暂停的集数。",24,422,608,30);
        if(cfg.Active)Command(f,"结束计划",24,472,112,()=>{
            if(directPlanning||directWorking){hint.Text="正在添加任务，请稍后重试。";return;}
            cfg.Active=false;cfg.Queue.Clear();DirectPlanStore.Save();status.Text="计划已结束，已添加的任务保留。";f.Close();
        });
        Command(f,"关闭",380,472,98,f.Close);
        var start=Command(f,cfg.Active?"替换计划":"开始下载",492,472,140,()=>{
            if(Paused||directWorking||directPlanning||busy||working){hint.Text=Paused?"请先在主窗口继续下载。":"正在处理任务，请稍后重试。";return;}
            cfg.Backfill=backfill.Checked;DirectPlanStore.Save();f.Close();
            _=StartDirectPlan(visible.ToArray(),strategy.SelectedIndex==0?"waves":"sequential",direction.SelectedIndex==0,order,overrides);
        },true);
        if(Paused){start.Enabled=false;hint.Text="下载已暂停，请先在主窗口继续下载。";}
        ScaleDialog(f);if(testing)f.Opacity=0;f.ShowDialog(this);
    }
}
