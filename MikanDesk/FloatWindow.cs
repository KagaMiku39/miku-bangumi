using System.Drawing.Drawing2D;

record FloatEpisode(string Name,int Episode,double Progress,long BytesPerSecond,string? Caption=null);

// Every colour the floating card paints, so day and night stay in one place.
sealed record FloatSkin(Color Ink,Color Muted,Color Teal,Color Pink,
    Color CardA,Color CardB,Color CardC,Color Border,
    Color Track,Color BarA,Color BarB,
    Color Pill,Color PillHot,Color PillDown,
    Color Line,Color Row,Color Page,Color PageHot,Color PageDown,
    Color RimA,Color RimB,Color Face,Color Dot);

// A passive, topmost status window. All task data and visibility decisions belong to Desk.
sealed partial class FloatWindow : Form {
    const int CardWidth=320,CardHeight=88,PanelWidth=320,Row=32,ListTop=172,Footer=10;
    // Built once per theme and reused by every frame; day is the original palette.
    static readonly FloatSkin daySkin=new(
        Color.FromArgb(24,46,44),Color.FromArgb(84,110,106),Color.FromArgb(10,122,110),Color.FromArgb(186,52,96),
        Color.FromArgb(238,250,248),Color.FromArgb(250,253,252),Color.FromArgb(228,246,243),Color.FromArgb(160,206,200),
        Color.FromArgb(212,236,232),Color.FromArgb(10,122,110),Color.FromArgb(16,142,128),
        // Hover and press stay above 4.5:1 against the label at 12px.
        Color.FromArgb(214,242,238),Color.FromArgb(200,236,231),Color.FromArgb(194,232,226),
        Color.FromArgb(188,222,216),Color.FromArgb(145,255,255,255),Color.FromArgb(216,240,235),Color.White,Color.FromArgb(192,224,216),
        Color.FromArgb(94,214,196),Color.FromArgb(96,198,186),Color.White,Color.FromArgb(40,180,160));
    static readonly FloatSkin nightSkin=new(
        Color.FromArgb(245,248,247),Color.FromArgb(172,186,184),Color.FromArgb(72,224,204),Color.FromArgb(255,150,190),
        Color.FromArgb(16,18,19),Color.FromArgb(11,12,13),Color.FromArgb(18,20,21),Color.FromArgb(52,58,57),
        Color.FromArgb(30,34,33),Color.FromArgb(38,196,172),Color.FromArgb(72,224,204),
        Color.FromArgb(26,30,29),Color.FromArgb(36,42,41),Color.FromArgb(30,35,33),
        Color.FromArgb(46,52,51),Color.FromArgb(20,255,255,255),Color.FromArgb(26,30,29),Color.FromArgb(38,44,43),Color.FromArgb(32,37,35),
        Color.FromArgb(72,224,204),Color.FromArgb(120,240,226),Color.FromArgb(12,13,14),Color.FromArgb(72,224,204));
    static FloatSkin Skin=>Desk.Night?nightSkin:daySkin;
    static Color ink=>Skin.Ink;
    static Color teal=>Skin.Teal;
    static Color pink=>Skin.Pink;
    static Color muted=>Skin.Muted;
    // A drag must never leave a control looking held down.
    bool Pressing(Hit hit)=>down&&!dragging&&pressed==hit;
    static readonly string positionPath=Path.Combine(AppContext.BaseDirectory,"float.position");
    readonly Action showMain,hideBall;
    readonly Image? portrait,downloadingPortrait;
    readonly Font number=new("Segoe UI",16,FontStyle.Bold,GraphicsUnit.Pixel);
    readonly Font title=new("Microsoft YaHei UI",13,FontStyle.Bold,GraphicsUnit.Pixel);
    readonly Font small=new("Segoe UI",12,FontStyle.Regular,GraphicsUnit.Pixel);
    readonly Font caption=new("Microsoft YaHei UI",12,FontStyle.Regular,GraphicsUnit.Pixel);
    readonly Font ratio=new("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel);
    readonly StringFormat text=new(StringFormat.GenericTypographic){
        LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter
    };
    string speed="0 KiB/s",activity="";
    FloatEpisode[] active=[];
    int done,total,page,capacity=12;
    FloatProgress? packBar,seriesBar;
    bool expanded,mini,down;
    const int BallSize=76,BallMargin=6;
    LayeredSurface? surface;
    readonly Desk.TrayStrip menu=new();
    int W=>CardWidth;
    // The native window is exactly as tall as the visible pixels. When
    // opening upward, move its top edge instead of shifting pixels inside
    // a full-height transparent window whose old hit area can persist.
    int H=>mini||!expanded?CardHeight:DetailHeight;
    int CardPx=>LogicalToDeviceUnits(CardHeight);
    int ContentPx=>LogicalToDeviceUnits(H);
    int Reach=>ContentPx-CardPx;
    Size FrameSize=>LogicalToDeviceUnits(new Size(W,H));
    int Pages=>Math.Max(1,(active.Length+capacity-1)/capacity);
    // Screen position of the collapsed card's top-left corner. This is what the
    // position file stores, so an existing file keeps the card where it was.
    Point card;
    double fraction;
    enum Hit { None,Body,Close,Toggle,Prev,Next }
    Hit hover,pressed;
    bool dragging,dragReady;
    long dragPresentAt;
    Point origin,anchor;
    float ScaleFactor=>DeviceDpi/96f;

// Diagnostics for the card that vanishes on a fast drag. Removed once the
    // cause is known: every line is cheap, the file is append-only, and a
    // failed write is swallowed so the card never breaks for the log's sake.
    static StreamWriter? trace;
    static int traceSeq;
    internal static void Note(string line){
        try{
            trace??=new StreamWriter(Path.Combine(AppContext.BaseDirectory,"float-diagnostic.log"),true){AutoFlush=true};
            trace.WriteLine($"{DateTime.Now:HH:mm:ss.fff} #{++traceSeq} {line}");
        }catch(Exception){}
    }
    string State=>$"pos=({Location.X},{Location.Y}) card=({card.X},{card.Y}) client={ClientSize.Width}x{ClientSize.Height} "+
        $"vis={Visible} onScreen={OnScreen} cap={Capture} down={down} drag={dragging} ready={dragReady} "+
        $"morph={morphing} mini={mini} exp={expanded} bottom={alignBottom} sincePresent={Environment.TickCount64-dragPresentAt}";
    internal void Trace(string what,string extra=""){
        try{Note(what+" | "+State+(extra.Length>0?" | "+extra:""));}catch(Exception){}
    }
    // What the screen really shows under the card, so a lost picture can be
    // told apart from a window that is simply not there any more.
    internal string Sample(){
        try{
            int cx=card.X+Width/2,cy=card.Y+CardPx/2;
            using var bmp=new Bitmap(1,1);
            using(var g=Graphics.FromImage(bmp))g.CopyFromScreen(cx,cy,0,0,new Size(1,1));
            var c=bmp.GetPixel(0,0);
            return $"screen({cx},{cy})={c.R},{c.G},{c.B}";
        }catch(Exception ex){return "screen=? "+ex.GetType().Name;}
    }
    static Bitmap? LoadFace(string resource){
        using var input=typeof(FloatWindow).Assembly.GetManifestResourceStream(resource);
        if(input==null)return null;
        using var icon=new Icon(input,256,256);
        var face=new Bitmap(240,240,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(face))g.DrawIcon(icon,new Rectangle(0,0,240,240));
        return face;
    }
    public FloatWindow(Action showMain,Action hideBall,Image? avatar=null,Action? exit=null,Action? updates=null){
        this.showMain=showMain;
        this.hideBall=hideBall;
        Text="米库追番 · 下载概览";
        StartPosition=FormStartPosition.Manual;
        FormBorderStyle=FormBorderStyle.None;
        AutoScaleMode=AutoScaleMode.None;
        ShowInTaskbar=false;
        TopMost=true;
        SetStyle(ControlStyles.Opaque,true);
        Cursor=Cursors.Hand;
        menu.Items.Add("打开米库追番",null,(_,_)=>showMain());
        if(updates!=null)menu.Items.Add("追番动态",null,(_,_)=>updates());
        var sizeItem=menu.Items.Add("缩为小球",null,(_,_)=>ToggleSize());
        var detailsItem=menu.Items.Add("展开详情",null,(_,_)=>ToggleDetails());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("隐藏悬浮窗",null,(_,_)=>hideBall());
        if(exit!=null)menu.Items.Add("退出米库追番",null,(_,_)=>exit());
        menu.Opening+=(_,_)=>{
            sizeItem.Text=mini?"展开悬浮窗":"缩为小球";
            detailsItem.Text=!mini&&expanded?"收起详情":"展开详情";
        };
        ContextMenuStrip=menu;
        morph.Tick+=(_,_)=>MorphTick();
        if(avatar!=null)portrait=new Bitmap(avatar,240,240);
        else{
            portrait=LoadFace("Miku.Idle.ico");
            downloadingPortrait=LoadFace("Miku.Active.ico");
        }
        ClientSize=FrameSize;
        var area=Screen.PrimaryScreen?.WorkingArea??SystemInformation.WorkingArea;
        var start=new Point(area.Right-Width-LogicalToDeviceUnits(20),area.Bottom-CardPx-LogicalToDeviceUnits(32));
        try{
            if(new FileInfo(positionPath) is {Exists:true,Length:<64}){
                string[] xy=File.ReadAllText(positionPath).Split(',');
                if(xy.Length==2 && int.TryParse(xy[0],out int x)&&int.TryParse(xy[1],out int y)&&
                   x is >=-100000 and <=100000 && y is >=-100000 and <=100000)start=new(x,y);
            }
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        card=start;
        Reanchor();
        Trace("created");
    }
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams{
        get{var cp=base.CreateParams;cp.ExStyle|=0x08000000|0x80|0x80000;return cp;} // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_LAYERED
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool EnableWindow(IntPtr handle,bool enabled);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern bool IsWindowEnabled(IntPtr handle);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern bool IsWindowVisible(IntPtr handle);
// The rectangle the system reports. UpdateLayeredWindow moves the window
    // without refreshing the cached Location, so only this says where it is.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct WinRect{public int left,top,right,bottom;}
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr window,out WinRect rect);
    internal Rectangle RealBounds{
        get{
            if(!IsHandleCreated)return Rectangle.Empty;
            GetWindowRect(Handle,out var r);
            return new Rectangle(r.left,r.top,r.right-r.left,r.bottom-r.top);
        }
    }
    // The window is meant to be on screen and really is.
    bool presented;
    internal bool OnScreen=>Visible&&IsHandleCreated&&IsWindowVisible(Handle)&&
        (morphing||dragging||presented&&RealBounds==new Rectangle(WindowTop(card),FrameSize)&&
         RealBounds.IntersectsWith(Screen.FromPoint(card).WorkingArea));
    // Put a window that lost its picture or its place back where it belongs.
    internal void Repair(){if(!Visible||IsDisposed||Disposing)return;Trace("repair",Sample());Arrange();}
    protected override void WndProc(ref Message m){
        // ShowDialog disables every top-level window on this thread. Restore only
        // this unowned overlay after the modal loop starts, never its owner.
        if(m.Msg==0x000A&&m.WParam==0&&Visible&&Enabled&&!Disposing){
            var hwnd=m.HWnd;
            BeginInvoke((Action)(()=>{
                if(!IsDisposed&&IsHandleCreated&&Handle==hwnd&&Visible&&Enabled&&
                    Application.OpenForms.Cast<Form>().Any(f=>f.Modal&&f.Visible))
                    EnableWindow(hwnd,true);
            }));
        }
        if(m.Msg==0x0084&&!morphing){
            long lp=m.LParam.ToInt64();
            var p=PointToClient(new Point((short)(lp&0xffff),(short)((lp>>16)&0xffff)));
            // Let clicks outside the miniature avatar pass through.
            if(!InsideContent(p)){m.Result=new IntPtr(-1);return;}
        }
        base.WndProc(ref m);
    }
    static GraphicsPath Round(float x,float y,float w,float h,float diameter){
        var p=new GraphicsPath();
        p.AddArc(x,y,diameter,diameter,180,90);
        p.AddArc(x+w-diameter,y,diameter,diameter,270,90);
        p.AddArc(x+w-diameter,y+h-diameter,diameter,diameter,0,90);
        p.AddArc(x,y+h-diameter,diameter,diameter,90,90);
        p.CloseFigure();return p;
    }
    // The card is a layered window, so Invalidate() paints nothing. A theme
    // switch has to redraw the surface itself; mid-transition it settles first
    // so the frozen transition layer never keeps the old palette.
    internal void RefreshTheme(){
        if(!Visible)return;
        if(morphing)Arrange();else Present();
    }
    void Arrange(){
        Trace("arrange-begin");
        StopMorph();
        var screen=Screen.FromRectangle(new Rectangle(card,new Size(Width,CardPx)));
        capacity=Rows(screen.WorkingArea.Height);
        page=Math.Clamp(page,0,Pages-1);
        card=ConstrainCard(card,screen);
        Point top=WindowTop(card);
        // Present at the new place first: the window and its picture move in
        // one atomic step, so no frame can show the card at its old spot.
        Present(top);
        Trace("arrange-end",Sample());
    }
    // Pick the nearer screen edge again, so the details always open towards
    // the middle of the screen. Only a drop calls this, and the card keeps
    // the spot it was dropped on.
    void Reanchor(){
        var screen=Screen.FromRectangle(new Rectangle(card,new Size(Width,CardPx)));
        var area=screen.WorkingArea;
        // Changing the expansion direction must not move the panel on release.
        var top=WindowTop(card);
        alignBottom=area.Bottom-(top.Y+ContentPx)<top.Y-area.Top;
        card=new Point(top.X,top.Y+(alignBottom?Reach:0));
        Arrange();
    }
    // Persist the compact card position independently of detail height.
    Point ConstrainCard(Point p,Screen? screen=null){
        var r=(screen??Screen.FromRectangle(new Rectangle(p,new Size(Width,CardPx)))).WorkingArea;
        return new(Math.Clamp(p.X,r.Left,Math.Max(r.Left,r.Right-Width)),
                   Math.Clamp(p.Y,r.Top,Math.Max(r.Top,r.Bottom-CardPx)));
    }
    Point WindowTop(Point p)=>WindowTop(p,ContentPx);
    Point WindowTop(Point p,int height){
        if(height==CardPx)return p;
        var area=Screen.FromRectangle(new Rectangle(p,new Size(Width,CardPx))).WorkingArea;
        int y=alignBottom?p.Y+CardPx-height:p.Y;
        return new Point(p.X,Math.Clamp(y,area.Top,Math.Max(area.Top,area.Bottom-height)));
    }
    int Rows(int areaHeight)=>Math.Clamp(((int)(areaHeight/ScaleFactor)-ListTop-Footer)/Row,1,12);
    protected override void OnVisibleChanged(EventArgs e){
        base.OnVisibleChanged(e);
        Trace($"visible-changed -> {Visible}");
        if(Visible){Arrange();CheckPointerRoute();}
        else{
            StopMorph();
            if(down)EndDrag();
            if(Capture)Capture=false;
            ResetSurface();
        }
    }
    void ResetSurface(){
        presented=false;
        surface?.Dispose();
        surface=null;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(Point point);
    bool checkingRoute;
    // A successful present alone does not prove that mouse messages reach this HWND.
    void CheckPointerRoute(){
        if(checkingRoute||!Visible||!IsHandleCreated||Disposing)return;
        checkingRoute=true;
        BeginInvoke((Action)(()=>{
            try{
                if(IsDisposed||Disposing||!OnScreen||down||Capture||morphing||!Enabled||
                   !IsWindowEnabled(Handle)||menu.Visible)return;
                var rect=RealBounds;
                int x=rect.Left+(mini?LogicalToDeviceUnits(W-BallMargin-BallSize/2):Width/2);
                int y=rect.Top+CardPx/2;
                if(WindowFromPoint(new Point(x,y))==Handle)return;
                // Check a second point inside the opaque card. Only retry
                // once per release/show, never on the progress polling path.
                if(WindowFromPoint(new Point(x-CardPx/4,y))==Handle)return;
                Trace("reset-stale-hit-surface");
                ResetSurface();
                RecreateHandle();
                Arrange();
            }finally{checkingRoute=false;}
        }));
    }
    void ToggleSize(){
        var before=CurrentPose();
        mini=!mini;hover=Hit.Body;
        ChangeGeometry(before);
    }
    void ToggleDetails(){
        var before=CurrentPose();
        expanded=mini||!expanded;mini=false;page=0;hover=Hit.Body;
        ChangeGeometry(before);
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e){
        base.OnDpiChanged(e);
        Trace($"dpi-changed now={DeviceDpi}");
        // card is the authoritative position. The cached window position is not
        // refreshed when UpdateLayeredWindow moves the window, so reading it
        // here would put the card somewhere it was never dropped.
        Arrange();
    }
    protected override void OnFormClosing(FormClosingEventArgs e){
        if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;hideBall();return;}
        base.OnFormClosing(e);
    }
    bool InsideContent(Point p)=>mini?InsideBall(p):p.Y>=0&&p.Y<ContentPx;
    bool InsideBall(Point p){
        float x=p.X/ScaleFactor,y=p.Y/ScaleFactor;
        float cx=W-BallMargin-BallSize/2f,cy=H/2f,r=BallSize/2f;
        return (x-cx)*(x-cx)+(y-cy)*(y-cy)<=r*r;
    }
    Hit Target(Point p){
        if(mini)return InsideBall(p)?Hit.Body:Hit.None;
        float x=p.X/ScaleFactor,y=p.Y/ScaleFactor;
        if(x>=W-32&&y<=32)return Hit.Close;
        if(x>=W-106&&y>=50&&y<CardHeight)return Hit.Toggle;
        if(expanded&&Pages>1&&y>=CardHeight&&y<ListTop&&x>W-74)return x<W-40?Hit.Prev:Hit.Next;
        return Hit.Body;
    }
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left)return;
        if(morphing){
            // A new press takes precedence over the last animation.
            Arrange();
            anchor=PointToClient(MousePosition);
            pressed=Hit.Body;down=dragReady=true;dragging=false;
            origin=MousePosition;Capture=true;return;
        }
        pressed=Target(e.Location);
        if(pressed==Hit.None){down=false;dragReady=false;return;}
        down=true;
        dragReady=pressed==Hit.Body;
        origin=MousePosition;anchor=e.Location;dragging=false;Capture=true;
        Trace($"mousedown hit={pressed}");
        Present();
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        Hit hit=Target(e.Location);
        if(morphing)return;
        if(hit!=hover){hover=hit;Present();}
        if(!Capture||e.Button!=MouseButtons.Left||!dragReady)return;
        var p=MousePosition;
        if(!dragging&&Math.Abs(p.X-origin.X)+Math.Abs(p.Y-origin.Y)<LogicalToDeviceUnits(4))return;
        if(!dragging)Trace("drag-start");
        dragging=true;Cursor=Cursors.SizeAll;
        // The card follows the pointer freely here; the nearer screen edge is
        // chosen again when the drag ends.
        var area=Screen.FromPoint(p).WorkingArea;
        Point top=new(p.X-anchor.X,p.Y-anchor.Y);
        Point want=alignBottom?new Point(top.X,top.Y+Reach):top;
        card=new Point(Math.Clamp(want.X,area.Left,Math.Max(area.Left,area.Right-Width)),
                      Math.Clamp(want.Y,area.Top,Math.Max(area.Top,area.Bottom-CardPx)));
        Location=WindowTop(card);
        // A layered window loses its picture when it is resized, and a drag can
        // cross a monitor boundary and resize it. Repaint at a steady rate so
        // the card never stays blank until the button is released.
        if(Environment.TickCount64-dragPresentAt>=45){dragPresentAt=Environment.TickCount64;Present();}
    }
    protected override void OnMouseLeave(EventArgs e){
        base.OnMouseLeave(e);if(hover!=Hit.Body){hover=Hit.Body;Present();}
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        base.OnMouseWheel(e);
        if(!morphing&&!mini&&expanded&&Pages>1){page=Math.Clamp(page-Math.Sign(e.Delta),0,Pages-1);Present();}
    }
    // Commit a drag: keep the spot it was dropped on and put the window away.
    void EndDrag(){
        if(dragging){
            Reanchor();
            CheckPointerRoute();
            try{
                var tmp=positionPath+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{File.WriteAllText(tmp,$"{card.X},{card.Y}");File.Move(tmp,positionPath,true);}
                finally{if(File.Exists(tmp))File.Delete(tmp);}
            }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        }
        pressed=Hit.Body;down=dragReady=dragging=false;Cursor=Cursors.Hand;
        Trace("end-drag",Sample());
    }
    // A lost capture ends the press. Without this the card stays in the
    // dragging state, the throttled present never repaints it and UpdateStats
    // keeps skipping Arrange, so a fast drag that loses the pointer leaves the
    // window gone for good.
    protected override void OnMouseCaptureChanged(EventArgs e){
        base.OnMouseCaptureChanged(e);
        if(Capture||!down)return;
        Trace("capture-lost",Sample());
        EndDrag();
        Present();
        Trace("capture-lost-recovered",Sample());
    }
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);
        if(e.Button!=MouseButtons.Left||!down)return;
        bool click=!dragging&&InsideContent(e.Location)&&(pressed==Target(e.Location)||pressed==Hit.Body&&!dragReady);
        var action=pressed;
        Trace($"mouseup click={click} action={action}",Sample());
        EndDrag();
        Capture=false;
        // Every click branch repaints on its own, so a committed press must not
        // redraw here: the extra frame showed the hover pill again right before
        // the transition drew it without one.
        if(!click){Present();return;}
        if(action==Hit.Body)ToggleSize();
        else if(action==Hit.Close)hideBall();
        else if(action==Hit.Toggle)ToggleDetails();
        else if(action==Hit.Prev||action==Hit.Next){page=Math.Clamp(page+(action==Hit.Prev?-1:1),0,Pages-1);Present();}
    }
    static double Limit(double progress)=>double.IsFinite(progress)?Math.Clamp(progress,0,1):0;
    static string Percent(double value)=>value>=1?"100%":$"{Math.Floor(value*1000)/10:0.#}%";
    static string Speed(long n){
        long b=Math.Max(0,n);
        static string Rate(double value)=>value>=1000?$"{value:0}":value>=100?$"{value:0.#}":$"{value:0.##}";
        return b>=1073741824?$"{b/1073741824d:0.0} GiB/s":
            b>=1048576?$"{Rate(b/1048576d)} MiB/s":$"{Rate(b/1024d)} KiB/s";
    }
    public void UpdateStats(int done,int total,double progress,long bytesPerSecond,IEnumerable<FloatEpisode>? downloading=null,
        FloatProgress? pack=null,FloatProgress? series=null,string status=""){
        if(IsDisposed||Disposing)return;
        if(InvokeRequired){
            var items=downloading?.ToArray();
            BeginInvoke(()=>UpdateStats(done,total,progress,bytesPerSecond,items,pack,series,status));return;
        }
        total=Math.Max(0,total);done=Math.Clamp(done,0,total);
        var next=Limit(progress);
        var list=downloading?.Select(item=>item with{Progress=Limit(item.Progress)}).ToArray()??[];
        string rate=bytesPerSecond==0&&done<total?"—":Speed(bytesPerSecond);
        if(Visible&&!dragging&&!morphing&&card!=ConstrainCard(card)){Trace("stats-constrain");Arrange();}
        if(activity==status&&this.done==done&&this.total==total&&rate==speed&&fraction==next&&active.SequenceEqual(list)&&packBar==pack&&seriesBar==series)return;
        bool resize=!mini&&expanded&&list.Length!=active.Length;
        bool faceChanged=activity!=status||(active.Length==0)!=(list.Length==0);
        activity=status;
        active=list;this.done=done;this.total=total;speed=rate;fraction=next;packBar=pack;seriesBar=series;
        AccessibleName=(activity==""?"":activity+"，")+$"下载 {active.Length} 集，{speed}，已完成 {done}/{total} 集，总进度 {Percent(fraction)}"+
            (pack==null?"":$"，{pack.Label} {pack.Done}/{pack.Total} 集 {Percent(pack.Fraction)}")+
            (series==null?"":$"，{series.Label} {series.Done}/{series.Total} 集 {Percent(series.Fraction)}");
        if(morphing)return;
        if(resize&&!dragging)Arrange();
        else if(!mini||faceChanged)Present();
    }
    void Label(Graphics g,string value,Font font,Color color,float x,float center,float width,StringAlignment align=StringAlignment.Near){
        using var brush=new SolidBrush(color);
        text.Alignment=align;
        g.DrawString(value,font,brush,new RectangleF(x,center-12,width,24),text);
    }
    static void Pill(Graphics g,float x,float y,float w,float h,Color color){
        using var b=new SolidBrush(color);
        using var path=Round(x,y,w,h,Math.Min(w,h));g.FillPath(b,path);
    }
    static void Bar(Graphics g,float x,float y,float width,float height,double progress){
        Pill(g,x,y,width,height,Skin.Track);
        if(progress<=0)return;
        using var fill=new LinearGradientBrush(new PointF(x,y),new PointF(x+width,y),Skin.BarA,Skin.BarB);
        float n=Math.Max(1,(float)(progress*width));
        using var path=Round(x,y,n,height,Math.Min(n,height));
        g.FillPath(fill,path);
    }
    void Avatar(Graphics g,float x,float y,float diameter){
        var source=active.Length>0?downloadingPortrait??portrait:portrait;
        if(source!=null){
            using var texture=new TextureBrush(source,WrapMode.Clamp);
            using var transform=new Matrix(diameter/source.Width,0,0,diameter/source.Height,x,y);
            texture.Transform=transform;
            g.FillEllipse(texture,x,y,diameter,diameter);
        }else{
            using var blank=new SolidBrush(Skin.Face);
            g.FillEllipse(blank,x,y,diameter,diameter);
            Label(g,"39",number,teal,x,y+diameter/2,diameter,StringAlignment.Center);
        }
    }
    void DrawSummary(Graphics g){
        const int x=82;
        // The compact and expanded summaries describe the whole queue. An
        // individual active episode's percentage belongs in expanded details;
        // showing it here made a nearly finished episode look like all done.
        string label=activity!=""?activity:total==0?"暂无下载任务":total==done?"全部下载完成":"整体进度";
        Label(g,label,title,Alert?pink:ink,x,20,108);
        Label(g,$"{done}/{total} 集",caption,muted,x+109,20,W-x-147,StringAlignment.Far);
        Bar(g,x,38,W-x-66,6,fraction);
        Label(g,Percent(fraction),ratio,teal,W-64,40,48,StringAlignment.Far);
        Label(g,"总速",caption,muted,x,65,29);
        Label(g,speed,number,ink,x+31,65,W-x-138);
        // A press answers with colour and a one-pixel inset, never colour alone.
        bool toggleDown=Pressing(Hit.Toggle),closeDown=Pressing(Hit.Close);
        float shrink=toggleDown?1:0;
        Pill(g,W-100+shrink,52+shrink,87-2*shrink,25-2*shrink,toggleDown?Skin.PillDown:hover==Hit.Toggle?Skin.PillHot:Skin.Pill);
        Label(g,expanded?"收起详情":active.Length>0?$"{active.Length} 集下载":"详情",caption,teal,W-96,64.5f,62,StringAlignment.Center);
        using var arrow=new Pen(teal,1.65f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        int d=expanded?-2:2;
        g.DrawLines(arrow,new Point[]{new(W-34,65-d),new(W-30,65+d),new(W-26,65-d)});
        using var cross=new Pen(hover==Hit.Close||closeDown?pink:muted,closeDown?2.1f:1.5f){StartCap=LineCap.Round,EndCap=LineCap.Round};
        g.DrawLine(cross,W-23,16,W-16,23);g.DrawLine(cross,W-23,23,W-16,16);
    }
    void DrawDetails(Graphics g){
        using var line=new Pen(Skin.Line);
        g.DrawLine(line,16,CardHeight,W-16,CardHeight);
        void Level(FloatProgress bar,int center){
            Label(g,bar.Label,small,muted,17,center,W-175);
            Label(g,$"{bar.Done}/{bar.Total} 集 · {Percent(bar.Fraction)}",small,teal,W-154,center,137,StringAlignment.Far);
            Bar(g,17,center+11,W-34,3,bar.Fraction);
        }
        if(packBar!=null)Level(packBar,104);
        if(seriesBar!=null)Level(seriesBar,132);
        int header=ListTop-14;
        using(var separator=new Pen(Color.FromArgb(45,Skin.Line)))g.DrawLine(separator,16,header+12,W-16,header+12);
        Label(g,active.Length==0?"当前无传输":$"正在下载  ·  {active.Length} 集",title,ink,17,header,171);
        if(Pages>1){
            Label(g,$"{page+1} / {Pages}",small,muted,W-160,header,76,StringAlignment.Far);
            foreach(var (hit,x,symbol) in new[]{(Hit.Prev,W-72,"‹"),(Hit.Next,W-41,"›")}){
                float shrink=Pressing(hit)?1:0;
                Pill(g,x+shrink,header-10+shrink,26-2*shrink,20-2*shrink,Pressing(hit)?Skin.PageDown:hover==hit?Skin.PageHot:Skin.Page);
                Label(g,symbol,number,teal,x,header-2,26,StringAlignment.Center);
            }
        }else Label(g,"单集进度    /    速度",caption,muted,W-164,header,147,StringAlignment.Far);
        if(active.Length==0)Label(g,Alert?"打开米库追番查看详情":"有新任务时将在这里显示",caption,muted,16,ListTop+15,W-32,StringAlignment.Center);
        int start=page*capacity;
        for(int i=start;i<Math.Min(start+capacity,active.Length);i++){
            var ep=active[i];
            int y=ListTop+(i-start)*Row;
            if((i-start)%2==0)Pill(g,9,y,W-18,Row-1,Skin.Row);
            Label(g,ep.Name,caption,ink,17,y+13,W-224);
            Label(g,ep.Caption??$"第 {ep.Episode} 集",caption,teal,W-206,y+13,61,StringAlignment.Center);
            Label(g,Percent(ep.Progress),ratio,teal,W-145,y+13,46,StringAlignment.Far);
            Label(g,Speed(ep.BytesPerSecond),small,muted,W-99,y+13,82,StringAlignment.Far);
            Bar(g,17,y+25,W-34,3,ep.Progress);
        }
    }
    bool Present(Point? position=null)=>PresentFrame(position,null,0);
    bool PresentFrame(Point? position,Bitmap? previous,float opacity){
        if(morphing||!IsHandleCreated||!Visible||Disposing||IsDisposed||ClientSize.IsEmpty){
            Trace($"present-skipped morph={morphing} handle={IsHandleCreated} empty={ClientSize.IsEmpty}");
            return false;
        }
        var size=FrameSize;
        if(surface?.Frame.Size!=size){
            surface?.Dispose();surface=new LayeredSurface(size);
            Trace("surface-rebuilt");
        }
        using(var g=Graphics.FromImage(surface.Frame)){
            if(previous==null)DrawFrame(g,size);
            else{
                var state=g.Save();
                DrawFrame(g,size);
                g.Restore(state);
                ThemeFade.Blend(g,previous,opacity);
            }
        }
        // A refused present must not take the drag down with it. The window
        // keeps its last good frame and the next paint tries again; throwing
        // here left the card blank for the rest of the drag.
        // Present size and position atomically, then sync the WinForms cache.
        var at=position??WindowTop(card);
        bool ok=surface.Present(Handle,at);
        presented=ok;
        if(ok&&Bounds!=new Rectangle(at,size))UpdateBounds();
        Trace($"present at=({at.X},{at.Y}) ok={ok}");
        return ok;
    }
    void DrawCard(Graphics g,int height,bool details){
        // The card is drawn into a layered window, so its body may let the
        // desktop through while the ink on top of it stays opaque and keeps
        // its contrast.
        Color Body(Color c)=>Frost.Enabled&&!Desk.Night?Color.FromArgb(Frost.Body,c):c;
        // A flat fill. The diagonal three-stop gradient read as a plastic sheen
        // over the card; one colour is the flat surface the rest of the app uses.
        using var bg=new SolidBrush(Body(Skin.CardB));
        using var frame=Round(.65f,.65f,W-1.3f,height-1.3f,37);
        using var border=new Pen(Skin.Border,1.15f);
        g.FillPath(bg,frame);
        Frost.Grain(g,frame,Frost.Enabled?6:0);
        g.DrawPath(border,frame);
        DrawSummary(g);
        if(details)DrawDetails(g);
    }
    protected override void Dispose(bool disposing){
        if(disposing){StopMorph();morph.Dispose();fade.Dispose();surface?.Dispose();menu.Dispose();portrait?.Dispose();downloadingPortrait?.Dispose();number.Dispose();title.Dispose();small.Dispose();caption.Dispose();ratio.Dispose();text.Dispose();}
        base.Dispose(disposing);
    }
}
