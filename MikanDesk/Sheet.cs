using System.Drawing.Drawing2D;

partial class Desk {
    // Keep native focus, accessibility and keyboard behaviour for toggles.
    sealed class SwitchBox:CheckBox {
        public SwitchBox(){
            AutoSize=false;Cursor=Cursors.Hand;DoubleBuffered=true;
            SetStyle(ControlStyles.UserPaint|ControlStyles.ResizeRedraw|ControlStyles.AllPaintingInWmPaint,true);
        }
        bool hot;
        protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);if(Enabled){hot=true;Invalidate();}}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            if(SystemInformation.HighContrast){base.OnPaint(e);return;}
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int U(int v)=>LogicalToDeviceUnits(v);
            bool sidebar=Parent is Desk;
            // Owner-drawn CheckBox skips its native background. Always repaint the
            // complete buffer, including the label and antialiased track corners.
            if(Parent is Desk desk){
                var saved=g.Save();
                g.TranslateTransform(-Left,-Top);
                desk.DrawSurface(g);
                g.Restore(saved);
            }else g.Clear(Parent?.BackColor??BackColor);
            var box=new Rectangle(sidebar?Width-U(34):1,(Height-U(18))/2,U(32),U(18));
            var color=!Enabled?Glass.DisabledFill:Checked?aqua:Glass.Mix(soft,muted,.44f);
            // Hover is a low-emphasis tint on the track only; a disabled switch ignores it.
            if(Enabled&&hot)color=Glass.Mix(color,Night?Color.White:Color.Black,.08f);
            Glass.Pane(g,box,U(9),color,color,color);
            int side=U(14);
            int knob=CheckState==CheckState.Indeterminate?box.X+(box.Width-side)/2:Checked?box.Right-side-U(2):box.Left+U(2);
            g.FillEllipse(Brushes.White,knob,box.Top+U(2),side,side);
            TextRenderer.DrawText(g,Text,Font,new Rectangle(sidebar?0:U(41),0,Width-U(41),Height),Enabled?ForeColor:Glass.DisabledInk,
                TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle,ink,BackColor);
        }
    }

    sealed class Sheet:Form {
        public Sheet(){DoubleBuffered=true;ResizeRedraw=true;}
        internal void Header(){
            const int height=48;
            ClientSize=new Size(ClientSize.Width,ClientSize.Height+height);
            foreach(Control c in Controls)c.Top+=height;
            var caption=Say(this,Text,22,7,ClientSize.Width-90,38,true);
            caption.ForeColor=accent;
            // An opaque label would paint over the frosted band behind it.
            caption.BackColor=Color.Transparent;
            Point down=default;
            caption.MouseDown+=(_,e)=>{if(e.Button==MouseButtons.Left)down=e.Location;};
            caption.MouseMove+=(_,e)=>{
                if(e.Button==MouseButtons.Left&&caption.Capture)Location=new Point(Left+e.X-down.X,Top+e.Y-down.Y);
            };
            var close=Command(this,"",ClientSize.Width-54,9,32,Close);
            close.PrimaryAction=false;
            close.Symbol="\uE711";close.Height=32;close.AccessibleName="关闭";close.TabStop=false;
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            int U(int v)=>LogicalToDeviceUnits(v);
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            using var pen=new Pen(Glass.Mix(paper,muted,.32f),Math.Max(1,U(1)));
            using var border=Glass.Round(new Rectangle(0,0,Width-1,Height-1),U(10));
            g.DrawPath(pen,border);
            g.DrawLine(pen,U(22),U(48),Width-U(22),U(48));
        }
    }

    sealed class ChoiceBar:Panel {
        readonly List<SoftButton> buttons=[];
        int index=-1;
        internal event EventHandler? SelectedIndexChanged;
        [System.ComponentModel.DefaultValue(-1)]
        internal int SelectedIndex{
            get=>index;
            set{
                if(index==value)return;
                index=value;
                for(int i=0;i<buttons.Count;i++){
                    buttons[i].BackColor=i==value?aqua:soft;
                    buttons[i].ForeColor=i==value?Color.White:ink;
                    if(buttons[i].Navigation)buttons[i].SelectedTab=i==value;
                }
                SelectedIndexChanged?.Invoke(this,EventArgs.Empty);
            }
        }
        internal void Primary(Font strong,string[]? icons=null){
            icons??=["\uE713","\uE896","\uE74C"];
            for(int i=0;i<buttons.Count;i++){
                buttons[i].Font=strong;
                buttons[i].Symbol=icons[i];
                buttons[i].Navigation=true;
                buttons[i].SelectedTab=i==index;
            }
        }
        // Same glyphs and weight as Primary, but the ordinary button style:
        // an unselected segment keeps its own fill instead of dropping to the
        // page behind it, so every bar in one dialog reads the same way.
        internal void Icons(Font strong,string[] icons){
            for(int i=0;i<buttons.Count;i++){
                buttons[i].Font=strong;
                buttons[i].Symbol=icons[i];
            }
        }
        internal ChoiceBar(string name,int selected,params string[] options){
            AccessibleName=name;DoubleBuffered=true;
            foreach(var option in options){
                int n=buttons.Count;
                buttons.Add(Command(this,option,0,0,40,()=>SelectedIndex=n));
            }
            SizeChanged+=(_,_)=>Arrange();
            DpiChangedAfterParent+=(_,_)=>Arrange();
            SelectedIndex=selected;
        }
        protected override void OnLayout(LayoutEventArgs levent){base.OnLayout(levent);Arrange();}
        internal void Arrange(){
            int gap=LogicalToDeviceUnits(6),n=buttons.Count;
            for(int i=0;i<n;i++){
                int left=i*(Width+gap)/n;
                buttons[i].SetBounds(left,0,(i+1)*(Width+gap)/n-gap-left,Height);
            }
        }
    }
}
