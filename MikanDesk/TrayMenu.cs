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
            Opacity=.975;
        }
        void ApplyPalette(){
            bool night=Desk.Night;
            if(dark==night)return;
            dark=night;
            Renderer=new TrayRenderer(night);
            BackColor=night?Color.FromArgb(32,40,44):Color.FromArgb(246,251,251);
            ForeColor=night?Color.FromArgb(238,248,248):Color.FromArgb(26,48,56);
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
        readonly Color quiet=Desk.muted;
        internal enum Tone { Accent, Amber, Rose, Quiet }
        // One glyph and one ink per entry, so two actions that both say
        // "download" never share an icon. An empty glyph is drawn by hand.
        // Unknown text keeps a neutral glyph.
        internal static (string Glyph,Tone Ink) Mark(string text){
            string key=string.Join(' ',text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));
            return key switch{
                "打开米库追番" or "打开窗口"=>("\uE80F",Tone.Quiet),
                "显示悬浮窗"=>("\uE7B3",Tone.Accent),
                "隐藏悬浮窗"=>("\uED1A",Tone.Quiet),
                "缩为小球"=>("\uE73F",Tone.Accent),
                "展开悬浮窗"=>("\uE740",Tone.Accent),
                "展开详情"=>("\uE70D",Tone.Accent),
                "收起详情"=>("\uE70E",Tone.Accent),
                "下载目录" or "打开目录" or "打开下载目录"=>("\uED25",Tone.Quiet),
                "浏览文件夹"=>("\uE8B7",Tone.Quiet),
                "修改下载路径…"=>("\uE74E",Tone.Quiet),
                "扫描已有番剧"=>("\uE8FE",Tone.Quiet),
                "添加磁链…"=>("\uE710",Tone.Accent),
                "动漫花园"=>("\uE774",Tone.Accent),
                "设置"=>("\uE713",Tone.Quiet),
                "退出米库追番" or "退出"=>("\uE7E8",Tone.Rose),
                "播放 Enter"=>("\uE768",Tone.Accent),
                "继续所选"=>("\uE761",Tone.Accent),
                "暂停所选"=>("\uE769",Tone.Quiet),
                "外部下载…"=>("\uE8A7",Tone.Accent),
                "换下载器…"=>("\uE8AB",Tone.Accent),
                "复制原目录"=>("\uE8C8",Tone.Quiet),
                "选集下载…"=>("\uE71D",Tone.Accent),
                "仅此番下载计划…"=>("\uE787",Tone.Accent),
                "下载全集…"=>("",Tone.Accent),
                "取消追番"=>("\uE8F8",Tone.Rose),
                "追番并下最新集"=>("\uE735",Tone.Amber),
                "仅下载最新集"=>("\uE896",Tone.Accent),
                "追番并选集…"=>("\uE728",Tone.Amber),
                "Bangumi 搜索"=>("\uE721",Tone.Quiet),
                _=>("\uE8A7",Tone.Quiet)};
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
            using var brush=new LinearGradientBrush(r,
                night?Color.FromArgb(34,42,46):Color.FromArgb(251,253,253),
                night?Color.FromArgb(27,34,38):Color.FromArgb(233,244,244),70f);
            e.Graphics.FillRectangle(brush,r);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){}
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
            using var pen=new Pen(night?Color.FromArgb(78,92,96):Color.FromArgb(198,218,218));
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
                var pressedColor=night?Color.FromArgb(66,82,88):Color.FromArgb(203,230,230);
                using var fill=new SolidBrush(item.Pressed?pressedColor:hotColor);
                using var hot=Round(r,U(7));
                g.FillPath(fill,hot);
            }
            if(item.Tag is not (Choice or int)){
                var (glyph,tone)=Mark(item.Text??"");
                var tint=tone switch{Tone.Amber=>amber,Tone.Rose=>rose,Tone.Quiet=>quiet,_=>Desk.accent};
                if(!item.Enabled)tint=Glass.DisabledInk;
                if(glyph.Length==0){
                    // The whole-season entry draws an arrow landing in a full tray.
                    int cx=U(22),cy=item.Height/2;
                    using var stroke=new Pen(tint,Math.Max(1f,U(1))){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
                    g.DrawLine(stroke,cx,cy-U(7),cx,cy+U(1));
                    g.DrawLines(stroke,new Point[]{new(cx-U(4),cy-U(2)),new(cx,cy+U(2)),new(cx+U(4),cy-U(2))});
                    g.DrawLine(stroke,cx-U(7),cy+U(5),cx+U(7),cy+U(5));
                    g.DrawLine(stroke,cx-U(5),cy+U(8),cx+U(5),cy+U(8));
                    return;
                }
                Glass.Glyph(g,glyph,U(22),item.Height/2,U(15),tint);
                return;
            }
            float x=U(23),y=item.Height/2f,scale=strip.DeviceDpi/96f;
            float radius=6.8f*scale;
            var muted=night?Color.FromArgb(146,168,172):Color.FromArgb(116,140,148);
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
