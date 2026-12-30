// Passive status only. The taskbar and floating menus own all interaction.
sealed class QuietUpdate:Form {
    readonly System.Windows.Forms.Timer timer=new(){Interval=40};
    readonly string headline,show;
    readonly bool animate;
    long started;
    internal QuietUpdate(string headline,string show){
        this.headline=headline;this.show=show.ReplaceLineEndings(" ");
        animate=ThemeFade.AnimationsEnabled;
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.Manual;
        ShowInTaskbar=false;
        // Set the layered alpha before the first paint, including the no-animation path.
        Opacity=.99;
        DoubleBuffered=true;
        BackColor=Desk.paper;
        timer.Tick+=(_,_)=>{
            double alpha=Alpha(Environment.TickCount64-started,animate);
            if(alpha<=0)Close();
            else if(alpha<1)Opacity=alpha;
        };
    }
    internal static double Alpha(long ms,bool animate)=>ms<3000?1:
        animate?Math.Clamp((3500-ms)/500d,0,1):0;
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams{
        get{
            var cp=base.CreateParams;
            // WS_EX_NOACTIVATE | TOOLWINDOW | TRANSPARENT | LAYERED (same as ThemeFade).
            cp.ExStyle|=0x08000000|0x80|0x20|0x80000;
            return cp;
        }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    internal void Present(Rectangle work){
        Location=new Point(work.Left+work.Width/2,work.Top+work.Height/2);
        _=Handle;
        int gap=LogicalToDeviceUnits(16);
        int width=Math.Min(LogicalToDeviceUnits(320),work.Width-2*gap);
        int height=LogicalToDeviceUnits(76);
        if(width<LogicalToDeviceUnits(160)||height+2*gap>work.Height){Dispose();return;}
        Bounds=new Rectangle(work.Right-gap-width,work.Bottom-gap-height,width,height);
        using var outline=Glass.Round(ClientRectangle,LogicalToDeviceUnits(12));
        Region=new Region(outline);
        started=Environment.TickCount64;
        // Show() can activate an already-created HWND. SetWindowPos uses SWP_SHOWWINDOW
        // and SWP_NOACTIVATE atomically, including when the main window is hidden.
        if(!SetWindowPos(Handle,new IntPtr(-1),Left,Top,Width,Height,0x40|0x10)){Dispose();return;}
        Invalidate();
        timer.Start();
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        int U(int n)=>LogicalToDeviceUnits(n);
        using var edge=new Pen(Desk.soft);
        using var outline=Glass.Round(new Rectangle(0,0,Width-1,Height-1),U(12));
        e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        e.Graphics.DrawPath(edge,outline);
        using var bar=new SolidBrush(Desk.accent);
        e.Graphics.FillRectangle(bar,U(12),U(15),U(3),Height-U(30));
        const TextFormatFlags flags=TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|
            TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding;
        using var label=new Font("Microsoft YaHei UI",U(13),FontStyle.Bold,GraphicsUnit.Pixel);
        using var name=new Font("Microsoft YaHei UI",U(15),FontStyle.Regular,GraphicsUnit.Pixel);
        TextRenderer.DrawText(e.Graphics,headline,label,new Rectangle(U(25),U(10),Width-U(40),U(25)),Desk.accent,flags);
        TextRenderer.DrawText(e.Graphics,show,name,new Rectangle(U(25),U(35),Width-U(40),U(30)),Desk.ink,flags);
    }
    protected override void Dispose(bool disposing){
        if(disposing)timer.Dispose();
        base.Dispose(disposing);
    }
}
