using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

// Shared, DPI-aware surface. This is also the fallback on Windows without DWM materials.
static class Glass {
    public static Color Mix(Color a,Color b,float t)=>Color.FromArgb(
        (int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
    public static GraphicsPath Round(Rectangle r,int radius){
        var p=new GraphicsPath();
        int q=Math.Max(1,Math.Min(radius*2,Math.Min(r.Width,r.Height)));
        p.AddRoundedRectangle(r,new Size(q,q));return p;
    }
    public static void Pane(Graphics g,Rectangle r,int radius,Color top,Color bottom,Color border){
        if(r.Width<2||r.Height<2)return;
        using var shape=Round(r,radius);
        using var brush=new LinearGradientBrush(r,top,bottom,90f);
        using var edge=new Pen(border,Math.Max(1f,g.DpiX/118));
        g.FillPath(brush,shape);
        if(border.A<255||SystemInformation.HighContrast)g.DrawPath(edge,shape);
    }
    public static void Glyph(Graphics g,string value,int x,int y,int em,Color color){
        using var font=new Font("Segoe MDL2 Assets",em,FontStyle.Regular,GraphicsUnit.Pixel);
        var r=new Rectangle(x-em,y-em,2*em,2*em);
        TextRenderer.DrawText(g,value,font,r,color,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.PreserveGraphicsClipping);
    }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int val,int bytes);
    [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr hwnd,string style,string? id);
    public static void ScrollColors(Control parent){
        if(SystemInformation.HighContrast)return;
        foreach(Control child in parent.Controls){
            if(child is ShelfPanel or CalendarGrid or ListView){
                if(child.IsHandleCreated)SetWindowTheme(child.Handle,Desk.Night?"DarkMode_Explorer":"Explorer",null);
            }else if(child.HasChildren)ScrollColors(child);
        }
    }
    public static void Material(Form form){
        ScrollColors(form);
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)||SystemInformation.HighContrast)return;
        int dark=Desk.Night?1:0;DwmSetWindowAttribute(form.Handle,20,ref dark,4);
        int rounded=2;DwmSetWindowAttribute(form.Handle,33,ref rounded,4);
        if(OperatingSystem.IsWindowsVersionAtLeast(10,0,22621)){
            int backdrop=2;DwmSetWindowAttribute(form.Handle,38,ref backdrop,4);
        }
    }
    public static void Fit(Form f,Size content){
        var area=Screen.FromControl(f).WorkingArea;
        if(f.WindowState!=FormWindowState.Normal)return;
        var full=f.Size-f.ClientSize+content;
        if(full.Width<=area.Width&&full.Height<=area.Height&&!f.AutoScroll)return;
        f.AutoScroll=true;f.AutoScrollMinSize=content;
        var fit=new Size(Math.Min(full.Width+SystemInformation.VerticalScrollBarWidth,area.Width),
                         Math.Min(full.Height+SystemInformation.HorizontalScrollBarHeight,area.Height));
        f.Bounds=new Rectangle(area.Left+(area.Width-fit.Width)/2,area.Top+(area.Height-fit.Height)/2,fit.Width,fit.Height);
    }
}
sealed class SoftButton:Control,IButtonControl {
    bool hot,pressed;
    [System.ComponentModel.DefaultValue("")]
    public string Symbol {get;set;}="";
    [System.ComponentModel.DefaultValue(DialogResult.None)]
    public DialogResult DialogResult {get;set;}
    public SoftButton(){
        Cursor=Cursors.Hand;TabStop=true;AccessibleRole=AccessibleRole.PushButton;
        SetStyle(ControlStyles.UserPaint|ControlStyles.Opaque|ControlStyles.ResizeRedraw|
            ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|
            ControlStyles.Selectable|ControlStyles.StandardClick,true);
        SetStyle(ControlStyles.StandardDoubleClick,false);
    }
    public void NotifyDefault(bool value)=>Invalidate();
    public void PerformClick(){if(CanSelect)OnClick(EventArgs.Empty);}
    protected override void OnClick(EventArgs e){
        if(DialogResult!=DialogResult.None&&FindForm() is Form f)f.DialogResult=DialogResult;
        base.OnClick(e);
    }
    protected override bool ProcessDialogKey(Keys key){
        if(key==Keys.Enter){PerformClick();return true;}
        return base.ProcessDialogKey(key);
    }
    protected override void OnKeyDown(KeyEventArgs e){
        base.OnKeyDown(e);
        if(e.KeyData==Keys.Space){pressed=true;e.SuppressKeyPress=true;Invalidate();}
    }
    protected override void OnKeyUp(KeyEventArgs e){
        base.OnKeyUp(e);
        if(e.KeyCode==Keys.Space&&pressed){pressed=false;Invalidate();PerformClick();}
    }
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){pressed=false;base.OnLostFocus(e);Invalidate();}
    protected override void OnTextChanged(EventArgs e){base.OnTextChanged(e);Invalidate();}
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=pressed=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=true;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);pressed=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        int U(int i)=>LogicalToDeviceUnits(i);
        var g=e.Graphics;
        // Paint every pixel, including the outermost row and column, in the same buffer.
        if(Parent is Desk desk){
            var saved=g.Save();
            g.TranslateTransform(-Left,-Top);
            desk.DrawSurface(g);
            g.Restore(saved);
        }else g.Clear(Parent?.BackColor??BackColor);
        if(Width<6||Height<6)return;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var rc=new Rectangle(1,1,Width-2,Height-2);
        var bg=!Enabled?(Desk.Night?Color.FromArgb(39,43,52):Color.FromArgb(230,235,241)):pressed?Glass.Mix(BackColor,Color.Black,.15f):
            hot?Glass.Mix(BackColor,Desk.Night||BackColor.GetBrightness()<.5f?Color.White:Color.FromArgb(81,199,200),.12f):BackColor;
        var fg=Enabled?ForeColor:Color.FromArgb(138,148,159);
        Color border=Glass.Mix(bg,Desk.Night?Color.White:Color.FromArgb(128,156,180),Desk.Night?.065f:.18f);
        if(Focused&&ShowFocusCues)border=Color.FromArgb(230,Desk.accent);
        Glass.Pane(g,rc,U(10)-1,Glass.Mix(bg,Color.White,Desk.Night||bg.GetBrightness()<.5f?.022f:.5f),Glass.Mix(bg,Color.Black,.015f),border);
        const TextFormatFlags flags=TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.PreserveGraphicsClipping;
        if(Symbol!=""){
            int w=TextRenderer.MeasureText(g,Text,Font,Size.Empty,flags).Width;
            if(Text.Length==0||w+U(30)<Width){
                Glass.Glyph(g,Symbol,Text.Length==0?Width/2:(Width-w-U(7))/2,Height/2,U(15),!Enabled||fg==Color.White?fg:Symbol=="\uE8F8"?ForeColor:Desk.accent);
                rc.X+=U(21);rc.Width-=U(21);
            }
        }
        if(Text.Length!=0)TextRenderer.DrawText(g,Text,Font,rc,fg,flags);
    }
}
// Rounded artwork painted with an anti-aliased path. Clipping a PictureBox with
// Control.Region (the previous approach) is not anti-aliased and leaves a stair-stepped rim.
sealed class RoundedPicture:PictureBox {
    public RoundedPicture(){
        TabStop=false;BackColor=Color.Transparent;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|
            ControlStyles.ResizeRedraw|ControlStyles.SupportsTransparentBackColor,true);
    }
    protected override void OnPaint(PaintEventArgs e){
        if(Width<4||Height<4)return;
        var g=e.Graphics;
        if(Parent is Desk desk){
            var saved=g.Save();
            g.TranslateTransform(-Left,-Top);
            desk.DrawSurface(g);
            g.Restore(saved);
        }else g.Clear(Parent?.BackColor??BackColor);
        if(Image is not {} img)return;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.CompositingQuality=CompositingQuality.HighQuality;
        using var path=Glass.Round(ClientRectangle,Width/4);
        float scale=Math.Min(Width/(float)img.Width,Height/(float)img.Height);
        float w=img.Width*scale,h=img.Height*scale;
        // Fill the path with the scaled texture so the curved edge itself is anti-aliased.
        using var texture=new TextureBrush(img,WrapMode.Clamp);
        using var matrix=new Matrix(w/img.Width,0,0,h/img.Height,(Width-w)/2f,(Height-h)/2f);
        texture.Transform=matrix;
        g.FillPath(texture,path);
    }
}
sealed class SearchField:Panel {
    readonly TextBox edit;
    bool arranging;
    bool IsPrompt=>edit.TextLength==0&&!edit.Focused;
    Color accent=>Desk.accent;
    Color text=>Desk.muted;
    public SearchField(TextBox box){
        edit=box;DoubleBuffered=true;ResizeRedraw=true;BackColor=Color.Transparent;
        edit.BorderStyle=BorderStyle.None;edit.BackColor=Desk.Night?Desk.soft:Color.White;edit.AccessibleName="搜索番剧";
        edit.GotFocus+=(_,_)=>{Align();Invalidate();};edit.LostFocus+=(_,_)=>{Align();Invalidate();};
        edit.TextChanged+=(_,_)=>{Align();Invalidate();};
        Controls.Add(edit);
        MouseMove+=(_,e)=>Cursor=CanClear(e.X)?Cursors.Hand:Cursors.IBeam;
        MouseDown+=(_,e)=>{if(CanClear(e.X))edit.Clear();edit.Focus();};
    }
    bool CanClear(int x)=>edit.TextLength>0&&x>=Width-LogicalToDeviceUnits(34);
    int U(int v)=>LogicalToDeviceUnits(v);
    internal void Align(){
        if(arranging||edit==null||Width<10)return;
        arranging=true;
        try{
            int h=edit.PreferredHeight;
            edit.Bounds=new Rectangle(U(35),(Height-h)/2,IsPrompt?1:Math.Max(1,Width-U(35)-U(edit.TextLength==0?61:36)),h);
            edit.BackColor=Desk.Night?Desk.soft:Color.White;
        }finally{arranging=false;}
    }
    protected override void OnLayout(LayoutEventArgs e){base.OnLayout(e);Align();}
    protected override void OnDpiChangedAfterParent(EventArgs e){base.OnDpiChangedAfterParent(e);Align();}
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        var r=new Rectangle(1,1,Width-3,Height-3);
        var box=Desk.Night?Desk.soft:Color.White;
        Glass.Pane(g,r,U(11),box,box,edit.Focused?accent:Desk.Night?Color.FromArgb(67,71,84):Color.FromArgb(209,221,232));
        Glass.Glyph(g,"\uE721",U(18),Height/2,U(15),edit.Focused?accent:text);
        if(edit.TextLength!=0)Glass.Glyph(g,"\uE711",Width-U(17),Height/2,U(12),text);
        else{
            if(IsPrompt)TextRenderer.DrawText(g,edit.PlaceholderText,edit.Font,new Rectangle(U(36),0,Width-U(99),Height),text,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            using var font=new Font("Segoe UI",9);
            TextRenderer.DrawText(g,"Ctrl+F",font,new Rectangle(Width-U(56),0,U(48),Height),text,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
        }
    }
}
partial class Desk {
    protected override void OnPaintBackground(PaintEventArgs e)=>DrawSurface(e.Graphics);
    internal void DrawSurface(Graphics g){
        if(ClientSize.IsEmpty)return;
        int U(int v)=>LogicalToDeviceUnits(v);
        var state=g.Save();g.TranslateTransform(AutoScrollPosition.X,AutoScrollPosition.Y);
        var r=new Rectangle(0,0,Math.Max(ClientSize.Width,U(MinWidth)),Math.Max(ClientSize.Height,U(MinHeight)));
        using var bg=new LinearGradientBrush(r,Color.FromArgb(30,58,65),Color.FromArgb(27,32,49),26f);
        bg.InterpolationColors=new ColorBlend{
            Colors=Night?[Color.FromArgb(30,70,77),Color.FromArgb(17,22,35),Color.FromArgb(28,28,49),Color.FromArgb(24,50,56)]:[Color.FromArgb(189,239,232),Color.FromArgb(226,243,251),Color.FromArgb(230,228,251),Color.FromArgb(200,241,243)],
            Positions=[0f,.37f,.76f,1f]};
        g.FillRectangle(bg,r);g.SmoothingMode=SmoothingMode.AntiAlias;
        Glass.Pane(g,new Rectangle(U(12),U(12),U(212),r.Height-U(24)),U(19),Night?Color.FromArgb(210,31,44,51):Color.FromArgb(237,255,255,255),Night?Color.FromArgb(236,28,31,42):Color.FromArgb(191,254,255,255),Night?Color.FromArgb(75,150,198,208):Color.White);
        Glass.Pane(g,new Rectangle(U(238),U(12),r.Width-U(250),r.Height-U(24)),U(19),Night?paper:Color.FromArgb(218,255,255,255),paper,Night?Color.FromArgb(95,96,107,135):Color.White);
        using var divider=new Pen(Color.FromArgb(72,122,157,173),1);
        int y=U(366)+Math.Min(0,r.Height-U(DesignHeight))*7/8;
        g.DrawLine(divider,U(30),y,U(206),y);
        g.DrawLine(divider,U(256),r.Height-U(72),r.Width-U(30),r.Height-U(72));
        g.Restore(state);
    }
}
