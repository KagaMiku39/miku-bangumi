partial class Desk {
    Form? noticeWindow;
    ListBox? noticeList;
    bool refreshQueued;
    void SyncNoticeSwitch(){
        if(!prefs.DesktopNotices){pendingNotices.Clear();quietUpdate?.Dispose();}
        if(noticeWindow?.Controls.OfType<SwitchBox>().FirstOrDefault() is {} toggle)
            toggle.Checked=prefs.DesktopNotices;
    }
    void RefreshNotices(){
        if(noticeList is not {IsDisposed:false} list)return;
        var current=list.SelectedItem;
        var top=list.TopIndex>=0&&list.TopIndex<list.Items.Count?list.Items[list.TopIndex]:null;
        list.BeginUpdate();
        try{
            list.Items.Clear();
            list.Items.AddRange(history.ToArray());
            int index=history.FindIndex(n=>ReferenceEquals(n,current));
            if(index>=0){
                list.SelectedIndex=index;
                int anchor=history.FindIndex(n=>ReferenceEquals(n,top));
                if(anchor>=0)list.TopIndex=anchor;
            }
            else if(list.Items.Count>0)list.SelectedIndex=0;
        }finally{list.EndUpdate();}
    }
    void Locate(EpisodeNotice item){
        if(quit||IsDisposed||managing||!Enabled)return;
        Display();
        if(currentPage==Page.Downloads){filter=0;search.Clear();Render();}
        else SelectPage(Page.Downloads);
        var job=state.Jobs.Values.FirstOrDefault(j=>j.Hash==item.Hash)??state.Jobs.GetValueOrDefault(item.Key);
        if(job==null&&item.Status.Contains("双语"))job=state.Jobs.GetValueOrDefault(item.Key.Split("-dual")[0]);
        if(job!=null&&jobs.Items[job.Hash] is {} row){
            jobPicked.Clear();jobPicked.Add(row.Name);ApplyJobSelection();
            row.Focused=true;row.EnsureVisible();jobs.Focus();
        }else status.Text="这条动态对应的任务已不在下载列表中";
    }
    void OpenUpdates(){
        if(quit||IsDisposed)return;
        if(noticeWindow is {IsDisposed:false} shown){shown.Activate();return;}
        var f=noticeWindow=Dialog("追番动态",540,458);
        var detail=Say(f,"",20,346,500,52);
        var tooltip=new ToolTip{AutoPopDelay=20000};
        f.Disposed+=(_,_)=>tooltip.Dispose();
        var list=noticeList=Put(f,new ListBox{DrawMode=DrawMode.OwnerDrawFixed,IntegralHeight=false,
            BorderStyle=BorderStyle.None,BackColor=paper,ForeColor=ink,AccessibleName="本次运行的追番动态"},16,8,508,328);
        list.DisplayMember=nameof(EpisodeNotice.Summary);
        var empty=Say(f,"暂无动态，开始下载或同步后可在这里查看",32,132,460,48);
        void Open(){
            if(list.SelectedItem is not EpisodeNotice selected||!Enabled||managing)return;
            f.Close();Locate(selected);
        }
        var jump=Command(f,"定位到下载",368,406,152,Open,true);
        var popups=Put(f,new SwitchBox{Text="桌面通知",Checked=prefs.DesktopNotices},20,402,172,44);
        tooltip.SetToolTip(popups,"仅新集与双语升级成功时静音显示，几秒后自动消失。关闭后仍可查看追番动态");
        popups.CheckedChanged+=(_,_)=>{
            if(popups.Checked==prefs.DesktopNotices)return;
            bool previous=prefs.DesktopNotices;
            prefs.DesktopNotices=popups.Checked;
            try{prefs.Save();}
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){
                prefs.DesktopNotices=previous;
                detail.Text="通知设置保存失败，请检查写入权限。";
            }
            SyncNoticeSwitch();
        };
        void Describe(){
            var item=list.SelectedItem as EpisodeNotice;
            empty.Visible=list.Items.Count==0;empty.BringToFront();
            jump.Enabled=item!=null;
            detail.Text=item==null?"":item.Summary+"\n"+item.Detail;
            tooltip.SetToolTip(detail,detail.Text);
        }
        list.SelectedIndexChanged+=(_,_)=>Describe();
        list.DoubleClick+=(_,_)=>Open();
        list.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Open();}};
        list.DrawItem+=(_,e)=>{
            if(e.Index<0||e.Index>=list.Items.Count||list.Items[e.Index] is not EpisodeNotice item)return;
            var r=e.Bounds;
            int U(int n)=>list.LogicalToDeviceUnits(n);
            using var bg=new SolidBrush(e.State.HasFlag(DrawItemState.Selected)?mint:paper);
            e.Graphics.FillRectangle(bg,r);
            using var line=new Pen(soft);
            e.Graphics.DrawLine(line,r.Left,r.Bottom-1,r.Right,r.Bottom-1);
            void Cell(string text,int x,int y,int width,Color color,bool right=false){
                TextRenderer.DrawText(e.Graphics,text,list.Font,new Rectangle(r.X+x,r.Y+y,Math.Max(1,width),U(24)),color,
                    TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|
                    TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|(right?TextFormatFlags.Right:TextFormatFlags.Left));
            }
            Cell(item.Name,U(10),U(3),r.Width-U(115),ink);
            Cell(item.Episode,r.Width-U(100),U(3),U(90),accent,true);
            Cell(item.Status,U(10),U(27),r.Width-U(88),item.Status.Contains("失败")?DangerB:muted);
            Cell(item.Time.ToString("HH:mm"),r.Width-U(74),U(27),U(64),muted,true);
        };
        f.FormClosed+=(_,_)=>{noticeWindow=null;noticeList=null;};
        ScaleDialog(f);
        f.StartPosition=FormStartPosition.CenterScreen;
        f.Shown+=(_,_)=>{list.ItemHeight=list.LogicalToDeviceUnits(54);RefreshNotices();Describe();};
        f.Show(this);
    }
}
