partial class Desk {
    // Native list selection draws the old and new rows synchronously. Keep
    // native hit testing/keyboard/scrolling but present a single buffered frame.
    sealed class OrderList:ListBox {
        public OrderList(){
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        }
        protected override void OnDrawItem(DrawItemEventArgs e){} // skip unbuffered native callbacks
        protected override void OnPaint(PaintEventArgs e){
            e.Graphics.Clear(BackColor);
            for(int i=Math.Max(0,TopIndex);i<Items.Count;i++){
                var r=GetItemRectangle(i);
                if(r.Top>=Height)break;
                if(!r.IntersectsWith(e.ClipRectangle))continue;
                base.OnDrawItem(new DrawItemEventArgs(e.Graphics,Font,r,i,i==SelectedIndex?DrawItemState.Selected:DrawItemState.None,ForeColor,BackColor));
            }
        }
        protected override void OnSelectedIndexChanged(EventArgs e){base.OnSelectedIndexChanged(e);Invalidate();}
        protected override void WndProc(ref Message m){
            base.WndProc(ref m);
            if(m.Msg is 0x115 or 0x20A or 0x197)Invalidate();
        }
    }
    sealed class PlanLabel(Func<string> caption){
        public override string ToString()=>caption();
    }
    internal static void MovePlanRow(List<string> order,List<string> visible,int from,int to){
        var slots=visible.Select(id=>order.IndexOf(id)).ToArray();
        var moved=visible.ToList();
        moved.RemoveAt(from);moved.Insert(to,visible[from]);
        for(int i=0;i<slots.Length;i++)order[slots[i]]=moved[i];
    }
    void QueueOptions(Form dialog,int x,int y){
        var restore=Command(dialog,"恢复自动顺序",x,y,138,()=>{
            dialog.Close();_=ChangePriority(null,null);
        });
        restore.Enabled=state.AutomaticOrder.Count>0&&!Paused;
        Tip(restore,Paused?"请先继续下载":"还原首次拖动前的任务顺序");
        dialog.Disposed+=(_,_)=>tips.SetToolTip(restore,null);
    }
    void PlanDownloads(){
        if(directWorking||directPlanning||busy||working){status.Text="正在处理任务，请稍后再试。";return;}
        DirectPlanStore.EnsureOrder();
        var cfg=DirectPlanStore.Data;
        var order=cfg.ShowOrder.ToList();
        var scopeIds=library?picked:MarkedJobs().Select(j=>IdOf(j.Key)).ToHashSet();
        var selected=DirectPlanScope(order,scopeIds);
        if(selected.Count==0&&library&&picked.Count>0){
            var queued=picked.Where(JobBackedOrderable).OrderBy(JobBackedTitle).ToArray();
            if(queued.Length>0){PlanJobQueue(queued);return;}
        }
        if(selected.Count==0&&!library){
            using var options=Dialog("下载选项",398,130);
            Say(options,Paused?"请先继续下载，再恢复队列顺序。":"暂无可用追番。",22,10,354,36);
            QueueOptions(options,22,68);
            Command(options,"下载设置",246,68,130,()=>{options.Close();ConfigureMode();},true);
            ScaleDialog(options);if(testing)options.Opacity=0;options.ShowDialog(this);return;
        }
        if(selected.Count==0){
            status.Text=picked.Count==0?"请先在新番表右键封面追番。":"所选番剧没有可安排的下载任务。请选择已追番或已有下载的番剧，或按 Esc 清空选择。";
            return;
        }
        var overrides=new Dictionary<string,string>(cfg.Directions);
        using var f=Dialog("下载计划",656,498);
        Say(f,"下载范围",24,18,90,30,true);
        string[] choices=scopeIds.Count==0?[$"全部 {order.Count} 部"]:
            selected.Count==order.Count?[$"已选 {selected.Count} 部"]:[$"已选 {selected.Count} 部",$"全部 {order.Count} 部"];
        var scope=Put(f,new ChoiceBar("下载范围",0,choices),122,16,292,35);
        Say(f,scopeIds.Count>selected.Count?$"另有 {scopeIds.Count-selected.Count} 部未追番":"",422,18,210,30);
        Say(f,"下载方式",24,62,90,30,true);
        var strategy=Put(f,new ChoiceBar("下载方式",cfg.Strategy=="sequential"?1:0,"并行","逐部"),122,60,292,35);
        const string newest="最新优先",earliest="最早优先";
        Say(f,"默认集序",24,106,90,30,true);
        var direction=Put(f,new ChoiceBar("默认集序",cfg.NewestFirst?0:1,newest,earliest),122,104,292,35);
        var hint=Say(f,"",133,149,499,30);
        Say(f,"番剧顺序",24,149,104,30,true);
        var list=Put(f,new OrderList{AccessibleName="番剧顺序",IntegralHeight=false,BackColor=paper,ForeColor=ink,BorderStyle=BorderStyle.None,DrawMode=DrawMode.OwnerDrawFixed},24,185,468,202);
        var visible=new List<string>();
        int source=-1,destination=-1;
        int U(int n)=>list.LogicalToDeviceUnits(n);
        Rectangle OrderChip(Rectangle row)=>new(row.Right-U(120),row.Top+(row.Height-U(26))/2,U(79),U(26));
        var thumbnails=new Dictionary<string,Bitmap>();
        f.Disposed+=(_,_)=>{foreach(var image in thumbnails.Values)image.Dispose();};
        list.DrawItem+=(_,e)=>{
            if(e.Index<0||e.Index>=visible.Count)return;
            int row=e.Index;
            bool dragging=source>=0&&destination>=0;
            // Preview exactly how the other rows will shift before committing.
            int index=!dragging?row:row==destination?source:
                source<destination&&row>=source&&row<destination?row+1:
                source>destination&&row>destination&&row<=source?row-1:row;
            if(index<0||index>=visible.Count)return;
            string id=visible[index];
            var r=e.Bounds;
            var g=e.Graphics;
            bool active=dragging?row==destination:e.State.HasFlag(DrawItemState.Selected);
            using var background=new SolidBrush(paper);
            g.FillRectangle(background,r);
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int y=r.Top+r.Height/2,x=U(16);
            using var link=new Pen(Glass.Mix(accent,paper,.58f),U(2));
            g.DrawLine(link,x,row==0?y:r.Top,x,row==visible.Count-1?y:r.Bottom);
            using var circle=new SolidBrush(active?aqua:mint);
            g.FillEllipse(circle,x-U(12),y-U(12),U(24),U(24));
            const TextFormatFlags flags=TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g,(row+1).ToString(),small,new Rectangle(0,r.Top,U(32),r.Height),active?Color.White:accent,flags|TextFormatFlags.HorizontalCenter);
            var box=new Rectangle(U(37),r.Top+U(2),r.Width-U(40),r.Height-U(4));
            Color fill=active?mint:soft;
            Glass.Pane(g,box,U(9),fill,fill,active?accent:fill);
            int left=box.Left+U(12);
            if(covers.GetValueOrDefault(id) is {} cover){
                if(!thumbnails.TryGetValue(id,out var thumbnail)||thumbnail.Width!=U(21)){
                    thumbnail?.Dispose();
                    thumbnail=new Bitmap(cover,U(21),U(28));
                    thumbnails[id]=thumbnail;
                }
                g.DrawImageUnscaled(thumbnail,left,y-U(14));
                left+=U(29);
            }
            string title=DirectStore.All.GetValueOrDefault(id)?.Title??id;
            TextRenderer.DrawText(g,title,list.Font,new Rectangle(left,r.Top,OrderChip(r).Left-left-U(5),r.Height),active?accent:ink,flags);
            var chip=OrderChip(r);
            bool custom=overrides.ContainsKey(id);
            Glass.Pane(g,chip,U(7),custom?aqua:paper,custom?aqua:paper,fill);
            TextRenderer.DrawText(g,Desc(id)?newest:earliest,small,chip,custom?Color.White:muted,flags|TextFormatFlags.HorizontalCenter);
            Glass.Glyph(g,"\uE700",box.Right-U(18),y,U(14),muted);
        };
        f.Load+=(_,_)=>{
            foreach(var group in f.Controls.OfType<ChoiceBar>())group.Arrange();
            list.ItemHeight=list.LogicalToDeviceUnits(40);
        };

        string? Current()=>list.SelectedIndex>=0?visible[list.SelectedIndex]:null;
        bool Desc(string id)=>overrides.TryGetValue(id,out var mode)?mode=="desc":direction.SelectedIndex==0;
        using var saveDelay=new System.Windows.Forms.Timer{Interval=320};
        void SaveOrder(){saveDelay.Stop();saveDelay.Start();}
        void FlushOrder(){
            if(!saveDelay.Enabled)return;
            saveDelay.Stop();
            var prior=cfg.ShowOrder;var dirs=cfg.Directions;
            cfg.ShowOrder=order.ToList();cfg.Directions=new(overrides);
            try{DirectPlanStore.Save();}
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){
                cfg.ShowOrder=prior;cfg.Directions=dirs;
                order=prior.ToList();overrides=new(dirs);
                RefreshList();hint.Text="无法保存顺序，请检查磁盘空间和写入权限。";
            }
        }
        saveDelay.Tick+=(_,_)=>FlushOrder();
        f.FormClosing+=(_,_)=>FlushOrder();
        string LabelFor(int i){
            string id=visible[i];
            return $" {i+1:00}    {(Desc(id)?newest:earliest)}  {(overrides.ContainsKey(id)?"*":" ")}  {DirectStore.All.GetValueOrDefault(id)?.Title??id}";
        }
        SoftButton up=null!,down=null!,reset=null!;
        void UpdateRows(int from,int to){
            int first=Math.Min(from,to),last=Math.Max(from,to);
            // Labels follow the model. Keep native list handles and scroll offsets stable.
            list.SelectedIndex=to;
            list.Invalidate(Rectangle.Union(list.GetItemRectangle(first),list.GetItemRectangle(last)));
            Buttons();
        }
        void EditDirection(string id,string? value){
            if(value==null)overrides.Remove(id);else overrides[id]=value;
            int index=visible.IndexOf(id);
            if(index>=0)UpdateRows(index,index);
            SaveOrder();
        }
        void MoveRow(int i,int j){
            if(i<0||j<0||i>=visible.Count||j>=visible.Count||i==j)return;
            MovePlanRow(order,visible,i,j);
            var moved=visible[i];visible.RemoveAt(i);visible.Insert(j,moved);
            UpdateRows(i,j);SaveOrder();
        }
        void MoveBy(int delta)=>MoveRow(list.SelectedIndex,list.SelectedIndex+delta);
        const string dragFormat="MikuPlanRow";
        Rectangle threshold=Rectangle.Empty;
        list.AllowDrop=true;
        list.MouseDown+=(_,e)=>{
            source=e.Button==MouseButtons.Left?list.IndexFromPoint(e.Location):-1;
            if(source>=0&&OrderChip(list.GetItemRectangle(source)).Contains(e.Location)){
                var id=visible[source];list.SelectedIndex=source;source=-1;
                EditDirection(id,Desc(id)?"asc":"desc");return;
            }
            var size=SystemInformation.DragSize;
            threshold=new Rectangle(e.X-size.Width/2,e.Y-size.Height/2,size.Width,size.Height);
        };
        list.MouseUp+=(_,_)=>source=-1;
        list.MouseMove+=(_,e)=>{
            if(source<0||e.Button!=MouseButtons.Left||threshold.Contains(e.Location))return;
            try{list.DoDragDrop(new DataObject(dragFormat,"move"),DragDropEffects.Move);}
            finally{source=destination=-1;list.Invalidate();}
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
            if(destination==target)return;
            destination=target;list.Invalidate();
            if(target<0)return;
            list.SelectedIndex=target;
            int page=Math.Max(1,list.ClientSize.Height/list.ItemHeight);
            if(target==list.TopIndex&&target>0)list.TopIndex--;
            else if(target>=list.TopIndex+page-1&&target<visible.Count-1)list.TopIndex++;
        }
        list.DragEnter+=Preview;list.DragOver+=Preview;
        list.DragLeave+=(_,_)=>{destination=-1;list.Invalidate();};
        list.DragDrop+=(_,e)=>{
            int from=source,to=Target(e);source=destination=-1;
            MoveRow(from,to);list.Invalidate();
        };
        up=Command(f,"上移",508,185,124,()=>MoveBy(-1));
        down=Command(f,"下移",508,230,124,()=>MoveBy(1));
        Command(f,"切换集序",508,283,124,()=>{if(Current() is string id){EditDirection(id,Desc(id)?"asc":"desc");}});
        reset=Command(f,"跟随默认",508,328,124,()=>{if(Current() is string id){EditDirection(id,null);}});
        up.Symbol="\uE74A";down.Symbol="\uE74B";reset.Symbol="\uE72C";
        void Buttons(){
            up.Enabled=list.SelectedIndex>0;down.Enabled=list.SelectedIndex>=0&&list.SelectedIndex+1<visible.Count;
            reset.Enabled=Current() is string id&&overrides.ContainsKey(id);
        }
        void RefreshList(){
            string? keep=Current();
            list.BeginUpdate();list.Items.Clear();
            visible=order.Where(id=>scope.SelectedIndex>0||selected.Contains(id)).ToList();
            for(int i=0;i<visible.Count;i++){int row=i;list.Items.Add(new PlanLabel(()=>row<visible.Count?LabelFor(row):""));}
            list.EndUpdate();list.SelectedIndex=keep==null?0:Math.Max(0,visible.IndexOf(keep));
            hint.Text=PausedQueue?"已暂停":"";
        }
        list.SelectedIndexChanged+=(_,_)=>Buttons();
        scope.SelectedIndexChanged+=(_,_)=>RefreshList();
        direction.SelectedIndexChanged+=(_,_)=>list.Invalidate();
        scope.Primary(strong,["\uE73A","\uE8A9"]);
        RefreshList();
        var backfill=Put(f,new SwitchBox{Text="空闲补位（最多 8 项）",Checked=cfg.Backfill},24,396,345,30);
        void BackfillMode()=>backfill.Enabled=strategy.SelectedIndex==0;
        strategy.SelectedIndexChanged+=(_,_)=>BackfillMode();BackfillMode();
        using var planTip=new ToolTip();
        planTip.SetToolTip(backfill,"不限速时，每轮开始 30 秒后若总速度低于 17 MiB/s，每 10 秒最多补一集。");
        planTip.SetToolTip(list,"拖动排序，点集序切换优先级。");
        foreach(Control button in strategy.Controls)planTip.SetToolTip(button,button.Text=="并行"?"每轮每部下载一集":"按顺序逐部下载");
        if(cfg.Active)Say(f,$"剩余 {cfg.Queue.Count} 集",508,396,124,30);
        if(cfg.Active)Command(f,"结束计划",24,442,112,()=>{
            if(directPlanning||directWorking){hint.Text="正在添加任务，请稍后重试。";return;}
            cfg.Active=false;cfg.Queue.Clear();DirectPlanStore.Save();status.Text="计划已结束，已添加的任务保留。";f.Close();
        });
        QueueOptions(f,cfg.Active?146:24,442);
        Command(f,"下载设置",cfg.Active?292:171,442,99,()=>Settings(SettingsPage.Downloads,f));
        Command(f,"关闭",397,442,85,f.Close);
        var start=Command(f,cfg.Active?"替换计划":"开始下载",492,442,140,()=>{
            if(PausedQueue||directWorking||directPlanning||busy||working){hint.Text=Paused?"请先继续下载。":"正在处理任务，请稍后重试。";return;}
            FlushOrder();
            cfg.Backfill=backfill.Checked;DirectPlanStore.Save();f.Close();
            _=StartDirectPlan(visible.ToArray(),strategy.SelectedIndex==0?"waves":"sequential",direction.SelectedIndex==0,order,overrides);
        },true);
        if(PausedQueue){start.Enabled=false;hint.Text="已暂停";}
        ScaleDialog(f);if(testing)f.Opacity=0;f.ShowDialog(this);
    }
}
