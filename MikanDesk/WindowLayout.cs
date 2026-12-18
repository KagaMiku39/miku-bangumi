partial class Desk {
    const int DesignWidth=1018,DesignHeight=658,MinWidth=930,MinHeight=548;
    readonly Dictionary<Control,Rectangle> layout=new();
    bool arrangingWindow;
    void CaptureLayout(){
        foreach(Control c in Controls)layout[c]=c.Bounds;
        ResizeRedraw=true;
        ClientSizeChanged+=(_,_)=>ArrangeWindow();
        ResizeEnd+=(_,_)=>Invalidate(true);
    }
    // Use the original logical bounds every time. Rounding must not accumulate
    // as a window is resized or moved between monitors with different scale.
    void FitWindow(){
        int U(int v)=>LogicalToDeviceUnits(v);
        var minimum=new Size(U(MinWidth),U(MinHeight));
        var area=Screen.FromControl(this).WorkingArea;
        var frame=Size-ClientSize;
        var outer=minimum+frame;
        MinimumSize=new Size(Math.Min(outer.Width,area.Width),Math.Min(outer.Height,area.Height));
        AutoScroll=area.Width<outer.Width||area.Height<outer.Height;
        AutoScrollMinSize=AutoScroll?minimum:Size.Empty;
        if(WindowState==FormWindowState.Normal&&(Width>area.Width||Height>area.Height)){
            var fit=new Size(Math.Min(Width,area.Width),Math.Min(Height,area.Height));
            Bounds=new Rectangle(area.Left+(area.Width-fit.Width)/2,area.Top+(area.Height-fit.Height)/2,fit.Width,fit.Height);
        }
        ArrangeWindow();
        heights.ImageSize=new Size(1,U(35));FitColumns();
    }
    void ArrangeWindow(){
        if(arrangingWindow||WindowState==FormWindowState.Minimized||IsDisposed||Disposing)return;
        arrangingWindow=true;SuspendLayout();
        try{
            int U(int v)=>LogicalToDeviceUnits(v);
            int dx=Math.Max(ClientSize.Width,U(MinWidth))-U(DesignWidth);
            int dy=Math.Max(ClientSize.Height,U(MinHeight))-U(DesignHeight);
            int shortfall=Math.Min(0,dy),shrink=shortfall*3/4;
            var offset=AutoScrollPosition;
            foreach(var (c,r) in layout){
                int x=U(r.X),y=U(r.Y),w=U(r.Width),h=U(r.Height);
                if(r.X<230){
                    if(c==art){w+=shrink;h+=shrink;x-=shrink/2;}
                    else if(r.Y>=539)y+=dy;
                    else if(r.Y>=379)y+=shortfall;
                    else if(r.Y>=247)y+=shrink;
                }else if(c==jobs||c==shelf||c==calendarPanel){w+=dx;h+=dy;}
                else if(c==summary)w+=dx;
                else if(c is SearchField)w+=dx;
                else if(r.Y<70&&c is SoftButton)x+=dx;
                else if(r.Y>=551){
                    y+=dy;
                    if(home&&(c==status||c==elapsed))y+=U(47);
                    if(c==status)w+=dx;
                    else if(r.X>=752)x+=dx;
                }
                if(c==addMagnet){c.Visible=dx>=0&&library;}
                if(c==jobMagnet){c.Visible=dx>=0&&!home&&!library;}
                c.SetBounds(x+offset.X,y+offset.Y,w,h);
            }
        }finally{ResumeLayout(true);arrangingWindow=false;}
        Stats();
    }
}
