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
            BackColor=night?Color.FromArgb(33,33,34):Color.FromArgb(246,250,254);
            ForeColor=night?Color.FromArgb(247,248,250):Color.FromArgb(32,49,68);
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
        readonly Color accent=night?Color.FromArgb(88,225,165):Color.FromArgb(0,151,91);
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
                night?Color.FromArgb(37,38,40):Color.FromArgb(253,254,255),
                night?Color.FromArgb(30,30,31):Color.FromArgb(237,245,250),70f);
            e.Graphics.FillRectangle(brush,r);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){}
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
            using var pen=new Pen(night?Color.FromArgb(90,91,93):Color.FromArgb(202,215,225));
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
                var pressedColor=night?Color.FromArgb(79,85,94):Color.FromArgb(204,227,245);
                using var fill=new SolidBrush(item.Pressed?pressedColor:hotColor);
                using var hot=Round(r,U(7));
                g.FillPath(fill,hot);
            }
            if(item.Tag is not (Choice or int)){
                if(item.Text=="下载全集…"){
                    int cx=U(22),cy=item.Height/2;
                    using var stroke=new Pen(item.Enabled?Desk.accent:Desk.muted,Math.Max(1f,U(1))){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
                    g.DrawLine(stroke,cx,cy-U(7),cx,cy+U(1));
                    g.DrawLines(stroke,new Point[]{new(cx-U(4),cy-U(2)),new(cx,cy+U(2)),new(cx+U(4),cy-U(2))});
                    g.DrawLine(stroke,cx-U(7),cy+U(5),cx+U(7),cy+U(5));
                    g.DrawLine(stroke,cx-U(5),cy+U(8),cx+U(5),cy+U(8));
                    return;
                }
                string glyph=item.Text switch{
                    "退出米库追番" or "退出"=>"\uE7E8",
                    "打开米库追番" or "打开窗口"=>"\uE80F",
                    "缩为小球"=>"\uE73F",
                    "展开悬浮窗"=>"\uE740",
                    "展开详情"=>"\uE70D",
                    "收起详情"=>"\uE70E",
                    "隐藏悬浮窗"=>"\uED1A",
                    "显示悬浮窗"=>"\uE7B3",
                    string t when t.Contains("取消")=>"\uE711",
                    "追番并下最新集"=>"\uE735",
                    "仅下载最新集"=>"\uE896",
                    "追番并选集…"=>"\uE734",
                    "浏览文件夹"=>"\uE8B7",
                    "扫描已有番剧"=>"\uE8FE",
                    string t when t.Contains("追番")=>"\uE734",
                    string t when t.Contains("目录")=>"\uED25",
                    string t when t.Contains("搜索")=>"\uE721",
                    string t when t.Contains("设置")=>"\uE713",
                    string t when t.Contains("暂停")=>"\uE769",
                    string t when t.Contains("播放")||t.Contains("继续")=>"\uE768",
                    string t when t.Contains("下载")=>"\uE896",
                    string t when t.Contains("添加")=>"\uE710",
                    _=>"\uE8A7"};
                var tint=item.Text is "追番并下最新集" or "追番并选集…"
                    ?night?Color.FromArgb(250,194,102):Color.FromArgb(170,98,10)
                    :Desk.accent;
                Glass.Glyph(g,glyph,U(22),item.Height/2,U(15),item.Enabled?tint:Glass.DisabledInk);
                return;
            }
            float x=U(23),y=item.Height/2f,scale=strip.DeviceDpi/96f;
            float radius=6.8f*scale;
            var muted=night?Color.FromArgb(150,154,156):Color.FromArgb(132,149,164);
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
