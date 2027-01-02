// Native selection, paste, IME and undo stay in the single-line editor.
sealed class CollectionField:Panel {
    internal readonly TextBox Edit;
    bool invalid;
    internal bool HasError=>invalid;
    bool Prompt=>Edit.TextLength==0&&!Edit.Focused;
    internal CollectionField(string name,string prompt,int limit){
        DoubleBuffered=true;ResizeRedraw=true;
        Edit=new(){AccessibleName=name,PlaceholderText=prompt,MaxLength=limit,
            BorderStyle=BorderStyle.None,ForeColor=Desk.ink,BackColor=Desk.soft};
        Edit.GotFocus+=(_,_)=>RefreshEdit();
        Edit.LostFocus+=(_,_)=>RefreshEdit();
        Edit.EnabledChanged+=(_,_)=>{Edit.BackColor=Edit.Enabled?Desk.soft:Glass.DisabledFill;Invalidate();};
        Edit.TextChanged+=(_,_)=>{invalid=false;RefreshEdit();};
        MouseDown+=(_,_)=>Edit.Focus();
        Controls.Add(Edit);
    }
    void RefreshEdit(){PerformLayout();Invalidate();}
    internal void ClearError(){invalid=false;Invalidate();}
    internal void Error(){invalid=true;Invalidate();Edit.Focus();}
    protected override void OnLayout(LayoutEventArgs e){
        base.OnLayout(e);
        if(Edit==null)return;
        int pad=LogicalToDeviceUnits(12),h=Edit.PreferredHeight;
        Edit.SetBounds(pad,(Height-h)/2,Prompt?1:Math.Max(1,Width-2*pad),h);
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        var g=e.Graphics;
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var box=new Rectangle(2,2,Width-5,Height-5);
        if(box.Width<2||box.Height<2)return;
        using var shape=Glass.Round(box,LogicalToDeviceUnits(10));
        using var fill=new SolidBrush(Edit.BackColor);
        var edge=invalid?Desk.DangerA:Edit.Focused?Desk.accent:Glass.Mix(Desk.soft,Desk.muted,.68f);
        using var pen=new Pen(edge,Math.Max(1,LogicalToDeviceUnits(invalid||Edit.Focused?2:1)));
        g.FillPath(fill,shape);g.DrawPath(pen,shape);
        if(Prompt){
            int pad=LogicalToDeviceUnits(14);
            TextRenderer.DrawText(g,Edit.PlaceholderText,Edit.Font,new Rectangle(pad,0,Width-2*pad,Height),
                Edit.Enabled?Glass.Mix(Desk.muted,Desk.ink,.25f):Glass.DisabledInk,TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|
                TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter);
        }
    }
}
