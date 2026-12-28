partial class Desk {
    const int DesignWidth=1018,DesignHeight=658,MinWidth=930,MinHeight=548;
    const int SwitchGroupBottomOffset=131;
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
            var offset=AutoScrollPosition;
            foreach(var (c,r) in layout){
                int x=U(r.X),y=U(r.Y),w=U(r.Width),h=U(r.Height);
                if(r.X<193){
                    int shrink=Math.Min(0,dy);
                    if(c==art){
                        w+=shrink*2/3;h=w;x-=shrink/3;
                        y+=Math.Max(0,dy)/4;
                    }else if(c==syncButton||c==floatButton||r.Y>=550)y+=dy;
                    else if(r.Y>=352){
                        y+=shrink*3/4+Math.Max(0,dy)/3;
                        if(c is SoftButton mode&&modes.Contains(mode))
                            y=Math.Min(y,U(DesignHeight)+dy-U(SwitchGroupBottomOffset+11)-h);
                    }
                }else if(c==jobs||c==shelf||c==calendarPanel){w+=dx;h+=dy;}
                else if(c is SearchField){w=U(210);}
                else if((r.Y<60&&r.X>=layout[refresh].X)||(r.Y==75&&r.X>=776&&c is SoftButton button&&jobActions.Contains(button)))x+=dx;
                else if(r.Y>=555){
                    y+=dy;
                    if(c==calendarInfo)w+=dx/2+U(98);
                    else if(c==status){
                        w+=dx;
                        if(home){w+=U(200);x+=w/2;w-=w/2;y+=U(40);}
                    }else if(c==elapsed){
                        x+=dx;
                        if(home){x+=U(200);y+=U(40);}
                    }else if(c==summary||r.X>=880)x+=dx;
                }
                c.SetBounds(x+offset.X,y+offset.Y,w,h);
            }
        }finally{ResumeLayout(true);arrangingWindow=false;}
        if(!switchingPage)Stats();
    }
}
