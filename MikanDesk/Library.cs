using System.Drawing.Drawing2D;
using System.Text.Json;
using System.Text.RegularExpressions;

class LibraryPrefs {
    public bool Dark {get;set;}
    public bool Floating {get;set;}=true;
    public bool MikanEnabled {get;set;}
    public bool Mirror {get;set;}
    public bool ManualNew {get;set;}=true;
    public bool AutoSwitchWeakSource {get;set;}
    public string CalendarSource {get;set;}="yuc";
    public string Engine {get;set;}="Default";
    public Dictionary<string,int> ManualThrough {get;set;}=new();
    public HashSet<string> LatestOnly {get;set;}=new();
    public HashSet<string> Requested {get;set;}=new();
    public HashSet<string> Resume {get;set;}=new();
    public Dictionary<string,string> Unsubscribed {get;set;}=new();
    public static LibraryPrefs Read(){
        if(!File.Exists("library.json"))return new();
        return JsonSerializer.Deserialize<LibraryPrefs>(File.ReadAllBytes("library.json"))??throw new InvalidDataException();
    }
    public void Save(){
        var path=Path.GetRandomFileName();
        File.WriteAllBytes(path,JsonSerializer.SerializeToUtf8Bytes(this));
        File.Move(path,"library.json",true);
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
    public string Info="";
    public Poster(string id,string name){
        Id=id;Text=name;AccessibleName=name;AccessibleRole=AccessibleRole.PushButton;
        Cursor=Cursors.Hand;DoubleBuffered=true;ResizeRedraw=true;TabStop=true;SetStyle(ControlStyles.Selectable,true);
        SetStyle(ControlStyles.StandardClick|ControlStyles.StandardDoubleClick,true);
    }
    protected override void OnPaint(PaintEventArgs e){
        if(OnFirstPaint is {} load){
            OnFirstPaint=null;
            load();
        }
        e.Graphics.Clear(Parent!.BackColor);
        Draw(e.Graphics,this,ClientRectangle,Text,Info,Cover,Picked,Focused);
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
        using var path=new GraphicsPath();
        path.AddRoundedRectangle(new Rectangle(pad,pad,w,h),new Size(U(21),U(21)));
        using var fill=new SolidBrush(Cover==null?Desk.soft:owner.BackColor);g.FillPath(fill,path);
        if(Cover is {} art){
            float scale=Math.Min(w/(float)art.Width,h/(float)art.Height);
            float sw=art.Width*scale,sh=art.Height*scale;
            var state=g.Save();g.SetClip(path);
            g.DrawImage(art,new RectangleF(pad+(w-sw)/2,pad+(h-sh)/2,sw,sh));
            g.Restore(state);
        }else TextRenderer.DrawText(g,Text,Font,new Rectangle(U(10),pad,w-U(17),h),Desk.muted,TextFormatFlags.PreserveGraphicsTranslateTransform|TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        if(Picked||Focused){
            using var pen=new Pen(Desk.accent,U(3));g.DrawPath(pen,path);
            if(Picked){using var b=new SolidBrush(Color.Teal);g.FillEllipse(b,Width-U(32),U(10),U(22),U(22));
                TextRenderer.DrawText(g,"✓",Font,new Rectangle(Width-U(32),U(10),U(22),U(22)),Color.White,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);}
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
    SoftButton floatButton=null!;
    void ShowBall(bool value){
        prefs.Floating=value;prefs.Save();
        if(value){
            if(ball==null){
                ball=new FloatWindow(Display,()=>ShowBall(false));
            }
            ball.Show();nextView=DateTime.MinValue;
        }else ball?.Hide();
        floatButton.Text=value?"隐藏悬浮窗":"显示悬浮窗";
    }
    readonly LibraryPrefs prefs=LibraryPrefs.Read();
    readonly ShelfPanel shelf=new();
    readonly ToolTip tips=new(){ShowAlways=true,StripAmpersands=false,AutoPopDelay=30000,InitialDelay=200,ReshowDelay=50};
    readonly HashSet<string> picked=new();
    readonly Dictionary<string,Image?> covers=new();
    readonly Dictionary<string,long> retryCover=new();
    readonly List<SoftButton> shelfActions=new(),jobActions=new();
    readonly Label hints=new();
    enum Page { Calendar, Library, Downloads }
    Page currentPage;
    bool home=>currentPage==Page.Calendar;
    bool library=>currentPage==Page.Library;
    bool working,testing;
    string? anchor;
    readonly List<SoftButton> navigation=new();
    SoftButton openShelf=null!;
    SoftButton planButton=null!,addMagnet=null!,jobMagnet=null!;
    string site=>Feed.PreferMirror?"https://mikanime.tv":"https://mikanani.me";
    void Tip(Control c,string t)=>tips.SetToolTip(c,t);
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
        foreach(var j in state.Jobs.Values){var id=IdOf(j.Key);yield return new(j.Key,id,YucFeed.Name(id,j.Name),j.Episode,j.Title,j.Hash,j,null);}
        if(!testing&&!prefs.MikanEnabled)yield break;
        foreach(var p in state.Choices.Concat(state.Pending).DistinctBy(p=>p.Key)){
            if(state.Jobs.ContainsKey(p.Key))continue;
            var s=p.Value.Series;var e=p.Value.Entry;
            yield return new(p.Key,s.Id,YucFeed.Name(s.Id,s.Name),e.Number,e.Title,e.Hash,null,p.Value);
        }
    }
    Dictionary<string,string> Shows()=>Episodes().Where(e=>!state.Blocked.Contains(e.Id)||e.Job!=null)
        .GroupBy(e=>e.Id).OrderBy(g=>g.First().Name).ToDictionary(g=>g.Key,g=>g.First().Name);
    void BuildLibrary(){
        floatButton=Btn(prefs.Floating?"隐藏悬浮窗":"显示悬浮窗",28,539,181,()=>ShowBall(!prefs.Floating),icon:"\uE8A7");
        Place(shelf,251,166,745,384);shelf.BackColor=paper;
        navigation.Add(Btn("新番表",257,78,105,CalendarView,icon:"\uE787"));
        navigation.Add(Btn("我的番剧",370,78,105,()=>Switch(true)));
        navigation.Add(Btn("下载列表",483,78,105,()=>Switch(false)));
        Caption(hints,"",578,124,194,35,muted,9);
        openShelf=Btn("播放",257,598,102,()=>OpenSelection(true),true,"\uE768");
        planButton=Btn("计划下载",494,598,110,PlanDownloads);
        shelfActions.AddRange([openShelf,Btn("选集下载",368,598,117,()=>OpenSelection(false),icon:"\uE896"),
            planButton,Btn("退订",901,598,86,Unsubscribe,icon:"\uE8F8"),
            Btn("打开目录",771,598,119,OpenFolderMenu,icon:"\uED25")]);
        shelfActions[3].ForeColor=pink;shelfActions[3].BackColor=rose;
        BuildSchedule();
        Tip(shelfActions[1],"勾选要保留下载的集数。未勾选的已有任务只暂停，不删除文件。");
        Tip(shelfActions[2],"全部最新/从第1集补齐：可并发波次或按番逐部，支持调番顺序、全局与单番集数方向。");
        Tip(shelfActions[3],"取消直连追番，保留已添加的下载和文件。");
        addMagnet=Btn("添加磁链",610,598,116,AddDownloadDialog);shelfActions.Add(addMagnet);Tip(addMagnet,"粘贴磁力链接，添加到内置下载器");
        jobActions.AddRange([Btn("播放",257,598,90,()=>_=Act("play"),true,"\uE768"),
            Btn("暂停",355,598,83,()=>_=Act("stop"),icon:"\uE769"),Btn("继续",446,598,83,()=>_=Act("resume"),icon:"\uE768"),
            Btn("下载方式",537,598,109,()=>_=Act("change")),Btn("选集下载",654,598,115,()=>OpenSelection(false)),
            Btn("打开目录",868,598,119,OpenFolderMenu,icon:"\uED25")]);
        jobMagnet=Btn("添加磁链",774,598,88,AddDownloadDialog);jobActions.Add(jobMagnet);Tip(jobMagnet,"粘贴磁力链接，添加到内置下载器");
        jobs.SelectedIndexChanged+=(_,_)=>UpdateSelection();
        var menu=new ContextMenuStrip();
        foreach(var (title,action) in new[]{("播放   Enter","play"),("暂停所选","stop"),("继续所选","resume"),("换下载器…","change"),("复制原目录","copy"),("打开目录","folder")})
            menu.Items.Add(title,null,(_,_)=>_=Act(action));
        BindPriority();
        jobs.ContextMenuStrip=menu;
        foreach(var b in jobActions)b.Visible=false;jobs.Visible=false;
        shelf.Resize+=(_,_)=>ResizePosters();
        FormClosed+=(_,_)=>{foreach(var pic in covers.Values)pic?.Dispose();};
    }
    void CalendarView()=>SelectPage(Page.Calendar);
    void Switch(bool show)=>SelectPage(show?Page.Library:Page.Downloads);
    void SelectPage(Page page){
        currentPage=page;
        bool downloads=page==Page.Downloads;
        for(int i=0;i<navigation.Count;i++){
            navigation[i].BackColor=i==(int)page?aqua:soft;
            navigation[i].ForeColor=i==(int)page?Color.White:ink;
        }
        calendarPanel.Visible=home;
        search.Parent!.Visible=!home;
        priorityHint.Visible=downloads;jobs.Visible=downloads;shelf.Visible=hints.Visible=seasonBox.Visible=library;
        search.PlaceholderText=library?"搜索番剧":"搜索番名或字幕组";
        (search.Parent as SearchField)?.Align();
        foreach(var b in shelfActions)b.Visible=library;
        foreach(var b in jobActions)b.Visible=downloads;
        bool room=ClientSize.Width>=LogicalToDeviceUnits(DesignWidth);
        addMagnet.Visible=library&&room;jobMagnet.Visible=downloads&&room;
        filter=0;search.Clear();UpdateHead();Render();ArrangeWindow();
        if(home){EnsureCalendar();calendarGrid.RefreshTiles();calendarGrid.Focus();}
        else if(library)shelf.Focus();else {FitColumns();jobs.Focus();}
    }
    void ResizePosters(){
        if(shelf.Width<=0)return;
        int gap=LogicalToDeviceUnits(5),usable=shelf.Width-SystemInformation.VerticalScrollBarWidth-4;
        int columns=Math.Max(3,usable/LogicalToDeviceUnits(140));
        int w=Math.Max(64,usable/columns-2*gap);
        var size=new Size(w,(int)(w*1.4)+LogicalToDeviceUnits(49));
        var padding=new Padding(gap,0,gap,0);
        if(shelf.Controls.Count==0||shelf.Controls[0] is not Poster first||first.Size==size&&first.Margin==padding)return;
        shelf.SuspendLayout();
        try{foreach(var p in shelf.Controls.OfType<Poster>()){p.Margin=padding;p.Size=size;p.Invalidate();}}
        finally{shelf.ResumeLayout(true);}
        shelf.Invalidate(true);
    }
    async Task LoadCover(string id){
        if(testing||covers.ContainsKey(id)||retryCover.GetValueOrDefault(id)>Environment.TickCount64)return;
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
        var groups=Episodes().Where(e=>!state.Blocked.Contains(e.Id)||e.Job!=null).GroupBy(e=>e.Id).ToDictionary(g=>g.Key);
        // A directly-followed show is visible immediately, even before its first
        // new episode after subscribing has been published/downloaded.
        var waitingIds=DirectStore.All.Values.Where(s=>!groups.ContainsKey(s.Id)).ToDictionary(s=>s.Id,s=>s.Title);
        var map=groups.Values.Select(g=>(Key:g.Key,Name:g.First().Name)).Concat(waitingIds.Select(p=>(Key:p.Key,Name:p.Value)))
            .Where(p=>VisibleShow(p.Key,p.Name)).OrderBy(p=>p.Name).ToArray();
        var cards=shelf.Controls.OfType<Poster>().ToArray();
        if(!cards.Select(p=>p.Id).SequenceEqual(map.Select(p=>p.Key)) || (cards.Length==0&&shelf.Controls.Count==0)){
            shelf.SuspendLayout();
            foreach(var old in cards)tips.SetToolTip(old,null);
            while(shelf.Controls.Count>0)shelf.Controls[0].Dispose();
            foreach(var (id,name) in map){
                var p=new Poster(id,name){Font=small,Cover=covers.GetValueOrDefault(id)};
                shelf.Controls.Add(p);Tip(p,name);
                p.Click+=(_,_)=>PickPoster(p);
                var menu=new TrayStrip();
                var latest=new ToolStripMenuItem("只追最新集"){Tag=1};
                menu.Items.Add(latest);
                menu.Items.Add(new ToolStripSeparator());
                var planItem=new ToolStripMenuItem("下载计划…");
                menu.Items.Add(planItem);
                menu.Opening+=(_,_)=>{latest.Checked=prefs.LatestOnly.Contains(id);latest.Enabled=!busy&&!working;planItem.Enabled=DirectStore.All.ContainsKey(id)&&!busy&&!working&&!directPlanning;};
                latest.Click+=(_,_)=>SetLatest(id,!prefs.LatestOnly.Contains(id));
                planItem.Click+=(_,_)=>{picked.Clear();picked.Add(id);UpdateShelf();PlanDownloads();};
                p.ContextMenuStrip=menu;
                p.Disposed+=(_,_)=>menu.Dispose();
                p.DoubleClick+=(_,_)=>{
                    picked.Clear();picked.Add(p.Id);anchor=p.Id;UpdateShelf();OpenSelection(true);
                };
                p.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Space){e.SuppressKeyPress=true;picked.Clear();picked.Add(p.Id);anchor=p.Id;UpdateShelf();OpenSelection(true);}};
                if(p.Cover==null)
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
            ResizePosters();shelf.ResumeLayout(true);
        }
        if(map.Length==0&&shelf.Controls[0] is Label empty){
            empty.Text=EmptyShelf();
            var onboarding=shelf.Controls.OfType<SoftButton>().FirstOrDefault(b=>b.Text=="去新番表追番");
            if(onboarding!=null)onboarding.Visible=ShowOnboarding();
            else if(ShowOnboarding())AddOnboardingButton(shelf);
        }
        picked.IntersectWith(map.Select(p=>p.Key));
        foreach(var p in shelf.Controls.OfType<Poster>()){
            if(retryCover.TryGetValue(p.Id,out var retry)&&retry<=Environment.TickCount64&&p.Bounds.IntersectsWith(shelf.ClientRectangle))_=LoadCover(p.Id);
            var list=groups.TryGetValue(p.Id,out var existing)?existing.ToArray():Array.Empty<Episode>();
            int done=list.Count(e=>e.Job?.Local==true||tasks.GetValueOrDefault(e.Hash) is {progress:>=1});
            string day=ScheduleOf(p.Id) is {} a?CalendarGrid.Week[a.Day]+" · ":"";
            string info=waitingIds.ContainsKey(p.Id)?day+"等待新集":$"{day}{done}/{list.Length} 集"+(list.Any(e=>state.Choices.ContainsKey(e.Key))?" · 待选":"");
            if(p.Info!=info||p.Picked!=picked.Contains(p.Id)){
                p.Info=info;p.Picked=picked.Contains(p.Id);p.Invalidate();
            }
        }
        UpdateSelection();
    }
    bool ShowOnboarding()=>!Linked&&state.Jobs.Count==0&&DirectStore.All.Count==0&&shelfSeason==0&&search.Text.Trim().Length==0;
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
    void PickPoster(Poster p){
        if(ModifierKeys.HasFlag(Keys.Shift)&&anchor!=null){
            var ids=shelf.Controls.OfType<Poster>().Select(c=>c.Id).ToList();
            int a=ids.IndexOf(anchor),b=ids.IndexOf(p.Id);
            if(a<0)a=b;
            if(!ModifierKeys.HasFlag(Keys.Control))picked.Clear();
            foreach(var id in ids.GetRange(Math.Min(a,b),Math.Abs(a-b)+1))picked.Add(id);
        }else if(ModifierKeys.HasFlag(Keys.Control)){
            if(!picked.Add(p.Id))picked.Remove(p.Id);anchor=p.Id;
        }else if(!picked.Add(p.Id))picked.Remove(p.Id);
        else anchor=p.Id;
        UpdateShelf();
    }
    internal static HashSet<string> DirectPlanScope(IEnumerable<string> order,HashSet<string> picked)=>
        order.Where(id=>picked.Count==0||picked.Contains(id)).ToHashSet();
    void UpdateSelection(){
        hints.Text=picked.Count==0?"":"已选 "+picked.Count+" 部";
        if(!library&&jobActions.Count>0)jobActions[0].Text=jobs.SelectedItems.Count>1?"选集":"播放";
        var plan=DirectPlanStore.Data;
        string planText=plan.Active&&plan.Queue.Count>0?$"计划中 {plan.Queue.Count} 集":"计划下载";
        bool highlight=plan.Active&&plan.Queue.Count>0;
        if(planButton.Text!=planText)planButton.Text=planText;
        planButton.BackColor=highlight?mint:soft;planButton.ForeColor=highlight?accent:ink;
        Tip(planButton,highlight?$"下载计划进行中，剩余 {plan.Queue.Count} 集；点击可查看、替换或结束计划。":"全部最新/从第1集补齐：支持并发波次或逐部补番。");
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
        if(key==Keys.Escape){if(search.Text.Length>0)search.Clear();else{picked.Clear();jobs.SelectedItems.Clear();UpdateShelf();}return true;}
        if(search.Focused)return base.ProcessCmdKey(ref m,key);
        if(key==(Keys.Control|Keys.A)){
            if(library){picked.UnionWith(shelf.Controls.OfType<Poster>().Select(p=>p.Id));UpdateShelf();}
            else {jobs.BeginUpdate();foreach(ListViewItem i in jobs.Items)i.Selected=true;jobs.EndUpdate();}
            return true;
        }
        if(key==(Keys.Control|Keys.D)){OpenSelection(false);return true;}
        if(!library&&jobs.Focused){
            if(key==Keys.Enter){_=Act("play");return true;}
            if(key==(Keys.Control|Keys.C)){_=Act("copy");return true;}
            if(key==Keys.Space){_=Act(Selected().All(j=>tasks.GetValueOrDefault(j.Hash)?.state=="stoppedDL")?"resume":"stop");return true;}
        }
        return base.ProcessCmdKey(ref m,key);
    }
}
