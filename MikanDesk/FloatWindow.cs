using System.Drawing.Drawing2D;

record FloatEpisode(string Name,int Episode,double Progress,long BytesPerSecond);

// A passive, topmost status window. All task data and visibility decisions belong to Desk.
sealed class FloatWindow : Form {
    const int CardWidth=320,CardHeight=88,PanelWidth=320,Row=32,ListTop=119,Footer=10;
    const string tips="左键切换小球和概览 · 按住拖动 · 右键打开菜单";
    static readonly Color ink=Color.FromArgb(26,52,77),teal=Color.FromArgb(0,113,119),
        pink=Color.FromArgb(193,59,105),muted=Color.FromArgb(69,102,126);
    static readonly string positionPath=Path.Combine(AppContext.BaseDirectory,"float.position");
    readonly Action showMain,hideBall;
    readonly ToolTip hint=new(){ShowAlways=true};
    readonly Image? portrait,ballPortrait;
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
    bool expanded,mini,down;
    const int BallSize=76,BallMargin=6;
    LayeredSurface? surface;
    readonly Desk.TrayStrip menu=new();
    int W=>CardWidth;
    int H=>mini||!expanded?CardHeight:ListTop+Row*Math.Min(capacity,Math.Max(1,active.Length))+Footer;
    int Pages=>Math.Max(1,(active.Length+capacity-1)/capacity);
    Point saved;
    double fraction;
    enum Hit { None,Body,Close,Toggle,Prev,Next }
    Hit hover,pressed;
    bool dragging,dragReady;
    const int MorphMs=260;
    Rectangle morphFrom,morphTo;
    long morphStart;
    bool morphing;
    Bitmap? morphOld,morphNew;
    readonly System.Windows.Forms.Timer morph=new(){Interval=15};
    Point origin,anchor;
    float ScaleFactor=>DeviceDpi/96f;

    public FloatWindow(Action showMain,Action hideBall,Image? avatar=null,Image? miniAvatar=null){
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
        menu.Opening+=(_,_)=>{
            sizeItem.Text=mini?"展开悬浮窗":"缩为小球";
            detailsItem.Text=!mini&&expanded?"收起详情":"展开详情";
        };
        ContextMenuStrip=menu;
        hint.SetToolTip(this,tips);
        morph.Tick+=(_,_)=>MorphTick();
        if(avatar!=null)portrait=new Bitmap(avatar,240,240);
        else try{
            string fallback=File.Exists(Path.Combine(AppContext.BaseDirectory,"miku-ball.jpg"))?"miku-ball.jpg":"miku.jpg";
            using var img=Image.FromFile(Path.Combine(AppContext.BaseDirectory,fallback));
            portrait=new Bitmap(img,240,240);
        }catch(Exception ex) when(ex is IOException or ArgumentException or OutOfMemoryException or UnauthorizedAccessException){}
        if(miniAvatar!=null)ballPortrait=new Bitmap(miniAvatar,240,240);
        else try{
            using var img=Image.FromFile(Path.Combine(AppContext.BaseDirectory,"miku-mini.jpg"));
            ballPortrait=new Bitmap(img,240,240);
        }catch(Exception ex) when(ex is IOException or ArgumentException or OutOfMemoryException or UnauthorizedAccessException){}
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
    protected override void WndProc(ref Message m){
        if(m.Msg==0x0084&&mini){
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
    void MorphTick(){
        if(!morphing||IsDisposed||Disposing){morph.Stop();return;}
        double t=Math.Clamp((Environment.TickCount64-morphStart)/(double)MorphMs,0,1);
        // Ease in and out symmetrically: no fast initial snap.
        double p=t<0.5?4*t*t*t:1-Math.Pow(-2*t+2,3)/2;
        int x=(int)Math.Round(morphFrom.X+(morphTo.X-morphFrom.X)*p);
        int y=(int)Math.Round(morphFrom.Y+(morphTo.Y-morphFrom.Y)*p);
        int w=Math.Max(1,(int)Math.Round(morphFrom.Width+(morphTo.Width-morphFrom.Width)*p));
        int h=Math.Max(1,(int)Math.Round(morphFrom.Height+(morphTo.Height-morphFrom.Height)*p));
        Bounds=new Rectangle(x,y,w,h);
        if(t>=1){
            StopMorph();saved=morphTo.Location;Present();return;
        }
        PresentMorph((float)p);
    }
    void StopMorph(){
        morph.Stop();morphing=false;
        morphOld?.Dispose();morphOld=null;
        morphNew?.Dispose();morphNew=null;
    }
    // Snapshot both states at their own natural sizes. During the transition
    // the old frame is drawn opaquely and the new one is dissolved on top, so
    // text and shapes never jump to the wrong layout at the first frame.
    Bitmap Snapshot(Size size){
        var bmp=new Bitmap(size.Width,size.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g=Graphics.FromImage(bmp);
        DrawFrame(g,size);
        return bmp;
    }
    void PresentMorph(float p){
        if(!IsHandleCreated||!Visible||Disposing||IsDisposed||ClientSize.IsEmpty)return;
        if(surface?.Frame.Size!=ClientSize){
            surface?.Dispose();surface=new LayeredSurface(ClientSize);
        }
        using(var g=Graphics.FromImage(surface.Frame)){
            g.Clear(Color.Transparent);
            g.InterpolationMode=InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.CompositingQuality=CompositingQuality.HighQuality;
            var dest=new Rectangle(0,0,ClientSize.Width,ClientSize.Height);
            if(morphFrom.Size==morphTo.Size){
                // Fixed canvas: reveal the new content underneath and dissolve
                // the old card away on top. This is a true fade (no leftover
                // ghost that suddenly disappears on the last frame).
                // Fade-through: old content fades out fully before the new
                // content fades in. Never draw both states at once, so there
                // can be no double avatar or ghost overlay while expanding.
                if(p<0.5){
                    float outA=(float)(1-p*2);
                    if(morphOld!=null&&outA>0){
                        using var oldFade=new System.Drawing.Imaging.ImageAttributes();
                        oldFade.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix{Matrix33=1f,Matrix44=outA});
                        g.DrawImage(morphOld,dest,0,0,morphOld.Width,morphOld.Height,GraphicsUnit.Pixel,oldFade);
                    }
                }else{
                    float inA=(float)((p-0.5)*2);
                    if(morphNew!=null&&inA>0){
                        using var newFade=new System.Drawing.Imaging.ImageAttributes();
                        newFade.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix{Matrix33=1f,Matrix44=inA});
                        g.DrawImage(morphNew,dest,0,0,morphNew.Width,morphNew.Height,GraphicsUnit.Pixel,newFade);
                    }
                }
            }else{
                if(morphOld!=null)g.DrawImage(morphOld,dest,0,0,morphOld.Width,morphOld.Height,GraphicsUnit.Pixel);
                if(morphNew!=null&&p>0){
                    using var ia=new System.Drawing.Imaging.ImageAttributes();
                    var cm=new System.Drawing.Imaging.ColorMatrix{Matrix33=1f,Matrix44=p};
                    ia.SetColorMatrix(cm);
                    g.DrawImage(morphNew,dest,0,0,morphNew.Width,morphNew.Height,GraphicsUnit.Pixel,ia);
                }
            }
        }
        if(!surface.Present(Handle,Location))throw new System.ComponentModel.Win32Exception();
    }
    // Resize between the compact ball and the card while keeping the edge
    // nearest to the current position fixed. This avoids a hard corner jump.
    void ChangeGeometry(Bitmap? before){
        if(!Visible||!IsHandleCreated||dragging){before?.Dispose();Arrange();return;}
        var old=new Rectangle(Location,ClientSize);
        var screen=Screen.FromPoint(saved);
        var work=screen.WorkingArea;
        capacity=Math.Clamp(((int)(work.Height/ScaleFactor)-ListTop-Footer)/Row,1,12);
        page=Math.Clamp(page,0,Pages-1);
        var targetSize=LogicalToDeviceUnits(new Size(W,H));
        bool anchorRight=work.Right-old.Right<old.Left-work.Left;
        bool anchorBottom=work.Bottom-old.Bottom<old.Top-work.Top;
        int x=anchorRight?old.Right-targetSize.Width:old.Left;
        int y=anchorBottom?old.Bottom-targetSize.Height:old.Top;
        x=Math.Clamp(x,work.Left,Math.Max(work.Left,work.Right-targetSize.Width));
        y=Math.Clamp(y,work.Top,Math.Max(work.Top,work.Bottom-targetSize.Height));
        morphFrom=old;morphTo=new Rectangle(x,y,targetSize.Width,targetSize.Height);
        StopMorph();
        try{before??=Snapshot(old.Size);morphOld=before;morphNew=Snapshot(targetSize);}
        catch{before?.Dispose();Arrange();return;}
        saved=morphTo.Location;morphStart=Environment.TickCount64;morphing=true;
        if(!morph.Enabled)morph.Start();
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
        if(Visible)Arrange();
    }
    void ToggleSize(){
        var before=Visible&&IsHandleCreated&&!dragging?Snapshot(ClientSize):null;
        mini=!mini;hover=Hit.Body;
        ChangeGeometry(before);
    }
    void ToggleDetails(){
        var before=Visible&&IsHandleCreated&&!dragging?Snapshot(ClientSize):null;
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
        if(morphing)StopMorph();
        pressed=Target(e.Location);
        if(pressed==Hit.None){down=false;dragReady=false;return;}
        down=true;
        dragReady=pressed==Hit.Body;
        origin=MousePosition;anchor=e.Location;dragging=false;Capture=true;
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        Hit hit=Target(e.Location);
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
        if(!mini&&expanded&&Pages>1){page=Math.Clamp(page-Math.Sign(e.Delta),0,Pages-1);Present();}
    }
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);
        if(e.Button!=MouseButtons.Left||!down)return;
        bool click=!dragging&&ClientRectangle.Contains(e.Location)&&pressed==Target(e.Location);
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
        if(!click)return;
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
    public void UpdateStats(int done,int total,double progress,long bytesPerSecond,IEnumerable<FloatEpisode>? downloading=null){
        if(IsDisposed||Disposing)return;
        if(InvokeRequired){
            var items=downloading?.ToArray();
            BeginInvoke(()=>UpdateStats(done,total,progress,bytesPerSecond,items));return;
        }
        total=Math.Max(0,total);done=Math.Clamp(done,0,total);
        var next=Limit(progress);
        var list=downloading?.Select(item=>item with{Progress=Limit(item.Progress)}).ToArray()??[];
        string rate=Speed(bytesPerSecond);
        if(Visible&&!dragging&&Location!=Constrain(Location))Arrange();
        if(this.done==done&&this.total==total&&rate==speed&&fraction==next&&active.SequenceEqual(list))return;
        bool resize=!mini&&expanded&&list.Length!=active.Length;
        active=list;this.done=done;this.total=total;speed=rate;fraction=next;
        AccessibleName=$"下载 {active.Length} 集，{speed}，已完成 {done}/{total} 集，总进度 {Percent(fraction)}";
        if(morphing)return;
        if(resize&&!dragging)Arrange();
        else if(!mini)Present();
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
        Pill(g,x,y,width,height,Color.FromArgb(200,227,234));
        if(progress<=0)return;
        using var fill=new LinearGradientBrush(new PointF(x,y),new PointF(x+width,y),Color.FromArgb(0,157,169),Color.FromArgb(55,207,188));
        float n=Math.Max(1,(float)(progress*width));
        using var path=Round(x,y,n,height,Math.Min(n,height));
        g.FillPath(fill,path);
    }
    void Avatar(Graphics g,float x,float y,float diameter,Image? art=null){
        var source=art??portrait;
        if(source!=null){
            using var texture=new TextureBrush(source,WrapMode.Clamp);
            using var transform=new Matrix(diameter/source.Width,0,0,diameter/source.Height,x,y);
            texture.Transform=transform;
            g.FillEllipse(texture,x,y,diameter,diameter);
        }else{
            g.FillEllipse(Brushes.White,x,y,diameter,diameter);
            Label(g,"39",number,teal,x,y+diameter/2,diameter,StringAlignment.Center);
        }
    }
    void DrawSummary(Graphics g){
        Avatar(g,9,12,64);
        using var ring=new Pen(Color.FromArgb(178,220,230),1);
        g.DrawEllipse(ring,9,12,64,64);
        g.FillEllipse(Brushes.White,55,60,14,14);
        using var dot=new SolidBrush(active.Length==0?muted:Color.FromArgb(13,187,164));
        g.FillEllipse(dot,57,62,10,10);
        const int x=82;
        if(!expanded&&active.Length>0){
            var first=active[0];
            string episode=$"第 {first.Episode} 集";
            float n=Math.Min(84,g.MeasureString(episode,caption).Width+6);
            Label(g,first.Name,title,ink,x,20,W-x-n-37);
            Pill(g,W-n-33,10,n,21,Color.FromArgb(255,229,239));
            Label(g,episode,caption,pink,W-n-33,20,n,StringAlignment.Center);
            Bar(g,x,38,W-x-66,6,first.Progress);
            Label(g,Percent(first.Progress),ratio,teal,W-64,40,48,StringAlignment.Far);
        }else{
            string label=total==0?"暂无下载任务":total==done?"全部下载完成":active.Length==0?"暂无活跃下载":"全部下载";
            Label(g,label,title,ink,x,20,114);
            Label(g,$"{done}/{total} 集",caption,muted,x+109,20,W-x-147,StringAlignment.Far);
            Bar(g,x,38,W-x-66,6,fraction);
            Label(g,Percent(fraction),ratio,teal,W-64,40,48,StringAlignment.Far);
        }
        Label(g,"总速",caption,muted,x,65,29);
        Label(g,speed,number,ink,x+31,65,W-x-138);
        Pill(g,W-100,52,87,25,hover==Hit.Toggle?Color.FromArgb(180,233,234):Color.FromArgb(210,244,244));
        Label(g,expanded?"收起详情":active.Length>0?$"{active.Length} 集下载":"详情",caption,teal,W-96,64.5f,62,StringAlignment.Center);
        using var arrow=new Pen(teal,1.65f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        int d=expanded?-2:2;
        g.DrawLines(arrow,new Point[]{new(W-34,65-d),new(W-30,65+d),new(W-26,65-d)});
        using var cross=new Pen(hover==Hit.Close?pink:muted,1.5f){StartCap=LineCap.Round,EndCap=LineCap.Round};
        g.DrawLine(cross,W-23,16,W-16,23);g.DrawLine(cross,W-23,23,W-16,16);
    }
    void DrawDetails(Graphics g){
        using var line=new Pen(Color.FromArgb(188,225,231));
        g.DrawLine(line,16,CardHeight,W-16,CardHeight);
        Label(g,$"正在下载  ·  {active.Length} 集",title,ink,17,103,171);
        if(Pages>1){
            Label(g,$"{page+1} / {Pages}",small,muted,W-160,103,76,StringAlignment.Far);
            foreach(var (hit,x,symbol) in new[]{(Hit.Prev,W-72,"‹"),(Hit.Next,W-41,"›")}){
                Pill(g,x,93,26,20,hover==hit?Color.White:Color.FromArgb(211,236,241));
                Label(g,symbol,number,teal,x,101,26,StringAlignment.Center);
            }
        }else Label(g,"单集进度    /    速度",caption,muted,W-164,103,147,StringAlignment.Far);
        if(active.Length==0)Label(g,"有新任务时将在这里显示",caption,muted,16,ListTop+15,W-32,StringAlignment.Center);
        int start=page*capacity;
        for(int i=start;i<Math.Min(start+capacity,active.Length);i++){
            var ep=active[i];
            int y=ListTop+(i-start)*Row;
            if((i-start)%2==0)Pill(g,9,y,W-18,Row-1,Color.FromArgb(145,Color.White));
            Label(g,ep.Name,caption,ink,17,y+13,W-224);
            Label(g,$"第 {ep.Episode} 集",caption,teal,W-206,y+13,61,StringAlignment.Center);
            Label(g,Percent(ep.Progress),ratio,teal,W-145,y+13,46,StringAlignment.Far);
            Label(g,Speed(ep.BytesPerSecond),small,muted,W-99,y+13,82,StringAlignment.Far);
            Bar(g,17,y+25,W-34,3,ep.Progress);
        }
    }
    void Present(){
        if(!IsHandleCreated||!Visible||Disposing||IsDisposed||ClientSize.IsEmpty)return;
        if(surface?.Frame.Size!=ClientSize){
            surface?.Dispose();surface=new LayeredSurface(ClientSize);
        }
        using(var g=Graphics.FromImage(surface.Frame))DrawFrame(g);
        if(!surface.Present(Handle,Location))throw new System.ComponentModel.Win32Exception();
    }
    internal void DrawFrame(Graphics g,Size? surfaceSize=null){
        var canvas=surfaceSize??ClientSize;
        g.Clear(Color.Transparent);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform(canvas.Width/(float)W,canvas.Height/(float)H);
        if(mini){
            // The ball lives at the right end of the same 320x88 canvas as the
            // card. Collapsing is therefore a content cross-fade, never a
            // shrinking window border. The transparent rest is click-through.
            float d=BallSize,x=W-BallMargin-d,y=(H-d)/2f;
            using var rim=new LinearGradientBrush(new PointF(x,y),new PointF(x+d,y+d),Color.FromArgb(112,218,213),Color.FromArgb(66,168,191));
            g.FillEllipse(rim,x+.5f,y+.5f,d-1,d-1);
            g.FillEllipse(Brushes.White,x+2,y+2,d-4,d-4);
            Avatar(g,x+3,y+3,d-6,ballPortrait??portrait);
            return;
        }
        using var bg=new LinearGradientBrush(new Point(0,0),new Point(W,CardHeight),Color.White,Color.FromArgb(222,249,245)){
            InterpolationColors=new ColorBlend{Positions=[0,.55f,1],Colors=[Color.FromArgb(232,245,255),Color.FromArgb(248,254,255),Color.FromArgb(222,249,245)]},
            WrapMode=WrapMode.TileFlipX
        };
        using var frame=Round(.65f,.65f,W-1.3f,H-1.3f,37);
        using var border=new Pen(Color.FromArgb(150,205,217),1.15f);
        g.FillPath(bg,frame);g.DrawPath(border,frame);
        DrawSummary(g);
        if(expanded)DrawDetails(g);
    }
    protected override void Dispose(bool disposing){
        if(disposing){StopMorph();morph.Dispose();surface?.Dispose();menu.Dispose();portrait?.Dispose();ballPortrait?.Dispose();number.Dispose();title.Dispose();small.Dispose();caption.Dispose();ratio.Dispose();text.Dispose();hint.Dispose();}
        base.Dispose(disposing);
    }
}
