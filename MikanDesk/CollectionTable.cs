partial class Desk {
    QueueList CollectionTable(Form dialog,bool preview){
        var table=Put(dialog,new QueueList{
            View=View.Details,FullRowSelect=true,HideSelection=false,MultiSelect=false,
            HeaderStyle=ColumnHeaderStyle.Nonclickable,ShowItemToolTips=true,
            CheckBoxes=preview,Visible=!preview,BackColor=paper,ForeColor=ink,
            AccessibleName=preview?"选集预览":"合集搜索结果"
        },24,72,688,220);
        string[] headers=preview?["选择","集数","文件名","状态"]:["资源名称","做种","大小"];
        foreach(string header in headers)table.Columns.Add(header);
        var spacing=new ImageList();
        table.SmallImageList=spacing;
        table.Disposed+=(_,_)=>spacing.Dispose();
        int U(int n)=>table.LogicalToDeviceUnits(n);
        void Fit(){
            if(spacing.ImageSize.Height!=U(31))spacing.ImageSize=new Size(1,U(31));
            int w=table.ClientSize.Width;
            int[] widths=preview?[U(60),U(116),Math.Max(U(210),w-U(266)),U(90)]
                :[Math.Max(U(240),w-U(208)),U(84),U(124)];
            for(int i=0;i<widths.Length;i++)if(table.Columns[i].Width!=widths[i])table.Columns[i].Width=widths[i];
        }
        void FitRows(){
            if(!preview||!table.Visible||table.Items.Count==0)return;
            // Use native header and row metrics, including DPI rounding and borders.
            var row=(table.TopItem??table.Items[0]).Bounds;
            if(row.Height<=0)return;
            int frame=table.Height-table.ClientSize.Height;
            int count=Math.Clamp((U(220)-frame-row.Top)/row.Height,1,table.Items.Count);
            table.Height=frame+row.Top+count*row.Height;
        }
        table.VisibleChanged+=(_,_)=>{
            if(!table.Visible)return;
            Glass.ScrollColors(dialog);
            table.Height=U(220);
            Fit();
            FitRows();
        };
        table.DpiChangedAfterParent+=(_,_)=>{Fit();FitRows();};
        table.ClientSizeChanged+=(_,_)=>{if(table.IsHandleCreated&&table.Visible)Fit();};
        if(preview)table.Pick=row=>{
            if(row==null)return;
            row.Focused=row.Selected=true;if(table.CheckBoxes)row.Checked=!row.Checked;
        };
        void TextCell(Graphics g,string text,Rectangle cell,int column,Color color){
            cell.Inflate(-U(8),0);
            if(cell.Width<=0)return;
            var align=preview&&column!=2?TextFormatFlags.HorizontalCenter:
                !preview&&column>0?TextFormatFlags.Right:TextFormatFlags.Left;
            if(preview&&column==2&&text.Length>18&&TextRenderer.MeasureText(g,text,table.Font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix).Width>cell.Width){
                // Keep the release suffix and extension as well as the series name.
                int cut=text.Length-14;
                if(char.IsLowSurrogate(text[cut]))cut--;
                var suffix="…"+text[cut..];
                int prefix=cut;
                while(prefix>1&&TextRenderer.MeasureText(g,text[..prefix]+suffix,table.Font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix).Width>cell.Width)
                    prefix/=2;
                if(char.IsHighSurrogate(text[prefix-1]))prefix--;
                text=text[..prefix]+suffix;
            }
            TextRenderer.DrawText(g,text,table.Font,cell,color,align|TextFormatFlags.NoPadding|
                TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        }
        table.DrawColumnHeader+=(_,e)=>{
            using var fill=new SolidBrush(soft);e.Graphics.FillRectangle(fill,e.Bounds);
            TextCell(e.Graphics,e.Header!.Text,e.Bounds,e.ColumnIndex,ink);
        };
        table.DrawSubItem+=(_,e)=>{
            if(e.Item==null||e.SubItem==null)return;
            var rc=e.Bounds;
            bool on=!preview?e.Item.Selected:table.CheckBoxes?e.Item.Checked:e.Item.SubItems[3].Text=="已选";
            using var fill=new SolidBrush(on?mint:paper);
            e.Graphics.FillRectangle(fill,rc);
            using var line=new Pen(Glass.Mix(paper,muted,.24f));
            e.Graphics.DrawLine(line,rc.Left,rc.Bottom-1,rc.Right,rc.Bottom-1);
            if(e.ColumnIndex==0&&on){
                using var bar=new SolidBrush(accent);
                e.Graphics.FillRectangle(bar,rc.Left,rc.Top,U(3),rc.Height-1);
            }
            if(table.CheckBoxes&&e.ColumnIndex==0){
                e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                int d=U(16);
                var box=new Rectangle(rc.Left+(rc.Width-d)/2,rc.Top+(rc.Height-d)/2,d,d);
                using var shape=Glass.Round(box,U(4));
                using var outline=new Pen(on?accent:muted,Math.Max(1,U(1)));
                if(on){
                    using var check=new SolidBrush(accent);e.Graphics.FillPath(check,shape);
                    Glass.Glyph(e.Graphics,"\uE73E",box.Left+d/2,box.Top+d/2,U(12),paper);
                }
                e.Graphics.DrawPath(outline,shape);
            }else TextCell(e.Graphics,e.SubItem.Text,rc,e.ColumnIndex,
                preview&&e.ColumnIndex==3?(e.SubItem.Text=="缺集"?accent:ink):ink);
            if(e.Item.Focused&&table.Focused&&e.ColumnIndex==0)ControlPaint.DrawFocusRectangle(e.Graphics,rc);
        };
        return table;
    }
}
