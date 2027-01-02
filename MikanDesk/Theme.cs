using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

sealed class QueueList:ListView{
    // Keep native keyboard selection. Pointer selection is committed once, on
    // release, so the native control never collapses and reselects the rows.
    internal Action<ListViewItem?>? Pick;
    internal Action<ListViewItem>? Play;
    internal Func<ListViewItem,bool>? CanDragRow;
    ListViewItem? pressedRow,lastClick;
    Rectangle dragBox;
    bool tracking;
    ListViewItem? RowAt(Point p){
        if(!ClientRectangle.Contains(p))return null;
        // Native hit testing can report empty space past the last subitem
        // during DPI changes. The first column has the same row geometry.
        return GetItemAt(p.X,p.Y)??GetItemAt(2,p.Y);
    }
    ListViewItem? contextRow;
    void ShowRowMenu(ListViewItem row,Point location){
        Focus();
        if(!row.Selected){SelectedItems.Clear();row.Selected=true;}
        row.Focused=true;
        ContextMenuStrip?.Show(this,location);
    }
    internal void ShowKeyboardMenu(){
        if((FocusedItem??SelectedItems.Cast<ListViewItem>().FirstOrDefault()) is {} row){
            row.EnsureVisible();
            ShowRowMenu(row,new Point(LogicalToDeviceUnits(12),row.Bounds.Bottom));
        }
    }
    protected override void WndProc(ref Message m){
        if(Pick!=null&&ContextMenuStrip!=null){
            if(m.Msg is 0x204 or 0x205 or 0x206){ // right down, up, double-click
                var pt=new Point(unchecked((short)m.LParam.ToInt64()),unchecked((short)(m.LParam.ToInt64()>>16)));
                if(m.Msg!=0x205){
                    lastClick=null;tracking=false;contextRow=RowAt(pt);Capture=true;
                }else{
                    var target=contextRow;Capture=false;
                    if(target!=null&&RowAt(pt)==target)ShowRowMenu(target,pt);
                }
                return;
            }
            if(m.Msg==0x7B){ // WM_CONTEXTMENU, including the keyboard menu key
                if(m.LParam==-1)ShowKeyboardMenu();
                return;
            }
        }
        const int Down=0x201,Up=0x202,Double=0x203,Move=0x200;
        if(m.Msg is Down or Up or Double or Move && Pick!=null){
            var pt=new Point(unchecked((short)m.LParam.ToInt64()),unchecked((short)(m.LParam.ToInt64()>>16)));
            if(m.Msg==Down){
                Focus();pressedRow=RowAt(pt);tracking=true;Capture=true;
                int threshold=LogicalToDeviceUnits(8);
                var size=new Size(Math.Max(SystemInformation.DragSize.Width,2*threshold),Math.Max(SystemInformation.DragSize.Height,2*threshold));
                dragBox=new Rectangle(pt.X-size.Width/2,pt.Y-size.Height/2,size.Width,size.Height);
                if(pressedRow!=null)pressedRow.Focused=true;
                return;
            }
            if(m.Msg==Double){
                tracking=false;Capture=false;
                if(RowAt(pt) is {} row){
                    if(row!=lastClick||Play==null)Pick(row);
                    else Play(row);
                }
                lastClick=null;
                return;
            }
            if(tracking&&m.Msg==Move){
                if(!dragBox.Contains(pt)&&pressedRow is {} drag&&drag.ListView==this&&CanDragRow?.Invoke(drag)==true){
                    tracking=false;Capture=false;lastClick=null;
                    OnItemDrag(new ItemDragEventArgs(MouseButtons.Left,drag));
                }
                return;
            }
            if(tracking&&m.Msg==Up){
                var row=pressedRow;tracking=false;Capture=false;
                lastClick=null;
                if(ClientRectangle.Contains(pt)&&RowAt(pt)==row){lastClick=row;Pick(row);}
                return;
            }
        }
        base.WndProc(ref m);
    }
    protected override void OnMouseCaptureChanged(EventArgs e){
        if(!Capture){tracking=false;pressedRow=null;contextRow=null;}
        base.OnMouseCaptureChanged(e);
    }
    bool scrollVisible;
    protected override void OnClientSizeChanged(EventArgs e){
        base.OnClientSizeChanged(e);
        bool visible=ClientSize.Width<Width;
        if(!IsHandleCreated||scrollVisible==visible)return;
        scrollVisible=visible;
        if(Desk.Night)Glass.ApplyScrollTheme(this);
    }
    public QueueList(){DoubleBuffered=true;OwnerDraw=true;BorderStyle=BorderStyle.None;}
}
partial class Desk {
    internal static bool Night {get;private set;}
    // 初音未来配色：绿色主调、淡粉点缀。白天是带一点绿的浅底，夜间是近黑。
    static readonly Color[] day=[Color.FromArgb(24,46,44), Color.FromArgb(84,110,106), Color.FromArgb(10,122,110),
        Color.FromArgb(212,244,240),Color.FromArgb(247,251,250),Color.FromArgb(8,112,102),
        Color.FromArgb(186,52,96),Color.FromArgb(255,236,244),Color.FromArgb(230,243,241)];
    // 夜间是「亮黑」：页面接近纯黑，层级靠更亮的一档区分，文字与强调色
    // 都取高亮值。灰底配灰字是之前「灰得一塌糊涂」的来源。
    static readonly Color[] night=[Color.FromArgb(245,248,247),Color.FromArgb(172,186,184),Color.FromArgb(22,152,138),
        Color.FromArgb(12,40,38),Color.FromArgb(9,10,11),Color.FromArgb(72,224,204),
        Color.FromArgb(255,150,190),Color.FromArgb(48,24,34),Color.FromArgb(24,27,28)];
    static Color[] Palette=>Night?night:day;
    internal static Color ink=>Palette[0];
    internal static Color muted=>Palette[1];
    static Color aqua=>Palette[2];
    internal static Color mint=>Palette[3];
    internal static Color paper=>Palette[4];
    internal static Color accent=>Palette[5];
    static Color pink=>Palette[6];
    static Color rose=>Palette[7];
    internal static Color soft=>Palette[8];
    // 绿色主按钮。带字的主按钮用这对亮色配深墨绿文字；进度条用深一档的
    // 那一对，才能在浅底上留住 3:1 的对比。
    internal static Color BrandA=>Night?Color.FromArgb(38,196,172):Color.FromArgb(34,162,146);
    internal static Color BrandB=>Night?Color.FromArgb(72,224,204):Color.FromArgb(50,182,166);
    internal static Color BrandInk=>Color.FromArgb(6,30,30);
    // 危险操作用的红。压在上面的白字在日间 5.1:1、夜间 4.6:1。
    internal static Color DangerA=>Night?Color.FromArgb(200,72,88):Color.FromArgb(198,58,74);
    internal static Color DangerB=>Night?Color.FromArgb(178,58,74):Color.FromArgb(176,44,60);
    internal static Color DangerInk=>Color.FromArgb(70,14,24);
    internal static Color BarA=>Night?Color.FromArgb(38,196,172):Color.FromArgb(10,122,110);
    internal static Color BarB=>Night?Color.FromArgb(72,224,204):Color.FromArgb(16,142,128);
    internal static Color GlowA=>Night?Color.FromArgb(110,236,224):Color.FromArgb(110,214,200);
    internal static Color GlowB=>Night?Color.FromArgb(150,246,238):Color.FromArgb(146,230,218);
    SoftButton appearance=null!;
    [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr window,int message,IntPtr wParam,IntPtr lParam);
    [DllImport("user32.dll")]static extern bool RedrawWindow(IntPtr window,IntPtr update,IntPtr clip,uint flags);
    [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr window,int command);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr window);
    const uint RdwInvalidate=0x0001,RdwAllChildren=0x0080,RdwUpdateNow=0x0100,RdwFrame=0x0400;
    const int WmSetRedraw=0x000B,SwHide=0;
    // Hold or release the repaint for a whole control tree. Remapping every
    // control invalidates each one on its own, and re-theming a scrollable
    // control repaints it at once, so the compositor shows half-themed frames
    // while the switch is still running.
    //
    // A window that is not on screen must not be touched at all. WM_SETREDRAW
    // with a non-zero wParam shows the window again, so holding and releasing
    // a hidden control brings it back while its Visible property still says
    // false, and the next repaint paints the old page over the current one.
    static void SetRedraw(Control root,bool on){
        if(!root.Visible)return;
        if(root.IsHandleCreated)SendMessage(root.Handle,WmSetRedraw,on?1:0,IntPtr.Zero);
        foreach(Control child in root.Controls)SetRedraw(child,on);
    }
    // A control hidden while its repaint was held never got its
    // ShowWindow(SW_HIDE), and releasing the repaint shows it again.
    static void HideOrphans(Control root){
        foreach(Control child in root.Controls){
            if(!child.Visible&&child.IsHandleCreated&&IsWindowVisible(child.Handle))ShowWindow(child.Handle,SwHide);
            HideOrphans(child);
        }
    }
    // Windows still on screen although Visible says they are hidden.
    internal static int OrphanCount(Control root){
        int count=0;
        foreach(Control child in root.Controls){
            if(!child.Visible&&child.IsHandleCreated&&IsWindowVisible(child.Handle))count++;
            count+=OrphanCount(child);
        }
        return count;
    }
    internal void SetTheme(bool dark,bool persist=false){
        if(Night!=dark){
            var transition=persist?ThemeFade.Cover(this,ball):null;
            var old=Palette;
            Night=dark;
            Color Remap(Color c){var i=Array.IndexOf(old,c);return i<0?c:Palette[i];}
            void Apply(Control c){
                var fg=Remap(c.ForeColor);var bg=Remap(c.BackColor);
                if(bg.A==255&&bg!=c.BackColor)c.BackColor=bg;
                if(fg!=c.ForeColor)c.ForeColor=fg;
                if(c.HasChildren)foreach(Control child in c.Controls)Apply(child);
            }
            SetRedraw(this,false);
            try{
                SuspendLayout();
                try{
                    Apply(this);
                    // ListView rows are not children. Keep the existing order,
                    // selection and scroll position while updating their ink.
                    foreach(ListViewItem row in jobs.Items){
                        var color=Remap(row.ForeColor);
                        if(color!=row.ForeColor)row.ForeColor=color;
                    }
                }finally{ResumeLayout(true);}
                calendarGrid.RefreshTiles();
                // Both search fields repaint their inner text box from the
                // palette. The theme switch only remaps colours that are
                // already in the palette, and a text box sits on pure white in
                // the day theme, so it would keep that white at night.
                (calendarQuery.Parent as SearchField)?.Align();
                FinishTheme();
                if(IsHandleCreated)Glass.Material(this);
                if(transition==null)ball?.RefreshTheme();
            }finally{
                SetRedraw(this,true);
                HideOrphans(this);
                // Re-enabling redraw only lets the pending invalidations paint.
                // Left to itself the window repaints control by control and the
                // switch is seen as a flicker, so repaint it once, now.
                if(IsHandleCreated)RedrawWindow(Handle,IntPtr.Zero,IntPtr.Zero,RdwInvalidate|RdwAllChildren|RdwUpdateNow|RdwFrame);
                transition?.Reveal();
            }
        }else FinishTheme();
        // Keep durable preference I/O outside the redraw hold. The synchronous
        // RedrawWindow above has already committed the whole client area.
        if(persist){prefs.Dark=Night;prefs.Save();}
    }
    void FinishTheme(){
        appearance.Symbol=Night?"\uE706":"\uE708";
        appearance.AccessibleName=Night?"切换浅色":"切换深色";
        (search.Parent as SearchField)?.Align();
    }
    readonly Activity activity=new();
    ModeConfig config=ModeConfig.Load();
    Profile? applied;
    DateTime checkAgain;
    bool applying;
    readonly List<SoftButton> modes=new(),filters=new();
    readonly Font strong=new("Microsoft YaHei UI",10,FontStyle.Bold),small=new("Microsoft YaHei UI",9);
    readonly Label activityLabel=new(),speed=new(),modeName=new(),modeHint=new(),summary=new(),counts=new();
    readonly TextBox search=new(){BorderStyle=BorderStyle.FixedSingle,PlaceholderText="搜索番名或字幕组"};
    readonly RoundedPicture art=new();
    readonly ImageList heights=new(){ColorDepth=ColorDepth.Depth32Bit};
    int filter;
    [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
    static Icon GetIcon(Image picture){
        using var iconImage=new Bitmap(picture,new Size(64,64));
        var handle=iconImage.GetHicon();
        try{using var borrowed=Icon.FromHandle(handle);return (Icon)borrowed.Clone();}
        finally{DestroyIcon(handle);}
    }
    Label Caption(Label c,string text,int x,int y,int w,int h,Color fg,float size=10,bool bold=false){
        c.Text=text;c.BackColor=Color.Transparent;c.UseMnemonic=false;c.ForeColor=fg;c.TextAlign=ContentAlignment.MiddleLeft;
        c.Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular);
        Place(c,x,y,w,h);return c;
    }
    static Bitmap LogoBitmap(Icon icon){
        var pic=new Bitmap(80,80,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g=Graphics.FromImage(pic);
        g.DrawIcon(icon,new Rectangle(0,0,80,80));
        return pic;
    }
    void Side(){
        Caption(new(),"米库追番",63,15,116,40,ink,14,true);
        appearance=Btn("",127,603,49,()=>SetTheme(!Night,true));
        appearance.Height=35;appearance.Quiet=true;
        art.Image=Image.FromFile("miku.jpg");Place(art,38,221,116,116);
        static Icon? Embedded(string resource,int px){
            using var source=typeof(Desk).Assembly.GetManifestResourceStream(resource);
            if(source==null)return null;
            using var icon=new Icon(source,px,px);
            return (Icon)icon.Clone();
        }
        var appIcon=Embedded("Miku.App.ico",96)??GetIcon(art.Image);
        Icon=appIcon;
        tray.Icon=Embedded("Miku.App.ico",32)??appIcon;
        var logo=new RoundedPicture{Image=LogoBitmap(appIcon)};
        Place(logo,18,16,38,38);
        logo.Disposed+=(_,_)=>logo.Image?.Dispose();
        Caption(activityLabel,"",17,352,168,25,muted,9);
        Caption(speed,"—",17,377,168,42,accent,16,true);
        Caption(counts,"",18,419,160,29,muted,9);
        string[] names=["自动","限速","全速"];
        for(int i=0;i<3;i++){
            int n=i;
            modes.Add(Btn(names[i],14+56*i,457,53,()=>Change(config with{Choice=(Choice)n})));
            modes[i].Font=small;modes[i].Quiet=true;
            modes[i].AccessibleName="速度档位 · "+names[i];
        }
        var help=Btn("帮助",15,603,49,()=>Open(Path.GetFullPath("使用说明.txt")),icon:"\uE897");
        var log=Btn("记录",71,603,49,()=>{if(!File.Exists("同步记录.txt"))Sync.Note("暂无记录");Open(Path.GetFullPath("同步记录.txt"));},icon:"\uE81C");
        help.Font=log.Font=small;help.Quiet=log.Quiet=true;help.Symbol=log.Symbol="";
        StyleModes();
    }
    void StyleModes(){
        for(int i=0;i<modes.Count;i++){
            bool on=(int)config.Choice==i;
            modes[i].BackColor=on?aqua:soft;modes[i].ForeColor=on?Color.White:ink;
        }
    }
    void Change(ModeConfig changed){
        ResetSwitchWatch();
        dynamicSlots.Reset();extraSlots=0;slowCredit.Clear();nextTune=0;starvedSince=-1;
        config=changed;config.Save();StyleModes();checkAgain=DateTime.MinValue;
        _=Adjust();
    }
    readonly Dictionary<string,SlowCredit> slowCredit=new();
    readonly AdaptiveSlots dynamicSlots=new();
    int extraSlots;
    long nextTune,starvedSince=-1;
    readonly IdleUpload idleUpload=new();
    bool newSample,limitingDownload;
    int uploadCap=IdleUpload.Base;
    // The upload trial belongs to this running helper. Never leave qB with
    // the temporary 320 KiB/s ceiling after the helper exits.
    void RestoreUploadOnExit(){
        try{
            if(applied is {Down:0} profile&&(profile.Up==IdleUpload.Trial||config.Adaptive&&profile.Jobs!=config.FastJobs)&&Downloader.Running()){
                var restore=profile with{Up=IdleUpload.Base,Jobs=config.Adaptive?config.FastJobs:profile.Jobs};
                Task.Run(()=>client.SetProfile(restore)).Wait(TimeSpan.FromSeconds(4));
            }
        }catch{}finally{idleUpload.Reset();uploadCap=IdleUpload.Base;}
    }
    void Tune(){
        newSample=true;
        long now=Environment.TickCount64;
        if(config.Adaptive){
            if(Paused||applied?.Down!=0)dynamicSlots.Reset();
            else dynamicSlots.Observe(tasks.Values,config.FastJobs,now);
            return;
        }
        if(Paused||applied?.Down!=0||config.FastJobs!=12){
            starvedSince=-1;extraSlots=0;slowCredit.Clear();nextTune=0;return;
        }
        if(tasks.Count==0){starvedSince=-1;extraSlots=0;slowCredit.Clear();nextTune=0;return;}
        SlotPolicy.Observe(slowCredit,tasks.Values,now);
        // Low-speed time is sticky: a brief speed burst only drains credit slowly.
        // A newly promoted download can empty the queue; active-count headroom
        // keeps its extra slot while the original slow tasks are still stalled.
        int wanted=Math.Max(SlotPolicy.DesiredSlots(slowCredit,tasks.Values),SlotPolicy.Starved(tasks.Values,ref starvedSince,now));
        if(now<nextTune||wanted==extraSlots)return;
        extraSlots=wanted;nextTune=now+120000;
    }
    // Apply the user's profile before the first foreground submission instead
    // of letting a cold qB session start on its bootstrap limits until the timer.
    async Task ConnectForQueue(){
        await client.Connect();
        if(!testing&&(applied==null||DateTime.UtcNow>=checkAgain))await Adjust();
    }
    async Task Adjust(){
        if(applying||prefs.StrictPause)return;
        applying=true;
        try{
            double idle=activity.IdleSeconds;
            bool playback=(config.Choice==Choice.Auto||config.IdleBoost&&config.Choice==Choice.Fast&&!Paused)
                &&idle>=Math.Max(0,config.IdleMinutes*60-60)&&activity.Playback();
            bool fast=config.Fast(idle,playback);
            var target=config.Get(fast);
            limitingDownload=target.Down!=0;
            if(limitingDownload)ResetSwitchWatch();
            if(config.Adaptive){
                if(!fast||Paused)dynamicSlots.Reset();
                else target=target with{Jobs=dynamicSlots.Limit(config.FastJobs)};
            }else if(!Paused&&fast&&config.FastJobs==12)target=target with{Jobs=12+extraSlots};
            bool trial=config.IdleBoost&&fast&&!Paused&&!playback&&idle>=config.IdleMinutes*60
                &&tasks.Values.Any(t=>t.state=="queuedDL");
            if(!trial){idleUpload.Reset();uploadCap=IdleUpload.Base;}
            else if(newSample){
                var active=tasks.Values.Where(SlotPolicy.Active).ToArray();
                uploadCap=idleUpload.Observe(active.Length>=2,Environment.TickCount64,
                    active.Sum(t=>t.dlspeed),active.Sum(t=>t.upspeed));
            }
            newSample=false;
            if(trial)target=target with{Up=uploadCap};
            string title=fast?"全速下载":playback?"播放保护":"限速下载";
            if(target!=applied||DateTime.UtcNow>=checkAgain){
                if(!Downloader.Running()){modeName.Text="暂无下载";applied=null;modeHint.Text="";return;}
                var requested=config;
                await client.SetProfile(target);
                applied=target;checkAgain=DateTime.UtcNow.AddSeconds(45);
                if(requested!=config){checkAgain=DateTime.MinValue;return;}
            }
            modeName.Text=fast&&config.Adaptive?$"动态并发 · {target.Jobs} / {config.FastJobs} 集":fast?$"不限速  ·  同时下 {target.Jobs} 集":$"{target.Down/1048576d:0.###} MiB/s  ·  同时下 {target.Jobs} 集";
            modeHint.Text=!StableLink?(link.State.Internet==true?"切网后重新检查":link.State.Label):
                link.State.Label=="计量网络"?"计量网络 · 可限速":
                target.Up==IdleUpload.Trial?"空闲提速 · 上传 320 KiB/s":
                config.Choice==Choice.Auto?(playback?"播放保护":fast?"空闲中":$"空闲 {config.IdleMinutes} 分钟后加速"):"";
            tray.Text="米库追番 · "+title;
        }catch(Exception ex){
            modeName.Text="带宽设置重试中";modeHint.Text=Sync.Explain(ex);
            checkAgain=DateTime.MinValue;
        }finally{applying=false;}
    }
    void Tabs(){
        string[] names=["全部","下载中","排队中","已完成"];
        for(int i=0;i<4;i++){
            int n=i;var b=Btn(names[i],213+82*i,75,76,()=>{filter=n;Render();if(!library&&jobs.Items.Count>0)jobs.TopItem=jobs.Items[0];});filters.Add(b);
        }
        search.Font=new Font("Microsoft YaHei UI",10);search.ForeColor=ink;
        search.PlaceholderText="搜索番剧";
        var field=new SearchField(search);Place(field,213,18,210,35);
        Shown+=(_,_)=>field.Align();DpiChanged+=(_,_)=>BeginInvoke(field.Align);
        search.TextChanged+=(_,_)=>{if(switchingPage)return;Render();if(jobs.Items.Count>0)jobs.TopItem=jobs.Items[0];};
        jobs.BackColor=paper;jobs.ForeColor=ink;jobs.SmallImageList=heights;
        jobs.DrawColumnHeader+=(_,e)=>{
            using var bg=new SolidBrush(soft);e.Graphics.FillRectangle(bg,e.Bounds);
            DrawLabel(e.Graphics,e.Header!.Text,e.Bounds,small,ink);
        };
        jobs.DrawSubItem+=(_,e)=>{
            if(e.Item==null||e.SubItem==null)return;
            var rc=e.Bounds;
            var fill=e.Item.Selected?mint:e.ItemIndex%2==0?paper:Night?Color.FromArgb(24,25,27):Color.White;
            using var brush=new SolidBrush(fill);
            e.Graphics.FillRectangle(brush,rc);
            if(e.ColumnIndex==2 && e.Item.Tag is Job j && tasks.TryGetValue(j.Hash,out var info) && Own(j,info) && info.progress>0 && info.progress<1){
                int pad=LogicalToDeviceUnits(9);
                var track=new Rectangle(rc.X+pad,rc.Bottom-LogicalToDeviceUnits(7),Math.Max(1,rc.Width-2*pad),LogicalToDeviceUnits(3));
                using var light=new SolidBrush(soft);using var bar=Glass.Bar(track);
                e.Graphics.FillRectangle(light,track);track.Width=Math.Max(1,(int)(track.Width*info.progress));e.Graphics.FillRectangle(bar,track);
                rc.Height-=LogicalToDeviceUnits(5);
            }
            if(e.ColumnIndex==0&&e.Item.Selected){
                using var marker=new SolidBrush(accent);
                e.Graphics.FillRectangle(marker,rc.Left,rc.Top,LogicalToDeviceUnits(3),rc.Height);
            }
            var text=e.SubItem.Text;
            if(e.ColumnIndex==2&&rc.Width>=LogicalToDeviceUnits(200)&&
                (text.EndsWith("iB/s",StringComparison.Ordinal)||text.EndsWith("等待数据",StringComparison.Ordinal))&&
                text.LastIndexOf(" · ",StringComparison.Ordinal) is int split&&split>0){
                int width=LogicalToDeviceUnits(98);
                var speed=new Rectangle(rc.Right-width,rc.Top,width,rc.Height);
                DrawLabel(e.Graphics,text[(split+3)..],speed,small,ink);
                rc.Width-=width;
                text=text[..split];
            }
            var fg=e.ColumnIndex==3?muted:e.ColumnIndex==2 && e.SubItem.Text=="已完成"?accent:e.Item.ForeColor;
            DrawLabel(e.Graphics,text,rc,e.ColumnIndex is 2 or 3?small:Font,fg);
        };
    }
    void DrawLabel(Graphics g,string label,Rectangle r,Font f,Color fg){
        r.Inflate(-LogicalToDeviceUnits(7),0);
        TextRenderer.DrawText(g,label,f,r,fg,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
    }
    // Page visibility is asserted on every render, not only when the page
    // changes. A control that is created or re-shown later would otherwise stay
    // on screen over the page that is showing: the calendar's season and
    // weekday row sits on the same band as the download list's filter tabs, the
    // library's season and weekday pickers sit on that band too, and the two
    // bottom action rows share one line, so a stale set reads as buttons drawn
    // on top of each other.
    void SyncPageVisibility(){
        bool downloads=currentPage==Page.Downloads;
        calendarQuery.Parent!.Visible=calendarInfo.Visible=calendarPanel.Visible=home;
        foreach(var q in quarters)q.Visible=home;
        foreach(var d in days.Values)d.Visible=home;
        search.Parent!.Visible=!home;
        summary.Visible=!home;priorityHint.Visible=downloads;jobs.Visible=downloads;
        shelf.Visible=hints.Visible=seasonBox.Visible=library;
        foreach(var b in shelfActions)b.Visible=library;
        foreach(var b in manageActions)b.Visible=library&&managing;
        foreach(var b in jobActions)b.Visible=downloads;
    }
    // qB session pause retains the torrent state and can retain its last rate.
    // Keep this display barrier separate from scheduling and source selection.
    readonly Dictionary<string,Transfer> heldSamples=new();
    static bool Receiving(Transfer t)=>t.progress<1&&t.state is "downloading" or "forcedDL";
    long DisplayRate(Transfer t)=>!PausedQueue&&Receiving(t)&&!heldSamples.ContainsKey(t.hash)?Math.Max(0,t.dlspeed):0;
    void Stats(){
        SyncPageVisibility();
        // A layered window can lose its picture or its place. Put it back and
        // let the switch tell the truth instead of claiming a window that is
        // not on screen.
        if(ball!=null&&!quit){
            if(ball.Visible)ball.Trace("stats",ball.Sample());
            if(prefs.Floating&&ball.Visible&&!ball.OnScreen){ball.Trace("stats-not-on-screen",ball.Sample());ball.Repair();}
            bool on=prefs.Floating&&ball.OnScreen;
            if(floatButton.Checked!=on)floatButton.Checked=on;
        }
        var list=state.Jobs.Values.Where(j=>!j.Local&&tasks.TryGetValue(j.Hash,out var t)&&Own(j,t)).Select(j=>tasks[j.Hash]).ToList();
        if(heldSamples.Count>0){
            var owned=list.Select(t=>t.hash).ToHashSet();
            foreach(var hash in heldSamples.Keys.Where(h=>!owned.Contains(h)).ToArray())heldSamples.Remove(hash);
        }
        foreach(var t in list){
            if(t.progress>=1)heldSamples.Remove(t.hash);
            else if(PausedQueue||Stopped(t))heldSamples[t.hash]=t;
            else if(heldSamples.TryGetValue(t.hash,out var old)&&
                (t.downloaded>old.downloaded||t.downloaded_session>old.downloaded_session||
                 t.downloaded==0&&old.downloaded==0&&t.downloaded_session==0&&old.downloaded_session==0&&t.progress>old.progress))
                heldSamples.Remove(t.hash);
        }
        long rate=list.Sum(DisplayRate);
        int live=list.Count(t=>DisplayRate(t)>0);
        speed.Text=PausedQueue||live==0&&list.Any(t=>t.progress<1)?"—":rate>=1048576?$"{rate/1048576d:0.00} MiB/s":$"{rate/1024d:0.#} KiB/s";
        int done=list.Count(ShownComplete)+state.Jobs.Values.Count(j=>j.Local),active=list.Count(t=>Receiving(t)||t.progress<1&&t.state=="stalledDL"),queued=list.Count(t=>t.state=="queuedDL");
        UpdateDownloadControls();
        if(!PausedQueue&&!proxyConflict){
            activityLabel.Text=live>0?"下载中":active>0?"等待数据":queued>0?"排队中":list.Any(t=>t.progress<1&&Stopped(t))?"已暂停":"空闲";
            counts.Text=active>live?$"下载 {live} · 等待 {active-live} · 排队 {queued}":$"下载 {live}  ·  排队 {queued}";
        }
        if(ball?.Visible==true){
            var details=state.Jobs.Values.Where(j=>!j.Local&&
                tasks.TryGetValue(j.Hash,out var t)&&Own(j,t)&&DisplayRate(t)>0)
                .OrderBy(j=>j.Name).ThenBy(j=>j.Episode)
                .Select(j=>new FloatEpisode(DisplaySeries(j),j.Episode,tasks[j.Hash].progress,tasks[j.Hash].dlspeed,EpisodeCaption(j)));
            var levels=PackOrder.Progress(state.Jobs.Values,tasks,Own);
            var activity=FloatStatus(list.Select(t=>t with{dlspeed=DisplayRate(t)}).ToArray(),busy||checkingSubscriptions||manualSync,
                Linked&&rssFailed||directFailed||DirectStore.All.Values.Any(s=>s.LastError.Length>0),
                PausedQueue||prefs.StrictPause,DirectPlanStore.Data.Active);
            if(Paused)activity=pausePending?"暂停未确认":"已暂停";
            ball.UpdateStats(levels.Overall.Done,levels.Overall.Total,levels.Overall.Fraction,rate,details,levels.Pack,levels.Series,activity);
        }
        if(home)summary.Text=prefs.MikanEnabled&&prefs.CalendarSource=="mikan"?"蜜柑":"yuc.wiki";
        else if(library){
            // Both numbers describe the same filtered shelf, not the whole library.
            var visible=shelf.Controls.OfType<Poster>().ToArray();
            var shown=visible.Select(p=>p.Id).ToHashSet();
            int ready=state.Jobs.Values.Where(j=>shown.Contains(IdOf(j.Key)))
                .Count(j=>j.Local||tasks.TryGetValue(j.Hash,out var readyTask)&&Own(j,readyTask)&&ShownComplete(readyTask));
            string full=$"{visible.Length} 部  ·  {ready} 集可播放";
            // At the minimum window width the header keeps the useful counts
            // and drops only the trailing word instead of showing an ellipsis.
            summary.Text=summary.Width>0&&TextRenderer.MeasureText(full,summary.Font).Width>summary.Width-LogicalToDeviceUnits(2)
                ? $"{visible.Length} 部  ·  {ready} 集":full;
        }else summary.Text=$"{state.Jobs.Count} 项  ·  完成 {done}";
        for(int i=0;i<filters.Count;i++){
            filters[i].Visible=!home&&!library;filters[i].BackColor=i==filter?mint:soft;filters[i].ForeColor=i==filter?accent:muted;filters[i].Font=i==filter?strong:Font;
        }
        // The gaps between the four tabs belong to no control, so nothing ever
        // repaints them and they kept whatever an earlier frame left there.
        // Invalidating the whole band repaints the gaps with the page behind
        // them, together with the tabs that sit on it.
        if(filters.Count>0)Invalidate(new Rectangle(LogicalToDeviceUnits(213),LogicalToDeviceUnits(75),LogicalToDeviceUnits(82*filters.Count),LogicalToDeviceUnits(35)));
    }
    static bool ShownComplete(Transfer t)=>TransferLabel(t)=="已完成";
    bool Match(Job j){
        string q=search.Text.Trim();
        if(q.Length>0 && !(j.Name+j.Title).Contains(q,StringComparison.OrdinalIgnoreCase))return false;
        if(filter==0)return true;
        if(filter==3)return j.Local||tasks.TryGetValue(j.Hash,out var done)&&Own(j,done)&&ShownComplete(done);
        return tasks.TryGetValue(j.Hash,out var t) && !j.Local && Own(j,t) && filter switch{
            1=>t.state is "downloading" or "forcedDL" or "stalledDL",
            2=>t.state=="queuedDL",_=>true};
    }
}
