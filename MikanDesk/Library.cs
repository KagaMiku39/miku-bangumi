using System.Drawing.Drawing2D;
using System.Text.Json;
using System.Text.RegularExpressions;

class LibraryPrefs {
    const string FileName="library.json",Backup=FileName+".bak";
    bool recovered;
    internal bool FromBackup {get;private set;}
    public bool Dark {get;set;}
    public string WatchName {get;set;}="";
    public bool Floating {get;set;}=true;
    public bool StrictPause {get;set;}
    public bool AutoSync {get;set;}=true;
    public bool DesktopNotices {get;set;}=true;
    public bool MikanEnabled {get;set;}
    public bool Mirror {get;set;}
    public bool ManualNew {get;set;}=true;
    int simplifiedFloor=3;
    public int SimplifiedFloor {get=>simplifiedFloor;set=>simplifiedFloor=value is 2 or 3 or 5?value:3;}
    public bool UpgradeBilingual {get;set;}=true;
    public bool AutoSwitchWeakSource {get;set;}=true;
    public string CalendarSource {get;set;}="yuc";
    public string Player {get;set;}="PotPlayer";
    public string Engine {get;set;}="Default";
    public Dictionary<string,int> ManualThrough {get;set;}=new();
    public HashSet<string> LatestOnly {get;set;}=new();
    public HashSet<string> Requested {get;set;}=new();
    public HashSet<string> Resume {get;set;}=new();
    public Dictionary<string,string> Unsubscribed {get;set;}=new();
    static LibraryPrefs Load(string path){
        var data=File.ReadAllBytes(path);
        using var document=JsonDocument.Parse(data);
        if(document.RootElement.ValueKind!=JsonValueKind.Object)throw new InvalidDataException();
        var prefs=JsonSerializer.Deserialize<LibraryPrefs>(data)??throw new InvalidDataException();
        // Explicit nulls are corruption, not a request for defaults: the rest of
        // the app dereferences these collections and strings directly.
        if(prefs.ManualThrough==null||prefs.LatestOnly==null||prefs.Requested==null||prefs.Resume==null||
            prefs.Unsubscribed==null||prefs.CalendarSource==null||prefs.Player==null||prefs.Engine==null||
            prefs.LatestOnly.Any(x=>x is null)||prefs.Requested.Any(x=>x is null)||prefs.Resume.Any(x=>x is null)||
            prefs.Unsubscribed.Any(x=>x.Value is null))throw new InvalidDataException();
        return prefs;
    }
    static void EnsureBackup(){
        if(File.Exists(Backup)){
            try{Load(Backup);return;}catch(Exception ex)when(ex is IOException or JsonException or InvalidDataException or UnauthorizedAccessException){}
        }
        try{File.Copy(FileName,Backup,true);}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
    }
    public static LibraryPrefs Read(){
        if(!File.Exists(FileName)&&!File.Exists(Backup))return new();
        try{
            var data=Load(FileName);
            EnsureBackup();
            return data;
        }
        catch(Exception ex) when(ex is JsonException or InvalidDataException or FileNotFoundException){
            try{
                var result=Load(Backup);
                result.recovered=result.FromBackup=true;
                Sync.Note("偏好文件不可读，已恢复上次成功保存的备份。");
                return result;
            }catch(Exception inner) when(inner is JsonException or InvalidDataException or FileNotFoundException){
                Sync.Note("偏好文件不可读且没有可用备份，已使用默认偏好。");
                return new(){recovered=true};
            }
        }
    }
    public void Save(){
        string tmp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                JsonSerializer.Serialize(stream,this);stream.Flush(true);
            }
            if(File.Exists(FileName)){
                File.Replace(tmp,FileName,recovered?FileName+".corrupt":Backup);
                // After recovering from two damaged copies the backup is still
                // damaged; seed it from the new valid primary instead of leaving
                // the next corruption with no usable copy.
                if(recovered)EnsureBackup();
            }else{
                File.Copy(tmp,Backup,true);
                File.Move(tmp,FileName);
            }
            recovered=false;
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public bool Manual(string id,int episode,bool existing)=>ManualThrough.TryGetValue(id,out var cutoff)?episode<=cutoff:ManualNew&&!existing;
    public bool Follow(string id)=>ManualThrough.GetValueOrDefault(id)!=int.MaxValue;
    public void SetFollow(string id,int through,bool? follow)=>ManualThrough[id]=(follow??Follow(id))?through:int.MaxValue;
}
record Episode(string Key,string Id,string Name,int Number,string Title,string Hash,Job? Job,PendingEntry? Candidate);
sealed class ShelfPanel:FlowLayoutPanel {public ShelfPanel(){DoubleBuffered=true;AutoScroll=true;}}
sealed class Poster:Control{
    public string Id {get;}
    public Image? Cover;
    public Action? OnFirstPaint;
    public bool Picked;
    protected override bool IsInputKey(Keys key)=>(key&Keys.KeyCode) is Keys.Enter or Keys.Space||base.IsInputKey(key);
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    public string Info="";
    Bitmap? preview;
    (Size Size,int Dpi,bool Dark,bool Focused,bool Picked,string Info,Image? Cover) stamp;
    protected override void Dispose(bool disposing){
        if(disposing)preview?.Dispose();
        base.Dispose(disposing);
    }
    public Poster(string id,string name){
        Id=id;Text=name;AccessibleName=name;AccessibleRole=AccessibleRole.PushButton;
        Cursor=Cursors.Hand;DoubleBuffered=true;ResizeRedraw=true;TabStop=true;SetStyle(ControlStyles.Selectable,true);
        SetStyle(ControlStyles.StandardClick|ControlStyles.StandardDoubleClick,true);
    }
    protected override void OnPaint(PaintEventArgs e){
        // A queued paint can outlive removal from the shelf. Loading can also detach the card.
        if(Disposing||IsDisposed||Parent==null)return;
        if(OnFirstPaint is {} load){
            OnFirstPaint=null;
            load();
        }
        if(Disposing||IsDisposed||Parent is not {} parent||Width<=0||Height<=0)return;
        bool focus=Focused&&ShowFocusCues;
        var key=(Size,DeviceDpi,Desk.Night,focus,Picked,Info,Cover);
        if(preview==null||stamp!=key){
            preview?.Dispose();
            preview=new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            preview.SetResolution(DeviceDpi,DeviceDpi);
            using var g=Graphics.FromImage(preview);
            g.Clear(parent.BackColor);
            Draw(g,this,ClientRectangle,Text,Info,Cover,Picked,focus,grayText:true);
            stamp=key;
        }
        e.Graphics.DrawImageUnscaled(preview,0,0);
    }
    internal static Rectangle ArtBounds(Rectangle slot,Size image){
        if(image.Width<1||image.Height<1)return slot;
        double scale=Math.Min(slot.Width/(double)image.Width,slot.Height/(double)image.Height);
        int w=Math.Max(1,(int)Math.Round(image.Width*scale)),h=Math.Max(1,(int)Math.Round(image.Height*scale));
        return new(slot.Left+(slot.Width-w)/2,slot.Top+(slot.Height-h)/2,w,h);
    }
    // The rounded artwork outline Poster.Draw uses, for callers that overlay
    // their own ring without redrawing the card.
    internal static GraphicsPath ArtOutline(Control owner,Size size,Size image){
        int U(int n)=>owner.LogicalToDeviceUnits(n);
        var path=new GraphicsPath();
        int pad=U(3),w=size.Width-pad*2,h=size.Height-U(49);
        if(w<1||h<1)return path;
        var area=ArtBounds(new Rectangle(pad,pad,w,h),image);
        int radius=Math.Min(U(16),Math.Min(area.Width,area.Height)/2);
        if(radius>0)path.AddRoundedRectangle(area,new Size(radius,radius));else path.AddRectangle(area);
        return path;
    }
    internal static void Draw(Graphics g,Control owner,Rectangle bounds,string Text,string Info,Image? Cover,bool Picked,bool Focused,bool grayText=false){
        int U(int n)=>owner.LogicalToDeviceUnits(n);
        int Width=bounds.Width,Height=bounds.Height;
        var Font=owner.Font;
        var saved=g.Save();
        g.TranslateTransform(bounds.X,bounds.Y);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        int pad=U(3),w=Width-pad*2,h=Height-U(49);
        if(w<1||h<1){g.Restore(saved);return;}
        var area=ArtBounds(new Rectangle(pad,pad,w,h),Cover?.Size??Size.Empty);
        int radius=Math.Min(U(16),Math.Min(area.Width,area.Height)/2);
        using var path=new GraphicsPath();
        if(radius>0)path.AddRoundedRectangle(area,new Size(radius,radius));else path.AddRectangle(area);
        using var fill=new SolidBrush(Cover==null?Desk.soft:owner.BackColor);g.FillPath(fill,path);
        if(Cover is {} art){
            var state=g.Save();g.SetClip(path);
            g.DrawImage(art,area);
            g.Restore(state);
        }else if(owner is Poster folder&&Desk.IsFolderCard(folder.Id)){
            Glass.Glyph(g,"\uE8B7",Width/2,pad+h/2,U(44),Desk.accent);
        }else TextRenderer.DrawText(g,Text,Font,new Rectangle(U(10),pad,w-U(17),h),Desk.muted,TextFormatFlags.PreserveGraphicsTranslateTransform|TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        if(Picked||Focused){
            using var pen=new Pen(Picked?Desk.accent:Desk.muted,U(Picked?3:1));g.DrawPath(pen,path);
            if(Picked){
                int cx=area.Right-U(18),cy=area.Top+U(18);
                using var b=new SolidBrush(Desk.accent);g.FillEllipse(b,cx-U(11),cy-U(11),2*U(11),2*U(11));
                using var tick=new Pen(Color.White,U(2)){LineJoin=LineJoin.Round};
                g.DrawLines(tick,new Point[]{new(cx-U(5),cy),new(cx-U(1),cy+U(4)),new(cx+U(5),cy-U(4))});
            }
        }
        using var bold=new Font(Font.FontFamily,10,FontStyle.Bold);
        const TextFormatFlags align=TextFormatFlags.PreserveGraphicsTranslateTransform|TextFormatFlags.PreserveGraphicsClipping|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter;
        if(grayText){
            // Calendar tiles are bitmaps cached at 175% DPI. Grayscale GDI+
            // text avoids ClearType subpixel fringes that look like a ghosted
            // second copy of long yuc.wiki titles on those cached tiles.
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using var format=new StringFormat(StringFormat.GenericTypographic){FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter,LineAlignment=StringAlignment.Center};
            using var tbrush=new SolidBrush(Desk.ink);using var ibrush=new SolidBrush(Picked?Desk.accent:Desk.muted);
            g.DrawString(Text,bold,tbrush,new RectangleF(0,h+U(4),Width,U(23)),format);
            g.DrawString(Info,Font,ibrush,new RectangleF(0,h+U(26),Width,U(20)),format);
        }else{
            TextRenderer.DrawText(g,Text,bold,new Rectangle(0,h+U(4),Width,U(23)),Desk.ink,align);
            TextRenderer.DrawText(g,Info,Font,new Rectangle(0,h+U(26),Width,U(20)),Picked?Desk.accent:Desk.muted,align);
        }
        g.Restore(saved);
    }
}
partial class Desk{
    FloatWindow? ball;
    SwitchBox floatButton=null!,syncButton=null!;
    void ShowBall(bool value){
        if(value){
            if(ball==null||ball.IsDisposed){
                ball=new FloatWindow(Display,()=>ShowBall(false),exit:ExitMiku,updates:OpenUpdates);
            }
            ball.Show();
            if(!ball.OnScreen)ball.Repair();
            if(!ball.OnScreen){
                ball.Hide();
                status.Text="悬浮窗显示失败，请重新开启";
                value=false;
            }
            nextView=DateTime.MinValue;
        }else ball?.Hide();
        floatButton.Checked=value;
        if(prefs.Floating!=value){prefs.Floating=value;prefs.Save();}
        if(value)Stats();
    }
    readonly LibraryPrefs prefs=LibraryPrefs.Read();
    readonly ShelfPanel shelf=new();
    readonly HashSet<string> picked=new();
    readonly HashSet<string> jobPicked=new();
    readonly Dictionary<string,Image?> covers=new();
    readonly Dictionary<string,long> retryCover=new();
    readonly List<SoftButton> shelfActions=new(),jobActions=new(),manageActions=new();
    readonly Label hints=new();
    enum Page { Calendar, Library, Downloads }
    Page currentPage;
    bool home=>currentPage==Page.Calendar;
    bool library=>currentPage==Page.Library;
    bool managing;
    bool working,testing;
    string? anchor;
    readonly List<SoftButton> navigation=new();
    SoftButton planButton=null!,selectJobs=null!,manageButton=null!,selectAllShelf=null!,invertShelf=null!,cancelSelected=null!;
    string site=>Feed.PreferMirror?"https://mikanime.tv":"https://mikanani.me";
    static string IdOf(string key){
        var id=key.Split('-')[0];
        if(!Regex.IsMatch(id,@"\A[0-9]{1,12}\z"))throw new InvalidDataException();
        return id;
    }
    bool IsManual(Job j){
        var id=IdOf(j.Key);
        return !prefs.Requested.Contains(j.Key)&&prefs.Manual(id,j.Episode,state.Jobs.Keys.Any(k=>k.StartsWith(id+"-",StringComparison.Ordinal)));
    }
    IEnumerable<Episode> Episodes(){
        foreach(var j in state.Jobs.Values){if(j.Origin==JobOrigin.Bilingual&&state.Jobs.ContainsKey(IdOf(j.Key)+"-"+j.Episode))continue;var id=IdOf(j.Key);yield return new(j.Key,id,YucFeed.Name(id,j.Name),j.Episode,j.Title,j.Hash,j,null);}
        if(!testing&&!prefs.MikanEnabled)yield break;
        foreach(var p in state.Choices.Concat(state.Pending).DistinctBy(p=>p.Key)){
            if(state.Jobs.ContainsKey(p.Key))continue;
            var s=p.Value.Series;var e=p.Value.Entry;
            yield return new(p.Key,s.Id,YucFeed.Name(s.Id,s.Name),e.Number,e.Title,e.Hash,null,p.Value);
        }
    }
    // Local-only records are videos the user already has, not subscriptions:
    // folder cards from a scan and older scanned records that kept a Mikan id
    // both stay out of the unsubscribe list and the "all shows" picker.
    bool LocalOnlyShow(string id){
        bool any=false;
        foreach(var e in Episodes().Where(e=>e.Id==id)){
            any=true;
            if(e.Job?.Local!=true)return false;
        }
        return any;
    }
    Dictionary<string,string> Shows()=>Episodes().Where(e=>!state.Blocked.Contains(e.Id)||e.Job!=null)
        .GroupBy(e=>e.Id).Where(g=>g.Any(e=>e.Job?.Local!=true)).OrderBy(g=>g.First().Name).ToDictionary(g=>g.Key,g=>g.First().Name);
    void BuildLibrary(){
        // The two settings share a bottom anchor. Only the timer reads AutoSync.
        syncButton=Put(this,new SwitchBox{Text="自动同步",Checked=prefs.AutoSync,BackColor=paper,ForeColor=ink,
            AccessibleDescription="定时检查追番更新，关闭后仍可立即同步"},17,DesignHeight-SwitchGroupBottomOffset,159,32);
        syncButton.Click+=(_,_)=>{
            if(BlockedByPause()){syncButton.Checked=prefs.AutoSync;return;}
            prefs.AutoSync=syncButton.Checked;prefs.Save();UpdateHead();
        };
        floatButton=Put(this,new SwitchBox{Text="悬浮窗",Checked=prefs.Floating,BackColor=paper,ForeColor=ink},
            17,DesignHeight-SwitchGroupBottomOffset+38,159,32);
        floatButton.Click+=(_,_)=>ShowBall(floatButton.Checked);
        Place(shelf,207,121,795,450);shelf.BackColor=paper;
        navigation.Add(Btn("新番表",14,73,165,CalendarView,icon:"\uE787"));
        navigation.Add(Btn("我的番剧",14,120,165,()=>Switch(true),icon:"\uE7F4"));
        navigation.Add(Btn("下载列表",14,167,165,()=>Switch(false),icon:"\uE896"));
        foreach(var tab in navigation){tab.Navigation=true;tab.Height=41;tab.Font=strong;}
        Caption(hints,"",536,75,250,35,muted,9);
        planButton=Btn("下载计划",213,602,114,PlanDownloads,true,"\uE896");
        manageButton=Btn("批量管理",337,602,112,ToggleManage,icon:"\uE762");
        shelfActions.AddRange([planButton,manageButton,
            Btn("打开目录",890,602,106,OpenFolderMenu,icon:"\uED25")]);
        selectAllShelf=Btn("全选",470,602,83,()=>SelectAllShelf(selectAllShelf.Text=="全选"));
        invertShelf=Btn("反选",559,602,83,InvertShelfSelection);
        cancelSelected=Btn("取消追番",648,602,112,UnsubscribeSelected,icon:"\uE8F8");
        cancelSelected.ForeColor=pink;cancelSelected.BackColor=rose;
        manageActions.AddRange([selectAllShelf,invertShelf,cancelSelected]);
        BuildSchedule();
        var deleteSelected=Btn("删除",454,602,94,()=>_=ClearCompletedDownloads());
        deleteSelected.ForeColor=pink;deleteSelected.BackColor=rose;
        jobActions.AddRange([deleteSelected,Btn("开始",302,602,70,()=>_=StartSelectedDownloads()),
            Btn("暂停",378,602,70,()=>_=PauseSelectedDownloads()),
            Btn("打开目录",890,602,106,OpenFolderMenu,icon:"\uED25")]);
        selectJobs=Btn("全选",213,602,83,()=>SelectJobs(jobs.SelectedIndices.Count!=visibleJobCount));
        jobActions.Add(selectJobs);
        jobActions.Add(Btn("下载计划",558,602,112,PlanDownloads,true,"\uE896"));
        var downloadSettings=Btn("下载设置",678,602,112,ConfigureMode,icon:"\uE713");
        jobActions.Add(downloadSettings);
        jobActions.Add(Btn("添加磁链",890,75,106,AddDownloadDialog,icon:"\uE710"));
        BindJobPicking();
        var menu=DownloadMenu();
        BindPriority();
        jobs.ContextMenuStrip=menu;
        foreach(var b in jobActions)b.Visible=false;foreach(var b in manageActions)b.Visible=false;jobs.Visible=false;
        shelf.Resize+=(_,_)=>ResizePosters();
        shelf.MouseClick+=(_,e)=>{
            if(e.Button!=MouseButtons.Left||!shelf.ClientRectangle.Contains(e.Location)||
                shelf.GetChildAtPoint(e.Location)!=null)return;
            anchor=null;
            if(picked.Count==0)return;
            picked.Clear();
            foreach(var p in shelf.Controls.OfType<Poster>().Where(p=>p.Picked)){
                p.Picked=false;p.Invalidate();
            }
            shelf.Focus();UpdateSelection();
        };
        FormClosed+=(_,_)=>{foreach(var pic in covers.Values)pic?.Dispose();};
    }
    void CalendarView()=>SelectPage(Page.Calendar);
    void Switch(bool show)=>SelectPage(show?Page.Library:Page.Downloads);
    IEnumerable<Poster> ShelfPosters()=>shelf.Controls.OfType<Poster>();
    void ToggleManage(){if(managing)ExitManage();else EnterManage();}
    void EnterManage(){
        managing=true;anchor=null;picked.Clear();
        manageButton.Text="退出管理";
        SyncPageVisibility();UpdateShelf();
        status.Text="批量管理：单击封面选择，再点「取消追番」；Esc 退出。";
    }
    void ExitManage(bool quiet=false){
        if(!managing)return;
        managing=false;anchor=null;picked.Clear();
        manageButton.Text="批量管理";
        SyncPageVisibility();UpdateShelf();
        if(!quiet)status.Text="已退出批量管理。";
    }
    void SelectAllShelf(bool all){
        if(!managing)return;
        var posters=ShelfPosters().ToArray();
        if(posters.Length==0){status.Text="当前没有可选择的番剧。";return;}
        picked.Clear();
        if(all)picked.UnionWith(posters.Select(p=>p.Id));
        anchor=null;
        UpdateShelf();
    }
    void InvertShelfSelection(){
        if(!managing)return;
        var posters=ShelfPosters().ToArray();
        if(posters.Length==0){status.Text="当前没有可选择的番剧。";return;}
        foreach(var p in posters){if(!picked.Remove(p.Id))picked.Add(p.Id);}
        anchor=null;
        UpdateShelf();
    }
    bool switchingPage;
    bool pageReady;
    void SelectPage(Page page){
        if(switchingPage||pageReady&&page==currentPage)return;
        if(managing&&page!=Page.Library)ExitManage(true);
        switchingPage=true;
        ThemeFade? cover=null;
        try{
            if(pageReady)cover=ThemeFade.Cover(this,null,page:true);
            SuspendLayout();
            try{
                if(pageReady)HideDepartingPage();
                DisplayPage(page);
                pageReady=true;
            }finally{ResumeLayout(false);}
            if(home)EnsureCalendar();
            else if(library)shelf.Focus();else jobs.Focus();
            if(cover!=null)RedrawWindow(Handle,IntPtr.Zero,IntPtr.Zero,RdwInvalidate|RdwAllChildren|RdwUpdateNow);
        }finally{switchingPage=false;cover?.Reveal();}
    }
    // Native child windows can paint as soon as Visible changes, even inside
    // SuspendLayout. Release each shared band before showing its new controls.
    void HideDepartingPage(){
        if(home){
            calendarQuery.Parent!.Visible=calendarInfo.Visible=calendarPanel.Visible=false;
            foreach(var q in quarters)q.Visible=false;
            foreach(var day in days.Values)day.Visible=false;
        }else if(library){
            shelf.Visible=hints.Visible=seasonBox.Visible=false;
            foreach(var b in shelfActions)b.Visible=false;
            foreach(var b in manageActions)b.Visible=false;
        }else{
            jobs.Visible=priorityHint.Visible=false;
            foreach(var b in filters)b.Visible=false;
            foreach(var b in jobActions)b.Visible=false;
        }
    }
    void DisplayPage(Page page){
        if(selectionHint!=""&&status.Text==selectionHint)status.Text="";
        selectionHint="";
        currentPage=page;
        for(int i=0;i<navigation.Count;i++){
            navigation[i].BackColor=i==(int)page?aqua:soft;
            navigation[i].ForeColor=i==(int)page?Color.White:ink;
        }
        search.PlaceholderText=library?"搜索番剧":"搜索任务";
        (search.Parent as SearchField)?.Align();
        if(home)search.Parent!.Visible=summary.Visible=false;
        SyncPageVisibility();
        filter=0;search.Clear();ArrangeWindow();UpdateHead();Render();
        if(home)calendarGrid.Invalidate();else if(page==Page.Downloads)FitColumns();
    }
    void ResizePosters(){
        if(shelf.Width<=0)return;
        int gap=LogicalToDeviceUnits(5),usable=shelf.Width-SystemInformation.VerticalScrollBarWidth-4;
        int columns=Math.Max(3,usable/LogicalToDeviceUnits(140));
        int w=Math.Max(64,usable/columns-2*gap);
        var size=new Size(w,(int)(w*1.4)+LogicalToDeviceUnits(49));
        var padding=new Padding(gap,0,gap,0);
        if(!shelf.Controls.OfType<Poster>().Any(p=>p.Size!=size||p.Margin!=padding))return;
        shelf.SuspendLayout();
        try{foreach(var p in shelf.Controls.OfType<Poster>())if(p.Size!=size||p.Margin!=padding){p.Margin=padding;p.Size=size;p.Invalidate();}}
        finally{shelf.ResumeLayout(true);}
        shelf.Invalidate(true);
    }
    async Task LoadCover(string id){
        if(IsFolderCard(id)||testing||covers.ContainsKey(id)||retryCover.GetValueOrDefault(id)>Environment.TickCount64)return;
        covers[id]=null;
        try{
            var path=ScheduleOf(id)?.Cover;
            var pic=await Covers.Load(id,string.IsNullOrEmpty(path)?null:path);
            if(IsDisposed){pic?.Dispose();return;}
            if(pic==null){
                covers.Remove(id);retryCover[id]=Environment.TickCount64+60000;
                return;
            }
            retryCover.Remove(id);
            covers[id]=pic;
            foreach(var c in shelf.Controls.OfType<Poster>().Where(p=>p.Id==id)){c.Cover=pic;c.Invalidate();}
        }catch{covers.Remove(id);}
    }
    void UpdateShelf(){
        RefreshDayLabel();
        var groups=Episodes().Where(e=>!state.Blocked.Contains(e.Id)||e.Job!=null).GroupBy(e=>e.Id).ToDictionary(g=>g.Key);
        // A directly-followed show is visible immediately, even before its first
        // new episode after subscribing has been published/downloaded.
        var waitingIds=DirectStore.All.Values.Where(s=>!groups.ContainsKey(s.Id)).ToDictionary(s=>s.Id,s=>s.Title);
        var map=groups.Values.Select(g=>(Key:g.Key,Name:g.First().Name)).Concat(waitingIds.Select(p=>(Key:p.Key,Name:p.Value)))
            .Where(p=>VisibleShow(p.Key,p.Name)).OrderBy(p=>p.Name).ToArray();
        var cards=shelf.Controls.OfType<Poster>().ToArray();
        if(!cards.Select(p=>(p.Id,p.Text)).SequenceEqual(map) || (cards.Length==0&&shelf.Controls.Count==0)){
            var scroll=shelf.AutoScrollPosition;
            var wanted=map.ToHashSet();
            var kept=cards.Where(p=>wanted.Contains((p.Id,p.Text))).ToDictionary(p=>p.Id);
            shelf.SuspendLayout();
            try{
            foreach(var child in shelf.Controls.Cast<Control>().ToArray()){
                if(child is Poster keep&&kept.ContainsKey(keep.Id))continue;
                child.Dispose();
            }
            int pos=0;
            foreach(var (id,name) in map){
                int at=pos++;
                if(kept.TryGetValue(id,out var prior)){
                    if(shelf.Controls[at]!=prior)shelf.Controls.SetChildIndex(prior,at);
                    continue;
                }
                var p=new Poster(id,name){Font=small,Cover=covers.GetValueOrDefault(id)};
                shelf.Controls.Add(p);shelf.Controls.SetChildIndex(p,at);
                void OpenPoster(){
                    if(IsFolderCard(id))BrowseLocal(id,name);
                    else OpenDetails(id,name);
                }
                p.MouseClick+=(_,e)=>{
                    if(e.Button!=MouseButtons.Left)return;
                    if(managing)PickPoster(p,ModifierKeys);
                    else OpenPoster();
                };
                var menu=new TrayStrip();
                if(!IsFolderCard(id)){
                    var latest=new ToolStripMenuItem("只追最新集"){Tag=1};
                    menu.Items.Add(latest);
                    menu.Items.Add(new ToolStripSeparator());
                    var planItem=new ToolStripMenuItem("仅此番下载计划…");
                    var select=menu.Items.Add("选集下载…",null,(_,_)=>_=DownloadDirectAvailable([id],false,choose:true));
                    menu.Items.Add(planItem);
                    var separator=new ToolStripSeparator();menu.Items.Add(separator);
                    var cancel=menu.Items.Add("取消追番",null,(_,_)=>Unsubscribe(id));
                    menu.Opening+=(_,_)=>{
                        bool followed=DirectStore.All.ContainsKey(id);
                        bool unfollow=followed||prefs.MikanEnabled&&Shows().ContainsKey(id);
                        latest.Checked=prefs.LatestOnly.Contains(id);latest.Enabled=!busy&&!working;
                        separator.Visible=select.Visible=followed;
                        cancel.Visible=unfollow;
                        select.Enabled=planItem.Enabled=followed&&!busy&&!working&&!directPlanning;
                        cancel.Enabled=unfollow&&!busy&&!working&&!directPlanning;
                    };
                    latest.Click+=(_,_)=>SetLatest(id,!prefs.LatestOnly.Contains(id));
                    planItem.Click+=(_,_)=>PlanDownloads(id);
                }else{
                    menu.Items.Add("浏览文件夹",null,(_,_)=>OpenPoster());
                    menu.Items.Add("打开目录",null,(_,_)=>{
                        var folder=state.Jobs.Values.FirstOrDefault(j=>j.Local&&IdOf(j.Key)==id)?.Folder;
                        if(Directory.Exists(folder))OpenDownloadFolder(folder);
                    });
                }
                p.ContextMenuStrip=menu;
                p.Disposed+=(_,_)=>menu.Dispose();
                p.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Space){e.SuppressKeyPress=true;if(managing)PickPoster(p,e.Modifiers);else OpenPoster();}};
                if(p.Cover==null&&!IsFolderCard(id))
                {
                    p.OnFirstPaint=()=>_=LoadCover(id);
                    // Start decoding while the layout is still settling instead of
                    // waiting for the first WM_PAINT of every newly created poster.
                    _=LoadCover(id);
                }
            }
            if(map.Length==0){
                shelf.Controls.Add(new Label{Text=EmptyShelf(),AutoSize=true,ForeColor=muted});
                if(ShowOnboarding())AddOnboardingButton(shelf);
            }
            ResizePosters();
            }finally{shelf.ResumeLayout(true);}
            if(kept.Count>0&&scroll.Y<0&&shelf.AutoScrollPosition!=scroll)shelf.AutoScrollPosition=new Point(0,-scroll.Y);
        }
        if(map.Length==0&&shelf.Controls[0] is Label empty){
            empty.Text=EmptyShelf();
            var onboarding=shelf.Controls.OfType<SoftButton>().FirstOrDefault(b=>b.Text=="去新番表追番");
            if(onboarding!=null)onboarding.Visible=ShowOnboarding();
            else if(ShowOnboarding())AddOnboardingButton(shelf);
        }
        if(managing)picked.IntersectWith(map.Select(p=>p.Key));
        else{picked.Clear();anchor=null;}
        foreach(var p in shelf.Controls.OfType<Poster>()){
            if(retryCover.TryGetValue(p.Id,out var retry)&&retry<=Environment.TickCount64&&p.Bounds.IntersectsWith(shelf.ClientRectangle))_=LoadCover(p.Id);
            var list=groups.TryGetValue(p.Id,out var existing)?existing.ToArray():Array.Empty<Episode>();
            int done=list.Count(e=>e.Job?.Local==true||e.Job is {} owned&&tasks.TryGetValue(e.Hash,out var observed)&&Own(owned,observed)&&observed.progress>=1);
            string day="";
            if(ScheduleOf(p.Id) is {} airing){
                string clock=ScheduleClock(airing.Updated);
                day=CalendarGrid.Week[airing.Day]+(clock.Length>0?" "+clock:"")+" · ";
            }
            string info=IsFolderCard(p.Id)?$"本地文件夹 · {list.Length} 个视频":waitingIds.ContainsKey(p.Id)?day+"等待新集":$"{day}{done}/{list.Length} 集"+(list.Any(e=>state.Choices.ContainsKey(e.Key))?" · 待选":"");
            if(p.Info!=info||p.Picked!=picked.Contains(p.Id)){
                p.Info=info;p.Picked=picked.Contains(p.Id);p.Invalidate();
            }
        }
        UpdateSelection();
    }
    static string ScheduleClock(string updated){
        var m=Regex.Match(updated??"",@"(?<![0-9])(?:[01]?[0-9]|2[0-3]):[0-5][0-9](?![0-9])");
        return m.Success?m.Value:"";
    }
    bool ShowOnboarding()=>!Linked&&state.Jobs.Count==0&&DirectStore.All.Count==0&&
        (shelfSeason==0||shelfSeason==Quarter(DateTime.Today))&&
        (shelfDay<0||shelfDay==Weekday(DateTime.Today))&&search.Text.Trim().Length==0;
    void AddOnboardingButton(Control parent){
        var b=new SoftButton{Text="去新番表追番",Symbol="\uE787",BackColor=aqua,ForeColor=Color.White,
            Width=LogicalToDeviceUnits(176),Height=LogicalToDeviceUnits(37)};
        b.Click+=(_,_)=>CalendarView();b.AccessibleName="去新番表追番";b.Margin=new Padding(LogicalToDeviceUnits(10),LogicalToDeviceUnits(8),0,0);
        parent.Controls.Add(b);
    }
    void SetLatest(string id,bool enabled){
        if(busy){status.Text="正在同步，请稍后再修改追更设置。";return;}
        int last=Episodes().Where(e=>e.Id==id).Select(e=>e.Number).DefaultIfEmpty(0).Max();
        if(enabled){
            prefs.LatestOnly.Add(id);
            prefs.SetFollow(id,Math.Max(0,last-1),true);
            prefs.Requested.RemoveWhere(k=>k.StartsWith(id+"-",StringComparison.Ordinal)&&k!=id+"-"+last);
        }else{
            prefs.LatestOnly.Remove(id);
            prefs.SetFollow(id,last,null);
        }
        prefs.Save();next=DateTime.Now;
        status.Text=enabled?"已开启最新集追更，已有任务不变。":"已关闭仅最新集，往期可手动补选。";
        UpdateShelf();
    }
    void PickPoster(Poster p,Keys modifiers){
        if(!managing)return;
        if(modifiers.HasFlag(Keys.Shift)&&anchor!=null){
            var ids=shelf.Controls.OfType<Poster>().Select(c=>c.Id).ToList();
            int a=ids.IndexOf(anchor),b=ids.IndexOf(p.Id);
            if(a<0)a=b;
            if(!modifiers.HasFlag(Keys.Control))picked.Clear();
            foreach(var id in ids.GetRange(Math.Min(a,b),Math.Abs(a-b)+1))picked.Add(id);
        }else if(modifiers.HasFlag(Keys.Control)){
            if(!picked.Add(p.Id))picked.Remove(p.Id);anchor=p.Id;
        }else if(!picked.Add(p.Id))picked.Remove(p.Id);
        else anchor=p.Id;
        UpdateShelf();
    }
    internal static HashSet<string> DirectPlanScope(IEnumerable<string> order,HashSet<string> picked)=>
        order.Where(id=>picked.Count==0||picked.Contains(id)).ToHashSet();
    int visibleJobCount;
    string selectionHint="",hintHash="";
    void UpdateSelection(){
        var row=!home&&!library&&jobs.SelectedItems.Count==1?jobs.SelectedItems[0]:null;
        string hint=row?.ToolTipText??"";
        if(selectionHint!=hint||hint!=""&&hintHash!=row?.Name){
            if(selectionHint!=""&&status.Text==selectionHint)status.Text="";
            hintHash=row?.Name??"";
            selectionHint=busy||working?"":hint;
            if(selectionHint!="")status.Text=selectionHint;
        }
        if(!home&&!library){
            int count=jobs.SelectedIndices.Count;
            priorityHint.Text=count>0?$"已选 {count} 项":"";
            selectJobs.Enabled=visibleJobCount>0;
            selectJobs.Text=count>0&&count==visibleJobCount?"取消全选":"全选";
            jobActions[0].Enabled=visibleJobCount>0;
            jobActions[0].AccessibleDescription=count>0?"只移除所选任务，默认保留文件。":"清空全部任务，包括筛选外的任务，默认保留文件。";
            jobActions[0].Text=count>0?"移除所选":"清空全部";
            var pickedTasks=Selected().Where(j=>!j.Local&&tasks.TryGetValue(j.Hash,out var t)&&Own(j,t)).Select(j=>tasks[j.Hash]).ToArray();
            bool retry=count==1&&pickedTasks is [var task]&&Retryable(task);
            jobActions[1].Text=retry?"重试":"开始";
            jobActions[1].Enabled=!waitingRetry&&!busy&&!working&&!PausedQueue&&!changingPause&&!proxyConflict&&
                (retry||pickedTasks.Any(t=>t.progress<1&&Stopped(t)));
            jobActions[2].Enabled=!busy&&!working&&!PausedQueue&&pickedTasks.Any(Active);
        }
        hints.Text=managing?$"批量管理 · 已选 {picked.Count} 部":"";
        var posters=ShelfPosters().ToArray();
        bool all=posters.Length>0&&posters.All(p=>picked.Contains(p.Id));
        if(selectAllShelf!=null)selectAllShelf.Text=all?"取消全选":"全选";
        planButton.BackColor=aqua;planButton.ForeColor=Color.White;
    }
    Job[] Selected()=>jobs.SelectedItems.Cast<ListViewItem>().Select(i=>i.Tag).OfType<Job>().ToArray();
    protected override bool ProcessCmdKey(ref Message m,Keys key){
        if(key==Keys.F5){_=RefreshAll();return true;}
        if(key==(Keys.Control|Keys.Tab)){SelectPage(home?Page.Library:library?Page.Downloads:Page.Calendar);return true;}
        if(home){
            if(key==(Keys.Control|Keys.F)){calendarQuery.Focus();calendarQuery.SelectAll();return true;}
            if(key==Keys.Escape){calendarQuery.Clear();return true;}
            return base.ProcessCmdKey(ref m,key);
        }
        if(key==(Keys.Control|Keys.F)){search.Focus();search.SelectAll();return true;}
        if(key==Keys.Escape){
            if(search.Text.Length>0)search.Clear();
            else if(library&&managing)ExitManage();
            else{anchor=null;picked.Clear();jobPicked.Clear();ApplyJobSelection();if(library)UpdateShelf();}
            return true;
        }
        if(search.Focused)return base.ProcessCmdKey(ref m,key);
        if(key==(Keys.Control|Keys.A)){
            if(library){
                if(!managing)return base.ProcessCmdKey(ref m,key);
                SelectAllShelf(true);
            }
            else SelectJobs(true);
            return true;
        }
        if(key==(Keys.Control|Keys.D)){OpenSelection(false);return true;}
        if(!library&&jobs.Focused){
            if(key==(Keys.Shift|Keys.F10)){jobs.ShowKeyboardMenu();return true;}
            if(key==Keys.Delete){if(jobs.SelectedItems.Count>0)_=ClearCompletedDownloads(requireSelection:true);return true;}
            if(key==Keys.Enter){_=Act("play");return true;}
            if(key==(Keys.Control|Keys.C)){_=Act("copy");return true;}
            if(key==Keys.Space){_=Act(Selected().All(j=>tasks.GetValueOrDefault(j.Hash)?.state=="stoppedDL")?"resume":"stop");return true;}
        }
        return base.ProcessCmdKey(ref m,key);
    }
}
