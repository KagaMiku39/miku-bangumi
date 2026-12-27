// One scroll surface, independent of the number of titles in a season.
using System.Drawing.Drawing2D;
sealed class CalendarGrid : ScrollableControl {
    readonly Dictionary<string,Image> images=new();
    readonly Dictionary<string,(Bitmap Tile,bool Followed)> tiles=new();
    readonly Dictionary<string,Airing> painted=new();
    readonly Dictionary<string,CancellationTokenSource> pending=new();
    readonly HashSet<string> failed=new();
    Image? mark;bool triedMark;
    internal Action<string?>? Describe;
    internal Action<string>? OpenTitle;
    internal Action<Airing>? ToggleFollow;
    internal Action<Airing>? DownloadLatest;
    internal Action<Airing>? ChooseDownload;
    internal Action<Airing>? DownloadAll;
    internal readonly ContextMenuStrip actions=new Desk.TrayStrip();
    internal Func<Airing,bool>? IsFollowed;
    internal bool LoadImages=true;
    internal IReadOnlyList<Airing> Items {get;private set;}=[];
    internal static readonly string[] Week=["其他","周一","周二","周三","周四","周五","周六","周日"];
    internal int TileCount=>tiles.Count;
    internal int ImageCount=>images.Count;
    int hover=-1;
    // A single click follows after a short delay; a double click cancels it and
    // opens the title instead, so the two gestures never fight.
    readonly System.Windows.Forms.Timer followDelay=new(){Interval=260};
    Airing? followPending;
    int Step=>LogicalToDeviceUnits(208);
    int Usable=>Math.Max(1,Width-SystemInformation.VerticalScrollBarWidth);
    int Columns=>Math.Max(1,Usable/LogicalToDeviceUnits(140));
    int Cell=>Usable/Columns;
    public CalendarGrid(){
        DoubleBuffered=true;AutoScroll=true;TabStop=true;ResizeRedraw=true;
        followDelay.Tick+=(_,_)=>{followDelay.Stop();var row=followPending;followPending=null;if(row!=null&&Items.Contains(row))ToggleFollow?.Invoke(row);};
        AccessibleRole=AccessibleRole.List;
        SetStyle(ControlStyles.Selectable|ControlStyles.StandardDoubleClick,true);
        AccessibleDescription="单击追番，双击打开标题，右键打开菜单";
    }
    internal Rectangle Card(int i)=>new(i%Columns*Cell+(Cell-LogicalToDeviceUnits(130))/2,
        i/Columns*Step+AutoScrollPosition.Y,LogicalToDeviceUnits(130),LogicalToDeviceUnits(202));
    void MeasureGrid(){
        AutoScrollMinSize=new Size(0,(Items.Count+Columns-1)/Columns*Step);
    }
    protected override void OnResize(EventArgs e){base.OnResize(e);MeasureGrid();}
    internal void Bind(IReadOnlyList<Airing> rows,bool seasonChanged=false){
        // A late metadata match can change a badge without changing a single poster.
        if(!seasonChanged&&rows.Count==Items.Count&&rows.Select((a,i)=>a.Id==Items[i].Id&&a.Cover==Items[i].Cover).All(x=>x)){
            Items=rows;Invalidate();return;
        }
        Hover(-1);Items=rows;
        AutoScrollPosition=Point.Empty;MeasureGrid();Invalidate();
        ReleaseImages();
        // No search matches is a temporary filter, not a season change.
        if(seasonChanged)ReleaseTiles();
    }
    void ReleaseImages(){
        foreach(var source in pending.Values.ToArray())source.Cancel();
        pending.Clear();failed.Clear();
        foreach(var pic in images.Values)pic.Dispose();
        images.Clear();
    }
    void ReleaseTiles(){
        foreach(var tile in tiles.Values)tile.Tile.Dispose();
        tiles.Clear();
        painted.Clear();
    }
    internal void RefreshTiles(){ReleaseTiles();Invalidate();}
    protected override void Dispose(bool disposing){
        if(disposing){ReleaseImages();ReleaseTiles();actions.Dispose();mark?.Dispose();followDelay.Dispose();}
        base.Dispose(disposing);
    }
    int Hit(Point point){
        if(!ClientRectangle.Contains(point))return -1;
        if(point.X>=Columns*Cell)return -1;
        int i=(point.Y-AutoScrollPosition.Y)/Step*Columns+point.X/Cell;
        return i<Items.Count&&Card(i).Contains(point)?i:-1;
    }
    internal static string EpisodeInfo(string raw,bool compact=false){
        var match=System.Text.RegularExpressions.Regex.Match(raw,
            @"\A\(全(\d{1,3})话(\?)?\)(?=\s|$)|\AP(\d{1,2})=(\d{1,3})话(?=\s|$)");
        if(!match.Success)return raw;
        string rest=raw[match.Length..];
        if(match.Groups[3].Success){
            string part=match.Groups[3].Value,count=match.Groups[4].Value;
            return compact?$"第{part}部分 {count}集"+rest:$"第 {part} 部分 {count} 集 · 总集数待定"+rest;
        }
        string total=match.Groups[1].Value;
        return (match.Groups[2].Success?"预计":"")+$"全{total}集"+rest;
    }
    void Hover(int i){
        if(hover==i)return;
        int before=hover;
        hover=i;Cursor=i<0?Cursors.Default:Cursors.Hand;
        // Only the two affected cards repaint; the cached tiles stay untouched.
        if(before>=0&&before<Items.Count)Invalidate(Card(before));
        if(i>=0&&i<Items.Count)Invalidate(Card(i));
        if(i<0){Describe?.Invoke(null);return;}
        var item=Items[i];
        string details=EpisodeInfo(item.Updated);
        Describe?.Invoke(details==item.Updated?item.Name:details+" · "+item.Name);
    }
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);Hover(Hit(e.Location));}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Hover(-1);}
    protected override void OnScroll(ScrollEventArgs e){base.OnScroll(e);Hover(-1);Invalidate();}
    protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);Hover(Hit(e.Location));Invalidate();}
    protected override void OnMouseClick(MouseEventArgs e){
        base.OnMouseClick(e);
        int i=Hit(e.Location);
        if(i<0||e.Button is not (MouseButtons.Left or MouseButtons.Right))return;
        // A pointer click must not move the keyboard cursor. Selecting on click
        // leaves a ring on the card, which reads as a selected state that the
        // pointer never asked for. The pointer acts on the card under it.
        if(e.Button==MouseButtons.Right){ShowActions(e.Location,i);return;}
        if(e.Clicks==1){followDelay.Stop();followPending=Items[i];followDelay.Start();}
    }
    protected override void OnMouseDoubleClick(MouseEventArgs e){
        base.OnMouseDoubleClick(e);
        followDelay.Stop();followPending=null;
        int i=Hit(e.Location);
        if(e.Button==MouseButtons.Left&&i>=0)OpenTitle?.Invoke(Items[i].Id);
    }
    void ShowActions(Point point,int index){
        followDelay.Stop();followPending=null;
        var row=Items[index];
        actions.AccessibleName=row.Name;
        bool followed=IsFollowed?.Invoke(row)==true;
        while(actions.Items.Count>0)actions.Items[0].Dispose();
        actions.Items.Add(followed?"取消追番":"追番并下最新集",null,(_,_)=>{
            if((IsFollowed?.Invoke(row)==true)==followed)ToggleFollow?.Invoke(row);
        });
        actions.Items.Add("仅下载最新集",null,(_,_)=>DownloadLatest?.Invoke(row));
        actions.Items.Add("追番并选集…",null,(_,_)=>ChooseDownload?.Invoke(row));
        actions.Items.Add("下载全集…",null,(_,_)=>DownloadAll?.Invoke(row));
        actions.Items.Add(new ToolStripSeparator());
        if(failed.Contains(row.Id))actions.Items.Add("重试封面",null,(_,_)=>{
            if(index<Items.Count&&Items[index]==row&&failed.Remove(row.Id))Invalidate(Card(index));
        });
        actions.Items.Add("Bangumi 搜索",null,(_,_)=>OpenTitle?.Invoke(row.Id));
        actions.Show(this,point);
    }
    // There is no keyboard cursor any more. A selection ring on a card that the
    // pointer never asked for reads as a selected state, so the grid answers
    // the pointer only: hover marks the card under it and nothing else is drawn.
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Describe?.Invoke(null);}
    async Task Load(int i,Airing a){
        using var source=new CancellationTokenSource();
        pending.Add(a.Id,source);
        try{
            var img=a.Cover.StartsWith("https://i0.hdslb.com/",StringComparison.Ordinal)
                ?await Covers.LoadYuc(a.Id,a.Cover,source.Token)
                :await Covers.Load(a.Id,a.Cover,source.Token);
            if(source.IsCancellationRequested||IsDisposed){img?.Dispose();return;}
            if(img==null){failed.Add(a.Id);Invalidate(Card(i));return;}
            if(tiles.Remove(a.Id,out var old))old.Tile.Dispose();
            images[a.Id]=img;Invalidate(Card(i));
        }catch(OperationCanceledException){}
        finally{if(!source.IsCancellationRequested)pending.Remove(a.Id);}
    }
    bool HasTile(Airing a)=>tiles.ContainsKey(a.Id)&&painted.TryGetValue(a.Id,out var row)&&row==a;
    // Hover is an overlay, so moving it never rebuilds the cached card bitmap
    // underneath. It marks the card with the accent ring, never a pale frame
    // over the artwork.
    void MarkCard(Graphics g,Rectangle rect,Airing a){
        var state=g.Save();
        g.TranslateTransform(rect.X,rect.Y);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using var path=Poster.ArtOutline(this,rect.Size,images.GetValueOrDefault(a.Id)?.Size??Size.Empty);
        using var pen=new Pen(Desk.accent,Math.Max(1,LogicalToDeviceUnits(2)));
        g.DrawPath(pen,path);
        g.Restore(state);
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        int first=-AutoScrollPosition.Y/Step*Columns;
        int stop=Math.Min(Items.Count,((ClientSize.Height-AutoScrollPosition.Y+Step-1)/Step)*Columns);
        // Keep one more row warm. Visible cards still have priority because their
        // loads are started first; scrolling then reveals decoded covers immediately.
        int look=LoadImages?Math.Min(Items.Count,stop+Columns):stop;
        var visible=new HashSet<string>();
        for(int i=first;i<look;i++)visible.Add(Items[i].Id);
        foreach(var key in pending.Keys.Where(k=>!visible.Contains(k)).ToArray()){
            pending.Remove(key,out var source);source!.Cancel();
        }
        foreach(var key in images.Keys.Where(k=>!visible.Contains(k)).ToArray()){
            images[key].Dispose();images.Remove(key);
        }
        for(int i=first;i<stop;i++){
            var rect=Card(i);
            if(!rect.IntersectsWith(e.ClipRectangle))continue;
            var a=Items[i];
            bool followed=IsFollowed?.Invoke(a)==true;
            bool ready=tiles.TryGetValue(a.Id,out var hit)&&hit.Followed==followed&&hit.Tile.Size==rect.Size
                &&painted.TryGetValue(a.Id,out var source)&&source==a;
            if(LoadImages&&!ready&&a.Cover!=""&&!images.ContainsKey(a.Id)&&!pending.ContainsKey(a.Id)&&!failed.Contains(a.Id))_=Load(i,a);
            if(!ready){
                hit.Tile?.Dispose();
                // GDI text writes RGB without a valid alpha channel. Tiles are opaque.
                var tile=new Bitmap(rect.Width,rect.Height,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                tile.SetResolution(DeviceDpi,DeviceDpi);
                using var g=Graphics.FromImage(tile);
                g.Clear(BackColor);
                string schedule=EpisodeInfo(a.Updated,true);
                var info=Week[a.Day]+(schedule==""?"":"  ·  "+schedule);
                Poster.Draw(g,this,new Rectangle(Point.Empty,rect.Size),a.Name,info,images.GetValueOrDefault(a.Id),false,false,true);
                if(LoadImages&&!images.ContainsKey(a.Id)){
                    var message=a.Cover==""?"暂无封面":failed.Contains(a.Id)?"封面失败 · 右键重试":"封面加载中";
                    var area=new Rectangle(0,rect.Height-LogicalToDeviceUnits(74),rect.Width,LogicalToDeviceUnits(22));
                    TextRenderer.DrawText(g,message,Font,area,Desk.muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
                }
                if(followed){
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    var badge=new Rectangle(LogicalToDeviceUnits(8),LogicalToDeviceUnits(8),LogicalToDeviceUnits(62),LogicalToDeviceUnits(25));
                    using var shape=new GraphicsPath();shape.AddRoundedRectangle(badge,new Size(LogicalToDeviceUnits(10),LogicalToDeviceUnits(10)));
                    using var brush=new SolidBrush(Color.FromArgb(200,60,120));g.FillPath(brush,shape);
                    using var font=new Font(Font.FontFamily,8.5f,FontStyle.Bold);
                    TextRenderer.DrawText(g,"✓ 已追",font,badge,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
                }
                if(a.Openable){
                    if(!triedMark){
                        triedMark=true;
                        try{
                            using var data=typeof(CalendarGrid).Assembly.GetManifestResourceStream("Miku.Calendar.ico");
                            if(data!=null){
                                using var icon=new Icon(data,64,64);
                                mark=new Bitmap(64,64);
                                using var canvas=Graphics.FromImage(mark);
                                canvas.DrawIcon(icon,new Rectangle(0,0,64,64));
                            }
                        }catch(Exception ex) when(ex is IOException or ArgumentException or OutOfMemoryException){}
                    }
                    if(mark!=null){
                        g.SmoothingMode=SmoothingMode.AntiAlias;
                        int d=LogicalToDeviceUnits(26),gap=LogicalToDeviceUnits(4),ringWidth=Math.Max(1,LogicalToDeviceUnits(2));
                        var spot=new Rectangle(rect.Width-d-gap,LogicalToDeviceUnits(5),d,d);
                        using var rim=new SolidBrush(Color.FromArgb(246,255,255,255));
                        g.FillEllipse(rim,spot);
                        using var pen=new Pen(Desk.accent,ringWidth);
                        g.DrawEllipse(pen,spot);
                        var inner=new Rectangle(spot.X+ringWidth+1,spot.Y+ringWidth+1,spot.Width-2*ringWidth-2,spot.Height-2*ringWidth-2);
                        using var texture=new TextureBrush(mark,WrapMode.Clamp);
                        using var scale=new Matrix(inner.Width/(float)mark.Width,0,0,inner.Height/(float)mark.Height,inner.X,inner.Y);
                        texture.Transform=scale;g.FillEllipse(texture,inner);
                    }
                }
                tiles[a.Id]=hit=(tile,followed);
                // A placeholder must never mask a cancelled or failed image load.
                if(!LoadImages||a.Cover==""||images.ContainsKey(a.Id))painted[a.Id]=a;
                else painted.Remove(a.Id);
            }
            e.Graphics.DrawImageUnscaled(hit.Tile,rect.Location);
            if(hover==i)MarkCard(e.Graphics,rect,a);
        }
        for(int i=Math.Max(first,stop);i<look;i++){
            var a=Items[i];
            if(a.Cover!=""&&!HasTile(a)&&!images.ContainsKey(a.Id)&&!pending.ContainsKey(a.Id)&&!failed.Contains(a.Id))_=Load(i,a);
        }
    }
}
