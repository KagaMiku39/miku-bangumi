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
    // One disabled pair per theme, shared by buttons, switches and menu items.
    internal static Color DisabledFill=>Desk.Night?Color.FromArgb(26,30,29):Color.FromArgb(228,238,235);
    internal static Color DisabledInk=>Desk.Night?Color.FromArgb(136,150,147):Color.FromArgb(88,107,103);
    public static void Pane(Graphics g,Rectangle r,int radius,Color top,Color bottom,Color border){
        if(r.Width<2||r.Height<2)return;
        using var shape=Round(r,radius);
        using var brush=new LinearGradientBrush(r,top,bottom,90f);
        using var edge=new Pen(border,Math.Max(1f,g.DpiX/118));
        g.FillPath(brush,shape);
        if(border.A<255||SystemInformation.HighContrast)g.DrawPath(edge,shape);
    }
    // The brand gradient, left to right. Callers own the returned brush.
    public static LinearGradientBrush Brand(Rectangle r,float shade=0f)=>
        new(r,Mix(Desk.BrandA,Desk.BrandInk,shade),Mix(Desk.BrandB,Desk.BrandInk,shade),25f);
    // The deeper pair, for progress bars that must stay legible on a pale row.
    public static LinearGradientBrush Bar(Rectangle r)=>new(r,Desk.BarA,Desk.BarB,0f);
    public static LinearGradientBrush Glow(Rectangle r)=>new(r,Desk.GlowA,Desk.GlowB,25f);
    // The warning gradient, left to right. Callers own the returned brush.
    public static LinearGradientBrush Danger(Rectangle r,float shade=0f)=>
        new(r,Mix(Desk.DangerA,Desk.DangerInk,shade),Mix(Desk.DangerB,Desk.DangerInk,shade),25f);
    // A filled pane in the warning gradient, for the one destructive action.
    public static void DangerPane(Graphics g,Rectangle r,int radius,Color border,float shade=0f){
        if(r.Width<2||r.Height<2)return;
        using var shape=Round(r,radius);
        using var brush=Danger(r,shade);
        using var edge=new Pen(border,Math.Max(1f,g.DpiX/118));
        g.FillPath(brush,shape);
        if(border.A<255||SystemInformation.HighContrast)g.DrawPath(edge,shape);
    }
    // A filled pane in the brand gradient, for the surfaces that carry white ink.
    public static void BrandPane(Graphics g,Rectangle r,int radius,Color border,float shade=0f){
        if(r.Width<2||r.Height<2)return;
        using var shape=Round(r,radius);
        using var brush=Brand(r,shade);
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
    static extern int SetWindowTheme(IntPtr hwnd,string? style,string? id);
    public static void ScrollColors(Control parent){
        if(SystemInformation.HighContrast)return;
        foreach(Control child in parent.Controls){
            if(child is ShelfPanel or CalendarGrid or ListView or ListBox){
                if(child.IsHandleCreated)ApplyScrollTheme(child);
            }else if(child.HasChildren)ScrollColors(child);
        }
    }
    internal static void ApplyScrollTheme(Control child){
        if(SystemInformation.HighContrast)return;
        // Explorer paints dividers below the last row. Only use it for a visible dark scrollbar on borderless queues.
        string? style=child is QueueList
            ?Desk.Night&&child.ClientSize.Width<child.Width?"DarkMode_Explorer":null
            :Desk.Night?"DarkMode_Explorer":"Explorer";
        SetWindowTheme(child.Handle,style,null);
    }
    static int Ref(Color c)=>c.R|(c.G<<8)|(c.B<<16);
    public static void Material(Form form){
        ScrollColors(form);
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)||SystemInformation.HighContrast)return;
        int dark=Desk.Night?1:0;DwmSetWindowAttribute(form.Handle,20,ref dark,4);
        int rounded=2;DwmSetWindowAttribute(form.Handle,33,ref rounded,4);
        // A solid caption colour at night. Mica is a tinted blur of the desktop,
        // so above a near-black window it reads as a grey band and the caption
        // buttons fade into it. -1 restores the system default for the day theme.
        int caption=Desk.Night?Ref(Desk.paper):-1;DwmSetWindowAttribute(form.Handle,35,ref caption,4);
        int text=Desk.Night?Ref(Desk.ink):-1;DwmSetWindowAttribute(form.Handle,36,ref text,4);
        if(OperatingSystem.IsWindowsVersionAtLeast(10,0,22621)){
            int backdrop=Desk.Night?1:2;DwmSetWindowAttribute(form.Handle,38,ref backdrop,4);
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
    internal string? EpisodeStatus;
    internal bool ShowingDetails;
    bool hot,pressed;
    internal bool Navigation,Quiet,Danger,Outlined;
    internal bool? PrimaryAction,SelectedTab;
    int Season=-1;
    string months="";
    internal void SetQuarter(int index,bool calendar){
        // Only the calendar uses seasonal tints. The library keeps its mint selection.
        Season=calendar?index:-1;
        int start=1+3*index;
        months=calendar?new[]{"一月","四月","七月","十月"}[index]:$"{start}–{start+2}月";
        AccessibleName=$"{Text} {months}";
        Invalidate();
    }
    internal void ResetInteraction(){hot=pressed=false;Invalidate();}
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
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);if(Enabled){hot=true;Invalidate();}}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=pressed=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(Enabled){pressed=true;Invalidate();}}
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
        var bg=!Enabled?Glass.DisabledFill:pressed?Glass.Mix(BackColor,Color.Black,.15f):
            hot?Glass.Mix(BackColor,Desk.Night||BackColor.GetBrightness()<.5f?Color.White:Color.FromArgb(81,199,180),.12f):BackColor;
        var fg=Enabled?ForeColor:Glass.DisabledInk;
        Color border=Glass.Mix(bg,Desk.Night?Color.White:Color.FromArgb(118,146,154),Desk.Night?.065f:.18f);
        if(Enabled&&Outlined&&BackColor==Desk.soft)border=Color.FromArgb(125,Desk.muted);
        if(Focused&&ShowFocusCues)border=Color.FromArgb(230,Desk.accent);
        // The one filled surface carries the 初音绿 → 天蓝 gradient. Its ink is
        // a deep teal rather than white, which is what keeps the button from
        // reading as a glowing interface.
        bool primary=PrimaryAction.HasValue?Enabled&&PrimaryAction.Value:!Navigation&&Season<0&&fg==Color.White;
        // A destructive action wears the warning colour, not the brand one.
        // A disabled control wears the shared disabled fill instead: the pause
        // button has to read as unavailable when there is nothing to pause.
        bool danger=Danger&&Enabled;
        if(danger){
            fg=Color.White;
            border=Focused&&ShowFocusCues?Color.White:Glass.Mix(Color.FromArgb(120,30,44),Color.Black,.2f);
        }
        if(primary&&!danger){
            fg=Desk.BrandInk;
            border=Focused&&ShowFocusCues?Color.FromArgb(255,Desk.BrandInk):Glass.Mix(Desk.BrandInk,Desk.BrandA,.45f);
        }
        if(Season>=0){
            Color tint=Season switch{0=>Color.FromArgb(77,168,236),1=>Color.FromArgb(230,106,146),2=>Color.FromArgb(224,170,38),_=>Color.FromArgb(233,131,47)};
            bool chosen=fg==Color.White;
            fg=Glass.Mix(tint,Desk.Night?Color.White:Color.Black,Desk.Night?.36f:.34f);
            var tone=Glass.Mix(Parent!.BackColor,tint,chosen?.25f:hot?.21f:.115f);
            // The selected ring is thicker than the other borders, so the
            // shape has to sit further in or the outline is cut off by the
            // control edge and the card looks larger than its slot.
            int ring=Math.Max(1,U(2)),pad=ring/2+1;
            var box=new Rectangle(pad,pad,Width-2*pad,Height-2*pad);
            using var shape=Glass.Round(box,U(10));using var fill=new SolidBrush(tone);g.FillPath(fill,shape);
            if(chosen||Focused&&ShowFocusCues){using var outline=new Pen(fg,ring);g.DrawPath(outline,shape);}
        }else if(danger){
            Glass.DangerPane(g,rc,U(10)-1,border,pressed?.22f:hot?.10f:0f);
        }else if(primary){
            Glass.BrandPane(g,rc,U(10)-1,border,pressed?.22f:hot?.10f:0f);
        }else if(!Navigation&&(!Quiet||hot||pressed||Focused&&ShowFocusCues))Glass.Pane(g,rc,U(10)-1,Glass.Mix(bg,Color.White,Desk.Night||bg.GetBrightness()<.5f?.022f:.5f),Glass.Mix(bg,Color.Black,.015f),border);
        if(Navigation){
            // A disabled navigation button answers neither hover nor press and
            // keeps the shared disabled ink; a pressed one darkens its fill.
            bool active=Enabled&&(SelectedTab??ForeColor==Color.White);
            fg=!Enabled?Glass.DisabledInk:active?Desk.accent:hot?Desk.ink:Desk.muted;
            if(Enabled&&(active||hot||pressed||Focused&&ShowFocusCues)){
                Color fill=active?Desk.mint:Desk.soft;
                if(pressed)fill=Glass.Mix(fill,Desk.Night?Color.White:Color.Black,.12f);
                Glass.Pane(g,rc,U(11),fill,fill,fill);
            }
            if(active&&SelectedTab==true){
                using var marker=new SolidBrush(fg);
                g.FillRectangle(marker,U(4),Height/4,U(3),Height/2);
            }
            if(Symbol!="")Glass.Glyph(g,Symbol,U(25),Height/2,U(17),fg);
            TextRenderer.DrawText(g,Text,Font,new Rectangle(U(46),0,Width-U(50),Height),fg,
                TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
            return;
        }
        const TextFormatFlags flags=TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.PreserveGraphicsClipping;
        if(EpisodeStatus!=null){
            if(ShowingDetails){
                var box=Rectangle.Inflate(rc,-U(1),-U(1));
                using var ring=Glass.Round(box,U(9));
                using var pen=new Pen(Desk.accent,U(2));
                g.DrawPath(pen,ring);
            }
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(rc,-U(4),-U(3)),fg,bg);
            rc.Height/=2;
            TextRenderer.DrawText(g,Text,Font,rc,fg,flags|TextFormatFlags.EndEllipsis);
            rc.Y+=rc.Height;
            using var small=new Font(Font.FontFamily,9);
            TextRenderer.DrawText(g,EpisodeStatus,small,rc,fg,flags|TextFormatFlags.EndEllipsis);
            return;
        }
        if(months.Length>0){DrawQuarter(g,fg,flags);return;}
        if(Symbol!=""){
            int w=TextRenderer.MeasureText(g,Text,Font,Size.Empty,flags).Width;
            if(Text.Length==0||w+U(26)<Width){
                Glass.Glyph(g,Symbol,Text.Length==0?Width/2:(Width-w-U(7))/2,Height/2,U(15),!Enabled||primary||fg==Color.White||Navigation?fg:Symbol is "\uE8F8" or "\uE769"?ForeColor:Desk.accent);
                rc.X+=U(21);rc.Width-=U(21);
            }
        }
        if(Text.Length!=0)TextRenderer.DrawText(g,Text,Font,rc,fg,flags);
    }
    void DrawSeason(Graphics g,Color color,int center){
        var saved=g.Save();
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TranslateTransform(center,Height/2f);
        float scale=LogicalToDeviceUnits(20)/20f;
        g.ScaleTransform(scale,scale);
        using var pen=new Pen(color,1.65f){LineJoin=System.Drawing.Drawing2D.LineJoin.Round,
            StartCap=System.Drawing.Drawing2D.LineCap.Round,EndCap=System.Drawing.Drawing2D.LineCap.Round};
        if(Season==3){
            g.DrawPolygon(pen,new Point[]{new(0,-9),new(3,-4),new(5,-6),new(4,0),new(9,-2),
                new(8,1),new(9,2),new(4,5),new(5,7),new(0,6),new(-5,7),new(-4,5),
                new(-9,2),new(-8,1),new(-9,-2),new(-4,0),new(-5,-6),new(-3,-4)});
            g.DrawLine(pen,0,3,0,9);
        }else{
            int count=Season==0?6:Season==1?5:8;
            if(Season==2)g.DrawEllipse(pen,-4,-4,8,8);
            for(int i=0;i<count;i++){
                if(Season==0){
                    g.DrawLine(pen,0,0,0,-9);
                    g.DrawLines(pen,new Point[]{new(-2,-7),new(0,-5),new(2,-7)});
                }else if(Season==1)g.DrawEllipse(pen,-3,-9,6,7);
                else g.DrawLine(pen,0,-7,0,-9);
                g.RotateTransform(360f/count);
            }
        }
        g.Restore(saved);
    }
    void DrawQuarter(Graphics g,Color fg,TextFormatFlags flags){
        int U(int n)=>LogicalToDeviceUnits(n);
        bool calendar=Season>=0;
        using var title=new Font(Font.FontFamily,U(calendar?16:13),FontStyle.Bold,GraphicsUnit.Pixel);
        using var hint=new Font(Font.FontFamily,U(calendar?14:12),FontStyle.Regular,GraphicsUnit.Pixel);
        int name=TextRenderer.MeasureText(g,"秋季",title,Size.Empty,flags).Width;
        int range=TextRenderer.MeasureText(g,calendar?"十月":"10–12月",hint,Size.Empty,flags).Width;
        int gap=U(calendar?6:5),icon=calendar?U(28):0;
        bool stacked=Width<icon+name+gap+range+U(12);
        int textWidth=stacked?Math.Max(name,range):name+gap+range;
        int x=(Width-textWidth+icon)/2;
        if(calendar)DrawSeason(g,fg,x-U(18));
        var label=stacked?new Rectangle(x,U(2),textWidth,Height/2):
            new Rectangle(x,0,name,Height);
        var detail=stacked?new Rectangle(x,Height/2,textWidth,Height/2-U(2)):
            new Rectangle(x+name+gap,0,range,Height);
        var secondary=Enabled?Glass.Mix(Desk.muted,Desk.ink,.32f):fg;
        TextRenderer.DrawText(g,Text,title,label,Season>=0?Glass.Mix(fg,Desk.ink,.32f):fg,flags);
        TextRenderer.DrawText(g,months,hint,detail,secondary,flags);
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
// The playback dialog's cover uses the library card's own artwork geometry, so
// the frame hugs the picture and its corners match the shelf instead of
// letterboxing the picture into a square box with bars.
sealed class CoverCard:Control {
    public Image? Cover;
    public CoverCard(){
        DoubleBuffered=true;ResizeRedraw=true;TabStop=false;
        SetStyle(ControlStyles.SupportsTransparentBackColor|ControlStyles.AllPaintingInWmPaint|
            ControlStyles.OptimizedDoubleBuffer,true);
        BackColor=Color.Transparent;
    }
    protected override void OnPaint(PaintEventArgs e){
        int U(int n)=>LogicalToDeviceUnits(n);
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        var slot=ClientRectangle;
        if(slot.Width<2||slot.Height<2)return;
        var area=Poster.ArtBounds(slot,Cover?.Size??Size.Empty);
        int radius=Math.Min(U(16),Math.Min(area.Width,area.Height)/2);
        using var path=new GraphicsPath();
        if(radius>0)path.AddRoundedRectangle(area,new Size(radius,radius));else path.AddRectangle(area);
        using var fill=new SolidBrush(Cover==null?Desk.soft:Parent?.BackColor??BackColor);
        g.FillPath(fill,path);
        if(Cover is not {} art)return;
        var state=g.Save();g.SetClip(path);
        g.DrawImage(art,area);
        g.Restore(state);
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
            // The placeholder is painted by this field, so a re-align has to
            // repaint it. A page switch changes the placeholder text and used
            // to leave the previous page's words on screen until something
            // else repainted the field.
            Invalidate();
        }finally{arranging=false;}
    }
    protected override void OnLayout(LayoutEventArgs e){base.OnLayout(e);Align();}
    protected override void OnDpiChangedAfterParent(EventArgs e){base.OnDpiChangedAfterParent(e);Align();}
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        var r=new Rectangle(1,1,Width-3,Height-3);
        var box=Desk.Night?Desk.soft:Color.White;
        Glass.Pane(g,r,U(11),box,box,edit.Focused?accent:Desk.Night?Color.FromArgb(44,54,53):Color.FromArgb(204,224,216));
        // The magnifier and the clear mark always wear the accent. Only the
        // focused field used to be tinted, which made one search box look
        // coloured and the next one grey.
        Glass.Glyph(g,"\uE721",U(18),Height/2,U(15),accent);
        if(edit.TextLength!=0)Glass.Glyph(g,"\uE711",Width-U(17),Height/2,U(12),accent);
        else{
            if(IsPrompt)TextRenderer.DrawText(g,edit.PlaceholderText,edit.Font,new Rectangle(U(36),0,Width-U(Width<U(180)?45:99),Height),text,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            if(Width<U(180))return;
            using var font=new Font("Segoe UI",9);
            TextRenderer.DrawText(g,"Ctrl+F",font,new Rectangle(Width-U(56),0,U(48),Height),text,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
        }
    }
}
partial class Desk {
    protected override void OnPaintBackground(PaintEventArgs e)=>DrawSurface(e.Graphics);
    internal void DrawSurface(Graphics g){
        int U(int v)=>LogicalToDeviceUnits(v);
        var state=g.Save();g.TranslateTransform(AutoScrollPosition.X,AutoScrollPosition.Y);
        var r=new Rectangle(0,0,Math.Max(ClientSize.Width,U(MinWidth)),Math.Max(ClientSize.Height,U(MinHeight)));
        using var canvas=new SolidBrush(paper);
        g.FillRectangle(canvas,r);
        using var divider=new Pen(Glass.Mix(paper,muted,.24f),Math.Max(1,U(1)));
        using var strip=new SolidBrush(Night?Color.FromArgb(16,18,19):Glass.Mix(paper,soft,.75f));
        g.FillRectangle(strip,0,0,U(193),r.Height);
        g.DrawLine(divider,U(193),0,U(193),r.Height);
        int split=U(347)+Math.Min(0,r.Height-U(DesignHeight))*3/4+Math.Max(0,r.Height-U(DesignHeight))/3;
        g.DrawLine(divider,U(17),split,U(176),split);
        g.DrawLine(divider,U(17),r.Height-U(SwitchGroupBottomOffset+6),U(176),r.Height-U(SwitchGroupBottomOffset+6));
        g.DrawLine(divider,U(213),U(65),r.Width-U(22),U(65));
        g.Restore(state);
    }
}
