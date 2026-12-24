using System.Drawing.Drawing2D;

record FloatEpisode(string Name,int Episode,double Progress,long BytesPerSecond);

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
    const string tips="左键切换小球和概览 · 按住拖动 · 右键打开菜单";
    // Built once per theme and reused by every frame; day is the original palette.
    static readonly FloatSkin daySkin=new(
        Color.FromArgb(26,52,77),Color.FromArgb(69,102,126),Color.FromArgb(0,113,119),Color.FromArgb(193,59,105),
        Color.FromArgb(232,245,255),Color.FromArgb(248,254,255),Color.FromArgb(222,249,245),Color.FromArgb(150,205,217),
        Color.FromArgb(200,227,234),Color.FromArgb(0,157,169),Color.FromArgb(55,207,188),
        // Hover and press stay above 4.5:1 against the teal label at 12px.
        Color.FromArgb(210,244,244),Color.FromArgb(196,238,240),Color.FromArgb(190,236,238),
        Color.FromArgb(188,225,231),Color.FromArgb(145,255,255,255),Color.FromArgb(211,236,241),Color.White,Color.FromArgb(188,222,230),
        Color.FromArgb(112,218,213),Color.FromArgb(66,168,191),Color.White,Color.FromArgb(13,187,164));
    static readonly FloatSkin nightSkin=new(
        Color.FromArgb(238,243,251),Color.FromArgb(164,177,196),Color.FromArgb(107,224,210),Color.FromArgb(255,163,193),
        Color.FromArgb(33,40,54),Color.FromArgb(27,32,43),Color.FromArgb(23,42,49),Color.FromArgb(64,86,102),
        Color.FromArgb(46,58,72),Color.FromArgb(4,120,129),Color.FromArgb(107,224,210),
        Color.FromArgb(33,62,68),Color.FromArgb(43,86,90),Color.FromArgb(40,84,86),
        Color.FromArgb(48,68,78),Color.FromArgb(20,255,255,255),Color.FromArgb(40,52,66),Color.FromArgb(60,76,94),Color.FromArgb(62,82,100),
        Color.FromArgb(86,196,196),Color.FromArgb(40,120,140),Color.FromArgb(27,32,43),Color.FromArgb(107,224,210));
    static FloatSkin Skin=>Desk.Night?nightSkin:daySkin;
    static Color ink=>Skin.Ink;
    static Color teal=>Skin.Teal;
    static Color pink=>Skin.Pink;
    static Color muted=>Skin.Muted;
    // A drag must never leave a control looking held down.
    bool Pressing(Hit hit)=>down&&!dragging&&pressed==hit;
    static readonly string positionPath=Path.Combine(AppContext.BaseDirectory,"float.position");
    readonly Action showMain,hideBall;
    readonly ToolTip hint=new(){ShowAlways=true};
    readonly Image? portrait,downloadingPortrait;
    readonly Font number=new("Segoe UI",16,FontStyle.Bold,GraphicsUnit.Pixel);
    readonly Font title=new("Microsoft YaHei UI",13,FontStyle.Bold,GraphicsUnit.Pixel);
    readonly Font small=new("Segoe UI",12,FontStyle.Regular,GraphicsUnit.Pixel);
    readonly Font caption=new("Microsoft YaHei UI",12,FontStyle.Regular,GraphicsUnit.Pixel);
    readonly Font ratio=new("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel);
    readonly StringFormat text=new(StringFormat.GenericTypographic){
        LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter
    };
    string speed="0 KiB/s";
    FloatEpisode[] active=[];
    int done,total,page,capacity=12;
    FloatProgress? packBar,seriesBar;
    bool expanded,mini,down;
    const int BallSize=76,BallMargin=6;
    LayeredSurface? surface;
    readonly Desk.TrayStrip menu=new();
    int W=>CardWidth;
    int H=>mini||!expanded?CardHeight:DetailHeight;
    int Pages=>Math.Max(1,(active.Length+capacity-1)/capacity);
    Point saved;
    double fraction;
    enum Hit { None,Body,Close,Toggle,Prev,Next }
    Hit hover,pressed;
    bool dragging,dragReady;
    Point origin,anchor;
    float ScaleFactor=>DeviceDpi/96f;

    static Bitmap? LoadFace(string resource){
        using var input=typeof(FloatWindow).Assembly.GetManifestResourceStream(resource);
        if(input==null)return null;
        using var icon=new Icon(input,256,256);
        var face=new Bitmap(240,240,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(face))g.DrawIcon(icon,new Rectangle(0,0,240,240));
        return face;
    }
    public FloatWindow(Action showMain,Action hideBall,Image? avatar=null,Action? exit=null){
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
        hint.SetToolTip(this,tips);
        morph.Tick+=(_,_)=>MorphTick();
        if(avatar!=null)portrait=new Bitmap(avatar,240,240);
        else{
            portrait=LoadFace("Miku.Idle.ico");
            downloadingPortrait=LoadFace("Miku.Active.ico");
        }
        ResizeCard();
        var area=Screen.PrimaryScreen?.WorkingArea??SystemInformation.WorkingArea;
        var start=new Point(area.Right-Width-LogicalToDeviceUnits(20),area.Bottom-Height-LogicalToDeviceUnits(32));
        try{
            if(new FileInfo(positionPath) is {Exists:true,Length:<64}){
                string[] xy=File.ReadAllText(positionPath).Split(',');
                if(xy.Length==2 && int.TryParse(xy[0],out int x)&&int.TryParse(xy[1],out int y)&&
                   x is >=-100000 and <=100000 && y is >=-100000 and <=100000)start=new(x,y);
            }
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        saved=Location=Constrain(start);
    }
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams{
        get{var cp=base.CreateParams;cp.ExStyle|=0x08000000|0x80|0x80000;return cp;} // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_LAYERED
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool EnableWindow(IntPtr handle,bool enabled);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern bool IsWindowEnabled(IntPtr handle);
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
        if(m.Msg==0x0084&&mini&&!morphing){
            long lp=m.LParam.ToInt64();
            var p=PointToClient(new Point((short)(lp&0xffff),(short)((lp>>16)&0xffff)));
            if(!InsideBall(p)){m.Result=new IntPtr(-1);return;}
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
    void ResizeCard(){
        ClientSize=LogicalToDeviceUnits(new Size(W,H));
    }
    // The card is a layered window, so Invalidate() paints nothing. A theme
    // switch has to redraw the surface itself; mid-transition it settles first
    // so the frozen transition layer never keeps the old palette.
    internal void RefreshTheme(){
        if(!Visible)return;
        if(morphing)Arrange();else Present();
    }
    void Arrange(){
        StopMorph();
        var screen=Screen.FromPoint(saved);
        capacity=Math.Clamp(((int)(screen.WorkingArea.Height/ScaleFactor)-ListTop-Footer)/Row,1,12);
        page=Math.Clamp(page,0,Pages-1);
        if(ClientSize!=LogicalToDeviceUnits(new Size(W,H)))ResizeCard();
        Location=Constrain(saved,screen);
        Present();
    }
    Point Constrain(Point p,Screen? screen=null){
        var r=(screen??Screen.FromRectangle(new Rectangle(p,Size))).WorkingArea;
        return new(Math.Clamp(p.X,r.Left,Math.Max(r.Left,r.Right-Width)),
                   Math.Clamp(p.Y,r.Top,Math.Max(r.Top,r.Bottom-Height)));
    }
    protected override void OnVisibleChanged(EventArgs e){
        base.OnVisibleChanged(e);
        if(Visible)Arrange();else StopMorph();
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
        if(dragging)saved=Location;
        Arrange();
    }
    protected override void OnFormClosing(FormClosingEventArgs e){
        if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;hideBall();return;}
        base.OnFormClosing(e);
    }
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
        if(morphing){pressed=Hit.Body;down=true;dragReady=false;Capture=true;return;}
        pressed=Target(e.Location);
        if(pressed==Hit.None){down=false;dragReady=false;return;}
        down=true;
        dragReady=pressed==Hit.Body;
        origin=MousePosition;anchor=e.Location;dragging=false;Capture=true;
        Present();
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        Hit hit=Target(e.Location);
        if(morphing)return;
        if(hit!=hover){hover=hit;Present();}
        if(e.Button==MouseButtons.None){
            int y=(int)(e.Y/ScaleFactor);
            int index=expanded?(y<ListTop?-1:page*capacity+(y-ListTop)/Row):0;
            string tip=hit switch{
                Hit.Toggle=>expanded?"收起详情":"查看各集进度与速度",
                Hit.Close=>"隐藏悬浮窗",
                Hit.Prev=>"上一页",
                Hit.Next=>"下一页",
                _ when index>=0&&index<active.Length=>$"{active[index].Name} · 第 {active[index].Episode} 集\n{tips}",
                _=>tips
            };
            if(hint.GetToolTip(this)!=tip)hint.SetToolTip(this,tip);
        }
        if(!Capture||e.Button!=MouseButtons.Left||!dragReady)return;
        var p=MousePosition;
        if(!dragging&&Math.Abs(p.X-origin.X)+Math.Abs(p.Y-origin.Y)<LogicalToDeviceUnits(4))return;
        dragging=true;Cursor=Cursors.SizeAll;
        saved=Location=Constrain(new Point(p.X-anchor.X,p.Y-anchor.Y),Screen.FromPoint(p));
    }
    protected override void OnMouseLeave(EventArgs e){
        base.OnMouseLeave(e);if(hover!=Hit.Body){hover=Hit.Body;Present();}
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        base.OnMouseWheel(e);
        if(!morphing&&!mini&&expanded&&Pages>1){page=Math.Clamp(page-Math.Sign(e.Delta),0,Pages-1);Present();}
    }
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);
        if(e.Button!=MouseButtons.Left||!down)return;
        bool click=!dragging&&ClientRectangle.Contains(e.Location)&&(pressed==Target(e.Location)||pressed==Hit.Body&&!dragReady);
        var action=pressed;
        if(dragging){
            Arrange();
            try{
                var tmp=positionPath+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{File.WriteAllText(tmp,$"{Left},{Top}");File.Move(tmp,positionPath,true);}
                finally{if(File.Exists(tmp))File.Delete(tmp);}
            }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        }
        pressed=Hit.Body;down=dragReady=dragging=false;Capture=false;Cursor=Cursors.Hand;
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
        FloatProgress? pack=null,FloatProgress? series=null){
        if(IsDisposed||Disposing)return;
        if(InvokeRequired){
            var items=downloading?.ToArray();
            BeginInvoke(()=>UpdateStats(done,total,progress,bytesPerSecond,items,pack,series));return;
        }
        total=Math.Max(0,total);done=Math.Clamp(done,0,total);
        var next=Limit(progress);
        var list=downloading?.Select(item=>item with{Progress=Limit(item.Progress)}).ToArray()??[];
        string rate=Speed(bytesPerSecond);
        if(Visible&&!dragging&&!morphing&&Location!=Constrain(Location))Arrange();
        if(this.done==done&&this.total==total&&rate==speed&&fraction==next&&active.SequenceEqual(list)&&packBar==pack&&seriesBar==series)return;
        bool resize=!mini&&expanded&&list.Length!=active.Length;
        bool faceChanged=(active.Length==0)!=(list.Length==0);
        active=list;this.done=done;this.total=total;speed=rate;fraction=next;packBar=pack;seriesBar=series;
        AccessibleName=$"下载 {active.Length} 集，{speed}，已完成 {done}/{total} 集，总进度 {Percent(fraction)}"+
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
        string label=total==0?"暂无下载任务":total==done?"全部下载完成":"整体进度";
        Label(g,label,title,ink,x,20,114);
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
        Label(g,$"正在下载  ·  {active.Length} 集",title,ink,17,header,171);
        if(Pages>1){
            Label(g,$"{page+1} / {Pages}",small,muted,W-160,header,76,StringAlignment.Far);
            foreach(var (hit,x,symbol) in new[]{(Hit.Prev,W-72,"‹"),(Hit.Next,W-41,"›")}){
                float shrink=Pressing(hit)?1:0;
                Pill(g,x+shrink,header-10+shrink,26-2*shrink,20-2*shrink,Pressing(hit)?Skin.PageDown:hover==hit?Skin.PageHot:Skin.Page);
                Label(g,symbol,number,teal,x,header-2,26,StringAlignment.Center);
            }
        }else Label(g,"单集进度    /    速度",caption,muted,W-164,header,147,StringAlignment.Far);
        if(active.Length==0)Label(g,"有新任务时将在这里显示",caption,muted,16,ListTop+15,W-32,StringAlignment.Center);
        int start=page*capacity;
        for(int i=start;i<Math.Min(start+capacity,active.Length);i++){
            var ep=active[i];
            int y=ListTop+(i-start)*Row;
            if((i-start)%2==0)Pill(g,9,y,W-18,Row-1,Skin.Row);
            Label(g,ep.Name,caption,ink,17,y+13,W-224);
            Label(g,$"第 {ep.Episode} 集",caption,teal,W-206,y+13,61,StringAlignment.Center);
            Label(g,Percent(ep.Progress),ratio,teal,W-145,y+13,46,StringAlignment.Far);
            Label(g,Speed(ep.BytesPerSecond),small,muted,W-99,y+13,82,StringAlignment.Far);
            Bar(g,17,y+25,W-34,3,ep.Progress);
        }
    }
    void Present(){
        if(morphing||!IsHandleCreated||!Visible||Disposing||IsDisposed||ClientSize.IsEmpty)return;
        if(surface?.Frame.Size!=ClientSize){
            surface?.Dispose();surface=new LayeredSurface(ClientSize);
        }
        using(var g=Graphics.FromImage(surface.Frame))DrawFrame(g);
        if(!surface.Present(Handle,Location))throw new System.ComponentModel.Win32Exception();
    }
    void DrawCard(Graphics g,int height,bool details){
        using var bg=new LinearGradientBrush(new Point(0,0),new Point(W,CardHeight),Skin.CardB,Skin.CardC){
            InterpolationColors=new ColorBlend{Positions=[0,.55f,1],Colors=[Skin.CardA,Skin.CardB,Skin.CardC]},
            WrapMode=WrapMode.TileFlipX
        };
        using var frame=Round(.65f,.65f,W-1.3f,height-1.3f,37);
        using var border=new Pen(Skin.Border,1.15f);
        g.FillPath(bg,frame);g.DrawPath(border,frame);
        DrawSummary(g);
        if(details)DrawDetails(g);
    }
    protected override void Dispose(bool disposing){
        if(disposing){StopMorph();morph.Dispose();fade.Dispose();surface?.Dispose();menu.Dispose();portrait?.Dispose();downloadingPortrait?.Dispose();number.Dispose();title.Dispose();small.Dispose();caption.Dispose();ratio.Dispose();text.Dispose();hint.Dispose();}
        base.Dispose(disposing);
    }
}
