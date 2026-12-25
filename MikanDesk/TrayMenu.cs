using System.ComponentModel;
using System.Drawing.Drawing2D;

partial class Desk {
    void ExitMiku(){quit=true;Close();}
    private ContextMenuStrip CreateTrayMenu(){
        var menu=new TrayStrip();
        ToolStripMenuItem Add(string label,Action action,Choice? mode=null){
            var item=new ToolStripMenuItem(label){Tag=mode};
            item.Click+=(_,_)=>action();
            menu.Items.Add(item);
            return item;
        }
        Add("打开窗口",Display);
        var floating=Add("显示悬浮窗",()=>ShowBall(!prefs.Floating));
        menu.Items.Add(new ToolStripSeparator());
        Add("自动",()=>Change(config with{Choice=Choice.Auto}),Choice.Auto);
        Add("限速",()=>Change(config with{Choice=Choice.Quiet}),Choice.Quiet);
        Add("全速",()=>Change(config with{Choice=Choice.Fast}),Choice.Fast);
        menu.Items.Add(new ToolStripSeparator());
        Add("下载目录",()=>Open(Host.Root));
        Add("添加磁链…",()=>{Display();AddDownloadDialog();});
        Add("动漫花园",OpenDmhy);
        Add("设置",Settings);
        Add("退出",ExitMiku);
        void RefreshItems(){
            floating.Text=prefs.Floating?"隐藏悬浮窗":"显示悬浮窗";
            foreach(var item in menu.Items.OfType<ToolStripMenuItem>())
                if(item.Tag is Choice mode)item.Checked=mode==config.Choice;
        }
        RefreshItems();
        menu.PrepareLayout();
        menu.Opening+=(_,_)=>RefreshItems();
        Disposed+=(_,_)=>menu.Dispose();
        return menu;
    }

    // Retain the native menu's keyboard navigation, dismissal, and checked states.
    internal sealed class TrayStrip:ContextMenuStrip {
        readonly Font face=new("Microsoft YaHei UI",9.5f);
        readonly bool highContrast=SystemInformation.HighContrast;
        bool? dark;
        public TrayStrip(){
            AccessibleName="米库追番";
            ShowImageMargin=false;
            ShowCheckMargin=highContrast;
            Font=face;
            if(highContrast){Region=null;Renderer=new ToolStripSystemRenderer();return;}
            ApplyPalette();
        }
        void ApplyPalette(){
            bool night=Desk.Night;
            if(dark==night)return;
            dark=night;
            Renderer=new TrayRenderer(night);
            BackColor=night?Color.FromArgb(30,31,33):Color.FromArgb(246,251,251);
            ForeColor=night?Color.FromArgb(238,248,248):Color.FromArgb(26,48,56);
            // The panel is a layered window, so the only translucency it can
            // show is the window opacity. Everything drawn inside fades by the
            // same factor, so the label keeps its contrast against the panel.
            Opacity=Frost.Enabled?Frost.Surface:1;
        }
        protected override void OnOpening(CancelEventArgs e){
            base.OnOpening(e);
            if(!e.Cancel)PrepareLayout();
        }
        public void PrepareLayout(){
            if(highContrast)return;
            int U(int v)=>LogicalToDeviceUnits(v);
            SuspendLayout();
            ApplyPalette();
            AutoSize=false;
            int height=0;
            int width=Math.Max(U(168),Items.Cast<ToolStripItem>().Max(i=>TextRenderer.MeasureText(i.Text,Font).Width)+U(62));
            foreach(ToolStripItem item in Items){
                item.AutoSize=false;
                item.Margin=new Padding(0,item==Items[0]?U(7):0,0,item==Items[Items.Count-1]?U(7):0);
                item.Size=new Size(width,item is ToolStripSeparator?U(11):Math.Max(U(35),Font.Height+U(6)));
                height+=item.Height+item.Margin.Vertical;
            }
            Size=new Size(width,height+Padding.Vertical);
            ResumeLayout(true);
            ClipCorners();
        }
        protected override void OnSizeChanged(EventArgs e){
            base.OnSizeChanged(e);
            ClipCorners();
        }
        void ClipCorners(){
            if(highContrast||ClientSize.Width<2||ClientSize.Height<2)return;
            using var outline=TrayRenderer.Round(ClientRectangle,LogicalToDeviceUnits(14));
            var old=Region;Region=new Region(outline);old?.Dispose();
        }
        protected override void Dispose(bool disposing){
            base.Dispose(disposing);
            if(disposing)face.Dispose();
        }
    }

    sealed class TrayRenderer(bool night):ToolStripRenderer {
        readonly Color accent=night?Color.FromArgb(96,224,208):Color.FromArgb(0,140,150);
        readonly Color amber=night?Color.FromArgb(250,194,102):Color.FromArgb(170,98,10);
        readonly Color rose=Desk.pink;
        // A mid grey rather than the palette's muted ink: on a dark panel the
        // lighter grey reads as white next to the coloured marks.
        readonly Color quiet=night?Color.FromArgb(128,133,136):Desk.muted;
        readonly Color sky=night?Color.FromArgb(104,190,238):Color.FromArgb(43,179,224);
        internal enum Tone { Accent, Amber, Rose, Quiet, Sky }
        // 同一族共用一个形状，也共用一个颜色。族内只靠实心或描边、以及
        // 图形细节区分。这与新番表那颗收藏星的做法一致：实心与描边只是
        // 填充不同，图形是同一个。Glyph 为 ~ 表示手绘的统一下载箭头。
        internal readonly record struct MenuMark(string Glyph,Tone Ink,bool Solid=false,int Bars=0);
        internal static MenuMark Mark(string text){
            string key=string.Join(' ',text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));
            return key switch{
                // 追番：一颗星星，实心与描边只是填充不同。
                "追番并下最新集"=>new("\uE735",Tone.Amber,true),
                "追番并选集…"=>new("\uE734",Tone.Amber),
                // 下载：同一个箭头、同一个蓝色。条目之间只靠实心或描边、
                // 以及下面那几道短线区分，不靠颜色。同一个菜单里出现的两条
                // 下载条目，在这两个维度上都要不同，否则分不清。
                "仅下载最新集"=>new("~",Tone.Sky,true,1),
                "下载全集…"=>new("~",Tone.Sky,false,2),
                "选集下载…"=>new("~",Tone.Sky,false),
                "仅此番下载计划…"=>new("~",Tone.Sky,true,2),
                "外部下载…"=>new("~",Tone.Sky,false,1),
                "下载目录" or "打开下载目录"=>new("~",Tone.Sky,true),
                // 其余按动作本身取图形。
                "打开米库追番" or "打开窗口"=>new("\uE80F",Tone.Quiet),
                "显示悬浮窗"=>new("\uE7B3",Tone.Accent),
                "隐藏悬浮窗"=>new("\uED1A",Tone.Quiet),
                "缩为小球"=>new("\uE73F",Tone.Accent),
                "展开悬浮窗"=>new("\uE740",Tone.Accent),
                "展开详情"=>new("\uE70D",Tone.Accent),
                "收起详情"=>new("\uE70E",Tone.Accent),
                "打开目录"=>new("\uED25",Tone.Quiet),
                "浏览文件夹"=>new("\uE8B7",Tone.Quiet),
                "修改下载路径…"=>new("\uE8B7",Tone.Accent),
                "扫描已有番剧"=>new("\uE8FE",Tone.Quiet),
                "添加磁链…"=>new("\uE710",Tone.Accent),
                "动漫花园"=>new("\uE774",Tone.Accent),
                "设置"=>new("\uE713",Tone.Quiet),
                "退出米库追番" or "退出"=>new("\uE7E8",Tone.Rose),
                "播放 Enter"=>new("\uE768",Tone.Accent),
                "继续所选"=>new("\uE761",Tone.Accent),
                "暂停所选"=>new("\uE769",Tone.Quiet),
                "换下载器…"=>new("\uE8AB",Tone.Accent),
                "复制原目录"=>new("\uE8C8",Tone.Quiet),
                "取消追番"=>new("\uE8F8",Tone.Rose),
                "Bangumi 搜索"=>new("\uE721",Tone.Quiet),
                _=>new("\uE8A7",Tone.Quiet)};
        }
        Color Ink(Tone tone)=>tone switch{
            Tone.Amber=>amber,Tone.Rose=>rose,Tone.Quiet=>quiet,Tone.Sky=>sky,_=>accent};
        // 统一下载箭头。族内所有条目画的是同一个形状、同一个颜色，只有
        // 实心或描边、以及下面那几道短线不同。
        static void DrawDownload(Graphics g,float cx,float cy,float em,Color ink,bool solid,int bars){
            float s=em/2f;
            using var pen=new Pen(ink,Math.Max(1f,em/11f)){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
            if(solid){
                using var thick=new Pen(ink,Math.Max(1.6f,em/6f)){StartCap=LineCap.Round};
                g.DrawLine(thick,cx,cy-s*.86f,cx,cy-s*.1f);
                using var brush=new SolidBrush(ink);
                g.FillPolygon(brush,new PointF[]{new(cx-s*.46f,cy-s*.32f),new(cx+s*.46f,cy-s*.32f),new(cx,cy+s*.22f)});
            }else{
                g.DrawLine(pen,cx,cy-s*.86f,cx,cy-s*.08f);
                g.DrawLines(pen,new PointF[]{new(cx-s*.4f,cy-s*.36f),new(cx,cy+s*.04f),new(cx+s*.4f,cy-s*.36f)});
            }
            float tray=cy+s*.62f;
            if(bars==0)g.DrawLine(pen,cx-s*.56f,tray,cx+s*.56f,tray);
            else if(bars==1)g.DrawLine(pen,cx-s*.3f,tray,cx+s*.3f,tray);
            else{
                g.DrawLine(pen,cx-s*.36f,tray,cx+s*.36f,tray);
                g.DrawLine(pen,cx-s*.36f,tray+s*.26f,cx+s*.36f,tray+s*.26f);
            }
        }
        public static GraphicsPath Round(Rectangle bounds,int r){
            var path=new GraphicsPath();
            int radius=Math.Max(1,Math.Min(r,Math.Min(bounds.Width,bounds.Height)/2));
            path.AddRoundedRectangle(bounds,new Size(2*radius,2*radius));
            return path;
        }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){
            var r=e.ToolStrip.ClientRectangle;
            if(r.Width<2||r.Height<2)return;
            // Frosted panel: a cool gradient, a fine grain and a sheen along
            // the top edge that catches the light.
            using var brush=new LinearGradientBrush(r,
                night?Color.FromArgb(34,36,39):Color.FromArgb(251,253,253),
                night?Color.FromArgb(28,30,33):Color.FromArgb(233,244,244),70f);
            e.Graphics.FillRectangle(brush,r);
            Frost.Grain(e.Graphics,r,night?5:6);
            int sheen=Math.Max(1,r.Height/3);
            using var light=new LinearGradientBrush(new Rectangle(r.X,r.Y,r.Width,sheen),
                Color.FromArgb(night?26:64,Color.White),Color.FromArgb(0,Color.White),90f);
            e.Graphics.FillRectangle(light,new Rectangle(r.X,r.Y,r.Width,sheen));
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
            if(e.ToolStrip is not { } strip)return;
            var r=strip.ClientRectangle;
            if(r.Width<2||r.Height<2)return;
            // The hairline follows the rounded outline the panel is clipped to,
            // so the edge reads as glass rather than as a flat sheet.
            int U(int v)=>strip.LogicalToDeviceUnits(v);
            // The panel is clipped to this same outline, so a stroke drawn on
            // it loses its outer half and reads as a faint ghost. Inset by one
            // pixel and the whole stroke survives.
            using var path=Round(new Rectangle(1,1,r.Width-2,r.Height-2),U(14));
            using var pen=new Pen(night?Color.FromArgb(52,55,58):Color.FromArgb(96,178,180),1f);
            e.Graphics.DrawPath(pen,path);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
            using var pen=new Pen(night?Color.FromArgb(48,51,54):Color.FromArgb(198,218,218));
            e.Graphics.DrawLine(pen,0,e.Item.Height/2,e.Item.Width,e.Item.Height/2);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
            if(e.Item is not ToolStripMenuItem item||e.ToolStrip is not { } strip)return;
            int U(int v)=>strip.LogicalToDeviceUnits(v);
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            // A checked weekday is the current filter; keep its row tinted after
            // the mouse moves away so the expanded menu still shows what is selected.
            bool checkedChoice=item.Checked&&item.Tag is int;
            if(item.Enabled&&(item.Selected||item.Pressed||checkedChoice)){
                var r=new Rectangle(U(5),0,item.Width-U(10),item.Height);
                var hotColor=Desk.mint;
                var pressedColor=night?Color.FromArgb(44,47,50):Color.FromArgb(203,230,230);
                using var fill=new SolidBrush(item.Pressed?pressedColor:hotColor);
                using var hot=Round(r,U(7));
                g.FillPath(fill,hot);
            }
            if(item.Tag is not (Choice or int)){
                var mark=Mark(item.Text??"");
                var tint=item.Enabled?Ink(mark.Ink):Glass.DisabledInk;
                if(mark.Glyph=="~"){
                    DrawDownload(g,U(22),item.Height/2,U(15),tint,mark.Solid,mark.Bars);
                    return;
                }
                Glass.Glyph(g,mark.Glyph,U(22),item.Height/2,U(15),tint);
                return;
            }
            float x=U(23),y=item.Height/2f,scale=strip.DeviceDpi/96f;
            float radius=6.8f*scale;
            var muted=night?Color.FromArgb(110,116,120):Color.FromArgb(116,140,148);
            using var edge=new Pen(item.Checked?accent:muted,1.75f*scale);
            g.DrawEllipse(edge,x-radius,y-radius,2*radius,2*radius);
            if(!item.Checked)return;
            using var center=new SolidBrush(accent);
            float dot=3.8f*scale;
            g.FillEllipse(center,x-dot,y-dot,2*dot,2*dot);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
            if(e.ToolStrip is not { } strip)return;
            int left=strip.LogicalToDeviceUnits(42);
            var r=new Rectangle(left,0,e.Item.Width-left-strip.LogicalToDeviceUnits(10),e.Item.Height);
            TextRenderer.DrawText(e.Graphics,e.Text,e.Item.Font,r,e.Item.Enabled?strip.ForeColor:Glass.DisabledInk,
                TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|
                TextFormatFlags.VerticalCenter|TextFormatFlags.PreserveGraphicsClipping);
        }
    }
}
