// One scroll surface, independent of the number of titles in a season.
sealed class CalendarGrid : ScrollableControl {
    readonly ToolTip titles=new(){ShowAlways=true,InitialDelay=200,ReshowDelay=50,AutoPopDelay=30000,StripAmpersands=false};
    readonly Dictionary<string,Image> images=new();
    readonly Dictionary<string,(Bitmap Tile,bool Focus)> tiles=new();
    readonly Dictionary<string,Airing> painted=new();
    readonly Dictionary<string,CancellationTokenSource> pending=new();
    readonly HashSet<string> failed=new();
    internal Action<string?>? Describe;
    internal Action<string>? OpenTitle;
    internal bool LoadImages=true;
    internal IReadOnlyList<Airing> Items {get;private set;}=[];
    internal static readonly string[] Week=["其他","周一","周二","周三","周四","周五","周六","周日"];
    internal int TileCount=>tiles.Count;
    internal int ImageCount=>images.Count;
    int current,hover=-1;
    int Step=>LogicalToDeviceUnits(208);
    int Cell=>LogicalToDeviceUnits(140);
    int Columns=>Math.Max(1,(Width-SystemInformation.VerticalScrollBarWidth)/Cell);
    public CalendarGrid(){
        DoubleBuffered=true;AutoScroll=true;TabStop=true;ResizeRedraw=true;
        AccessibleRole=AccessibleRole.List;
        SetStyle(ControlStyles.Selectable,true);
    }
    internal Rectangle Card(int i)=>new(i%Columns*Cell+LogicalToDeviceUnits(5),
        i/Columns*Step+AutoScrollPosition.Y,LogicalToDeviceUnits(130),LogicalToDeviceUnits(202));
    void MeasureGrid(){
        AutoScrollMinSize=new Size(0,(Items.Count+Columns-1)/Columns*Step);
    }
    protected override void OnResize(EventArgs e){base.OnResize(e);MeasureGrid();}
    internal void Bind(IReadOnlyList<Airing> rows,bool seasonChanged=false){
        Hover(-1);Items=rows;current=0;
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
    protected override void Dispose(bool disposing){
        if(disposing){ReleaseImages();ReleaseTiles();titles.Dispose();}
        base.Dispose(disposing);
    }
    int Hit(Point point){
        if(!ClientRectangle.Contains(point))return -1;
        int i=(point.Y-AutoScrollPosition.Y)/Step*Columns+point.X/Cell;
        return i<Items.Count&&Card(i).Contains(point)?i:-1;
    }
    void Hover(int i){
        if(hover==i)return;
        hover=i;Cursor=i<0?Cursors.Default:Cursors.Hand;
        titles.SetToolTip(this,i<0?null:Items[i].Name);
        Describe?.Invoke(i<0?null:Items[i].Name);
    }
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);Hover(Hit(e.Location));}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Hover(-1);}
    protected override void OnScroll(ScrollEventArgs e){base.OnScroll(e);Hover(-1);Invalidate();}
    protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);Hover(Hit(e.Location));Invalidate();}
    protected override void OnMouseClick(MouseEventArgs e){
        base.OnMouseClick(e);
        int i=Hit(e.Location);
        if(i<0||e.Button!=MouseButtons.Left)return;
        current=i;Invalidate();OpenTitle?.Invoke(Items[i].Id);
    }
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);DescribeCurrent();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Describe?.Invoke(null);Invalidate();}
    void DescribeCurrent(){
        if(Items.Count==0)return;
        AccessibleName=Items[current].Name;Describe?.Invoke(AccessibleName);Invalidate();
    }
    protected override bool IsInputKey(Keys key)=>key is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown or Keys.Enter or Keys.Space||base.IsInputKey(key);
    protected override void OnKeyDown(KeyEventArgs e){
        base.OnKeyDown(e);
        if(Items.Count==0)return;
        int page=Columns*Math.Max(1,ClientSize.Height/Step);
        int next=e.KeyCode switch{
            Keys.Left=>current-1,Keys.Right=>current+1,Keys.Up=>current-Columns,Keys.Down=>current+Columns,
            Keys.Home=>0,Keys.End=>Items.Count-1,Keys.PageUp=>current-page,Keys.PageDown=>current+page,
            Keys.Enter or Keys.Space=>current,_=>int.MinValue};
        if(next==int.MinValue)return;
        e.SuppressKeyPress=true;
        if(e.KeyCode is Keys.Enter or Keys.Space){OpenTitle?.Invoke(Items[current].Id);return;}
        current=Math.Clamp(next,0,Items.Count-1);
        var r=Card(current);
        if(r.Top<0||r.Bottom>ClientSize.Height)
            AutoScrollPosition=new Point(0,-AutoScrollPosition.Y+(r.Top<0?r.Top:r.Bottom-ClientSize.Height));
        Hover(-1);DescribeCurrent();
    }
    async Task Load(int i,Airing a){
        using var source=new CancellationTokenSource();
        pending.Add(a.Id,source);
        try{
            var img=await Covers.Load(a.Id,a.Cover,source.Token);
            if(source.IsCancellationRequested||IsDisposed){img?.Dispose();return;}
            if(img==null){failed.Add(a.Id);return;}
            if(tiles.Remove(a.Id,out var old))old.Tile.Dispose();
            images[a.Id]=img;Invalidate(Card(i));
        }catch(OperationCanceledException){}
        finally{if(!source.IsCancellationRequested)pending.Remove(a.Id);}
    }
    bool HasTile(Airing a)=>tiles.ContainsKey(a.Id)&&painted.TryGetValue(a.Id,out var row)&&row==a;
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
            bool focus=Focused&&current==i;
            bool ready=tiles.TryGetValue(a.Id,out var hit)&&hit.Focus==focus&&hit.Tile.Size==rect.Size
                &&painted.TryGetValue(a.Id,out var source)&&source==a;
            if(LoadImages&&!ready&&a.Cover!=""&&!images.ContainsKey(a.Id)&&!pending.ContainsKey(a.Id)&&!failed.Contains(a.Id))_=Load(i,a);
            if(!ready){
                hit.Tile?.Dispose();
                // GDI text writes RGB without a valid alpha channel. Tiles are opaque.
                var tile=new Bitmap(rect.Width,rect.Height,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                tile.SetResolution(DeviceDpi,DeviceDpi);
                using var g=Graphics.FromImage(tile);
                g.Clear(BackColor);
                var info=Week[a.Day]+(a.Updated==""?"":"  ·  "+a.Updated+" 更新");
                Poster.Draw(g,this,new Rectangle(Point.Empty,rect.Size),a.Name,info,images.GetValueOrDefault(a.Id),false,focus);
                tiles[a.Id]=hit=(tile,focus);
                // A placeholder must never mask a cancelled or failed image load.
                if(!LoadImages||a.Cover==""||images.ContainsKey(a.Id))painted[a.Id]=a;
                else painted.Remove(a.Id);
            }
            e.Graphics.DrawImageUnscaled(hit.Tile,rect.Location);
        }
        for(int i=Math.Max(first,stop);i<look;i++){
            var a=Items[i];
            if(a.Cover!=""&&!HasTile(a)&&!images.ContainsKey(a.Id)&&!pending.ContainsKey(a.Id)&&!failed.Contains(a.Id))_=Load(i,a);
        }
    }
}
