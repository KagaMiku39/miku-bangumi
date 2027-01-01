using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;

record Airing(string Id,string Name,string Cover,int Day,string Updated,string MikanId="",bool Openable=false);
static class Seasons {
    static string Take(string s,string pattern)=>Regex.Match(s,pattern,RegexOptions.Singleline,TimeSpan.FromMilliseconds(250)).Groups[1].Value;
    public static List<Airing> Parse(string html){
        // Mikan numbers Sunday as 0 and places movies and OVAs in separate groups.
        var items=new Dictionary<string,Airing>();
        var groups=Regex.Split(html,@"data-dayofweek=""([0-9]{1,2})""");
        for(int i=1;i+1<groups.Length;i+=2){
            int day=int.Parse(groups[i]) switch{0=>7,>=7=>0,var d=>d};
            foreach(var row in groups[i+1].Split("</li>",StringSplitOptions.RemoveEmptyEntries)){
                var link=Regex.Match(row,@"<a\b[^>]*\bhref=""/Home/Bangumi/([1-9][0-9]{0,8})""[^>]*>([^<]+)</a>");
                if(!link.Success)continue;
                string id=link.Groups[1].Value;
                string title=Take(link.Value,@"\btitle=""([^""]+)""");
                var name=WebUtility.HtmlDecode(title==""?link.Groups[2].Value:title).Trim();
                if(name.Length is 0 or >300)continue;
                string pic=Take(row,@"\bdata-src=""([^""?]+)");
                if(!Covers.ValidCover(pic))pic=Take(row,@"\ssrc=""([^""?]+)");
                if(!Covers.ValidCover(pic))pic="";
                string updated=Take(row,@"class=""(?:date-text|yz-card__date)"">\s*[0-9]{4}/([0-9]{2}/[0-9]{2})");
                if(items.TryGetValue(id,out var old)){
                    if(old.Day!=0||day==0)continue;
                    if(pic=="")pic=old.Cover;
                }
                items[id]=new(id,name,pic,day,updated);
            }
        }
        return items.Values.ToList();
    }
    internal static string Endpoint(int season){
        int year=season/100,month=season%100;
        if(year is <2012 or >9999||month is not (1 or 4 or 7 or 10))throw new ArgumentException(nameof(season));
        var quarter="冬春夏秋"[(month-1)/3];
        return $"/Home/BangumiCoverFlowByDayOfWeek?year={year}&seasonStr={Uri.EscapeDataString(quarter.ToString())}";
    }
    static string FileInCache(string name){
        var dir=Directory.CreateDirectory("calendar");
        if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException();
        var file=Path.Combine(dir.FullName,name);
        if(File.Exists(file)&&File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
        return file;
    }
    internal static Dictionary<int,List<Airing>> LocalIndex(){
        var result=new Dictionary<int,List<Airing>>();
        if(!Directory.Exists("calendar")||File.GetAttributes("calendar").HasFlag(FileAttributes.ReparsePoint))return result;
        foreach(var path in Directory.EnumerateFiles("calendar","mikan-*.html").OrderDescending().Take(64)){
            var match=Regex.Match(Path.GetFileName(path),@"^mikan-(20[0-9]{2}(?:01|04|07|10))\.html$");
            if(!match.Success)continue;
            try{
                var file=new FileInfo(FileInCache(Path.GetFileName(path)));
                if(file.Length is >0 and <5*1024*1024){
                    var rows=Parse(File.ReadAllText(file.FullName));
                    if(rows.Count>0)result[int.Parse(match.Groups[1].Value)]=rows;
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(RegexMatchTimeoutException){}
        }
        return result;
    }
    static async Task Save(string file,byte[] data){
        var temp=file+Guid.NewGuid().ToString("N");
        try{await File.WriteAllBytesAsync(temp,data);File.Move(temp,file,true);}finally{File.Delete(temp);}
    }
    internal static bool Accept(int count,int old)=>count>0&&count*5L>=old*4L;
    internal static string Stamp(int season)=>File.GetLastWriteTime(FileInCache($"mikan-{season}.html")).ToString("yyyy-MM-dd HH:mm");
    public static async Task<(List<Airing>,bool)> Read(int season,CancellationToken token,Action<List<Airing>>? preview=null,
        Func<CancellationToken,Task<byte[]>>? request=null){
        var endpoint=Endpoint(season);
        string path=FileInCache($"mikan-{season}.html");
        var cached=new List<Airing>();
        if(File.Exists(path)&&new FileInfo(path).Length<5*1024*1024){
            try{
                cached=Parse(await File.ReadAllTextAsync(path,token));
                if(cached.Count>0&&File.GetLastWriteTimeUtc(path)>DateTime.UtcNow.AddHours(-4))return(cached,false);
            }catch(Exception e) when(e is IOException or RegexMatchTimeoutException){}
        }
        if(cached.Count>0)preview?.Invoke(cached);
        bool empty=false;
        foreach(var (client,host) in Covers.PublicRoutes(publicSchedule:true).Take(request==null?int.MaxValue:1)){
            token.ThrowIfCancellationRequested();
            try{
                var bytes=await (request?.Invoke(token)??client.GetByteArrayAsync("https://"+host+endpoint,token));
                var html=System.Text.Encoding.UTF8.GetString(bytes);
                if(string.IsNullOrWhiteSpace(html)){empty=true;break;}
                if(!html.TrimEnd().EndsWith("</div>",StringComparison.Ordinal)&&!html.TrimEnd().EndsWith("</section>",StringComparison.Ordinal))continue;
                var items=Parse(html);
                if(!Accept(items.Count,cached.Count))continue;
                if(request==null)Covers.RouteWorked(client,host);
                token.ThrowIfCancellationRequested();
                try{await Save(path,bytes);}catch(IOException){}catch(UnauthorizedAccessException){}
                return(items,false);
            }catch(HttpRequestException ex){if(ex.StatusCode==HttpStatusCode.TooManyRequests)break;}
            catch(OperationCanceledException) when(!token.IsCancellationRequested){}
            catch(Exception e) when(e is IOException or RegexMatchTimeoutException){}
        }
        token.ThrowIfCancellationRequested();
        if(cached.Count>0)return(cached,true);
        if(empty)return ([],false);
        throw new InvalidDataException();
    }
}

partial class Desk {
    Action<string> OpenCalendarLink=Open;
    readonly Panel calendarPanel=new();
    // The calendar's own top row shares its band with the download list's
    // filter tabs, so the page switch has to put these buttons away itself.
    internal readonly List<SoftButton> quarters=new();
    internal readonly Dictionary<int,SoftButton> days=new();
    Label calendarInfo=null!;
    CalendarGrid calendarGrid=null!;
    TextBox calendarQuery=null!;
    Func<DateTime?,Task>? reloadCalendar;
    bool calendarStarted;
    void EnsureCalendar(){
        if(!home||!Visible||testing||calendarStarted||reloadCalendar==null)return;
        calendarStarted=true;
        _=reloadCalendar(null);
    }
    void BuildCalendar(DateTime initial){
        var f=calendarPanel;
        Place(f,207,74,795,518);
        bool mikan=prefs.MikanEnabled;
        CancellationTokenSource? historySearch=null;
        Airing[]? history=null;
        f.Disposed+=(_,_)=>historySearch?.Cancel();
        int year=initial.Year,q=(initial.Month-1)/3,day=-1;
        int Season()=>year*100+1+q*3;
        var years=Say(f,"",72,16,90,36,true);years.TextAlign=ContentAlignment.MiddleCenter;
        var info=calendarInfo=Say(this,"",213,608,237,31);
        var query=calendarQuery=new TextBox{PlaceholderText="搜索番剧",Font=Font,ForeColor=ink,MaxLength=150};
        Put(this,new SearchField(query),213,18,210,35);
        string summary="",notice="";
        var source=Say(f,"",0,0,0,0,true);
        source.BackColor=soft;source.Padding=new Padding(LogicalToDeviceUnits(6),0,0,0);
        source.Name="calendarSourceNotice";source.AutoEllipsis=true;
        source.TextAlign=ContentAlignment.MiddleLeft;
        Action? layoutNotice=null;
        void Notice(string value){
            notice=value;
            layoutNotice?.Invoke();
            source.AccessibleName=source.AccessibleDescription=value;
            source.Text=value;
        }
        var grid=calendarGrid=Put(f,new CalendarGrid{BackColor=paper,Font=small,LoadImages=!testing},18,118,870,470);
        void Details(Airing row){
            if(f.IsDisposed||!home||!f.Visible||!grid.Items.Contains(row))return;
            try{
                OpenCalendarLink("https://bgm.tv/subject_search/"+Uri.EscapeDataString(row.Name));
                summary=info.Text=$"Bangumi 搜索 · {row.Name}";
            }catch(Exception ex)when(ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException){
                summary=info.Text="无法打开 Bangumi，请检查默认浏览器。";
            }
        }
        grid.Describe=name=>info.Text=name??summary;
        grid.IsFollowed=IsDirectSubscribed;
        DirectSubscription MakeSubscription(Airing a){
            int season=Season();
            var parts=a.Id.Split('-');
            if(parts.Length>1&&int.TryParse(parts[1],out int value))season=value;
            return new DirectSubscription{Id=DirectId(a.Name),Title=a.Name,Query=DirectQuery(a.Name),Season=season,Day=a.Day,Cover=a.Cover,Updated=a.Updated,Baseline=-1};
        }
        async Task ToggleDirect(Airing a,bool automatic=true,bool choose=false){
            string key=TitleMatch.Key(a.Name);
            var existing=DirectStore.All.Values.FirstOrDefault(s=>TitleMatch.Key(s.Title)==key);
            if(existing!=null){
                ResetSwitchWatch();
                DirectStore.All.Remove(existing.Id);DirectStore.Save();
                DropDirectAddIntents(new[]{existing.Id});DropDirectSubscriptionPrefs(new[]{existing.Id});
                grid.RefreshTiles();
                status.Text="已取消追番";summary=info.Text=a.Name;
                UpdateDownloadControls();if(library)UpdateShelf();return;
            }
            if(BlockedByPause())return;
            var sub=MakeSubscription(a);string id=sub.Id;
            if(state.Blocked.Remove(id))state.Save();
            sub.FollowedUtc=DateTime.UtcNow;sub.IncludeCurrent=!choose;
            DirectStore.All[id]=sub;DirectStore.Save();grid.RefreshTiles();
            UpdateDownloadControls();status.Text="已追番 · 正在查询集数";
            summary=info.Text=a.Name;
            SearchResult? prepared=null;
            await EstablishDirectBaseline(sub,r=>prepared=r);
            if(f.IsDisposed||!DirectStore.All.TryGetValue(id,out var current)||current!=sub)return;
            grid.RefreshTiles();
            status.Text=sub.LastError.Length>0?"已追番 · 稍后自动重试":"已追番 · 等待更新";
            if(!automatic||sub.Baseline<=0)return;
            if(PausedQueue){status.Text="已追番 · 恢复后下载最新集";return;}
            if(directWorking||directPlanning||busy||working||switchRunning){
                sub.LastAttemptUtc=DateTime.MinValue;DirectStore.Save();
                status.Text="已追番 · 正在排队";return;
            }
            await DownloadDirectAvailable([id],false,skipRemoved:true,prepared:prepared);
        }
        Airing[] rows=[];
        grid.ToggleFollow=row=>_=ToggleDirect(row);
        async Task DownloadFromCalendar(Airing a,bool alsoFollow,bool choose=false,bool all=false){
            if(BlockedByPause())return;
            var key=TitleMatch.Key(a.Name);
            DirectSubscription? Existing()=>DirectStore.All.Values.FirstOrDefault(s=>TitleMatch.Key(s.Title)==key);
            var sub=Existing();
            if(sub==null&&alsoFollow){
                await ToggleDirect(a,false,choose);
                sub=Existing();
                if(sub==null||IsDisposed)return;
            }
            // One-off downloads must never appear in the persistent subscription list.
            var single=sub==null?MakeSubscription(a):null;
            await DownloadDirectAvailable([(sub??single!).Id],all,choose:choose,single:single);
        }
        grid.DownloadLatest=row=>_=DownloadFromCalendar(row,false);
        grid.ChooseDownload=row=>_=DownloadFromCalendar(row,true,true);
        grid.DownloadAll=row=>_=DownloadFromCalendar(row,false,all:true);
        grid.OpenTitle=id=>{var row=grid.Items.FirstOrDefault(a=>a.Id==id);if(row!=null)Details(row);};
        CancellationTokenSource fetch=new();
        bool cached=false;
        void SelectTab(SoftButton b,bool on){b.Quiet=true;b.BackColor=on?aqua:soft;b.ForeColor=on?Color.White:ink;}
        void Filter(bool reset=true){
            foreach(var (n,button) in days)SelectTab(button,n==day);
            string key=query.Text.Trim();
            if(history!=null){
                layoutNotice?.Invoke();
                grid.Bind(day<0?history:history.Where(a=>a.Day==day).ToArray());
                summary=info.Text=$"历季番剧 · {grid.Items.Count} 部";
                return;
            }
            if(rows.Length==0)return;
            if(reset)grid.Bind(day<0&&key.Length==0?rows:rows.Where(a=>(day<0||a.Day==day)&&
                a.Name.Contains(key,StringComparison.OrdinalIgnoreCase)).ToArray());
            int count=grid.Items.Count;
            info.Text=summary=(count==0?"暂无匹配":$"共 {count} 部")+(cached?" · 离线缓存":"")+(key.Length>0?" · Enter 搜历季":"");
        }
        void ClearHistory(){historySearch?.Cancel();historySearch=null;history=null;layoutNotice?.Invoke();}
        query.TextChanged+=(_,_)=>{ClearHistory();Filter();};
        async Task AllSeasons(string value){
            ClearHistory();
            using var cts=historySearch=new();
            try{
                day=-1;
                info.Text=summary="正在搜索历季番剧…";
                var remote=testing?Task.FromResult(new List<Airing>()):BangumiInfo.History(value,cts.Token);
                var local=await Task.Run(()=>BangumiInfo.CachedSeasons(value,cts.Token));
                if(cts.IsCancellationRequested)return;
                var current=rows.Where(x=>x.Name.Contains(value,StringComparison.OrdinalIgnoreCase));
                history=current.Concat(local).DistinctBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).ToArray();
                Filter();
                var extra=await remote;
                if(cts.IsCancellationRequested)return;
                history=history.Concat(extra).DistinctBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).ToArray();
                Filter();
            }catch(Exception ex)when(ex is not OutOfMemoryException){
                if(!cts.IsCancellationRequested)info.Text=summary=$"仅本地历季 · {grid.Items.Count} 部";
            }finally{if(historySearch==cts)historySearch=null;}
        }
        query.KeyDown+=(_,e)=>{
            if(e.KeyData==Keys.Enter){
                e.SuppressKeyPress=true;
                var value=query.Text.Trim();
                if(value.Length>0)_=AllSeasons(value);
            }else if(e.KeyData==Keys.Escape){e.SuppressKeyPress=true;query.Clear();}
        };
        async Task Load(){
            if(history!=null||historySearch!=null){ClearHistory();query.Clear();}
            fetch.Cancel();fetch.Dispose();fetch=new();
            var token=fetch.Token;
            Notice("");cached=false;
            years.Text=$"{year}";rows=[];grid.Bind([],seasonChanged:true);
            for(int i=0;i<4;i++)SelectTab(quarters[i],q==i);
            bool useYuc=(!mikan||prefs.CalendarSource!="mikan");
            Filter();info.Text=summary=useYuc?"正在读取 yuc.wiki…":"正在读取蜜柑…";
            int requested=Season();
            void ShowRows(List<Airing> items,bool offline,List<Airing>? indexRows=null){
                if(token.IsCancellationRequested)return;
                var ordered=items.OrderBy(a=>a.Day==0?8:a.Day).ToArray();
                bool changed=!rows.SequenceEqual(ordered);
                cached=offline;rows=ordered;
                BackfillDirectSchedule(ordered);
                var scheduled=items.Where(a=>a.Openable&&a.MikanId.Length>0).Select(a=>a with{Id=a.MikanId}).ToList();
                if(mikan)IndexSeason(requested,scheduled.Count>0?scheduled:(indexRows??items));
                Filter(changed);
            }
            if(!useYuc&&schedules.TryGetValue(requested,out var memory))ShowRows(memory.Values.ToList(),false);
            bool finished=false;
            try{
                if(!useYuc){
                    IProgress<List<Airing>> preview=new Progress<List<Airing>>(items=>{if(!finished)ShowRows(items,true);});
                    var result=await Task.Run(()=>Seasons.Read(requested,token,preview.Report),token);
                    finished=true;
                    if(token.IsCancellationRequested)return;
                    if(result.Item1.Count==0){
                        rows=[];grid.Bind([]);Notice("该季度暂无可用排期");info.Text=summary=notice;return;
                    }
                    Notice(result.Item2?"来源：蜜柑公共排期 · 离线缓存 "+Seasons.Stamp(requested):"");
                    ShowRows(result.Item1,result.Item2);
                }else{
                    IProgress<List<Airing>> preview=new Progress<List<Airing>>(items=>{
                        if(!finished&&!token.IsCancellationRequested){rows=items.OrderBy(a=>a.Day==0?8:a.Day).ToArray();Filter();}
                    });
                    var result=await Task.Run(()=>YucFeed.Read(requested,token,preview.Report,mikan),token);
                    if(token.IsCancellationRequested)return;
                    finished=true;Notice(result.Notice);
                    if(result.Rows.Count==0){
                        info.Text=summary=notice;
                        return;
                    }
                    ShowRows(result.Rows,result.Offline,result.Mikan);
                }
            }catch{
                finished=true;
                if(!token.IsCancellationRequested){
                    Notice("排期来源失败 · 点季度重试");info.Text=summary=notice;
                }
            }
        }
        var previous=Command(f,"‹",0,0,36,()=>{if(year>2012){year--;_=Load();}});
        var following=Command(f,"›",0,0,36,()=>{if(year<DateTime.Today.Year+1){year++;_=Load();}});
        for(int i=0;i<4;i++){
            int n=i;
            quarters.Add(Command(f,"冬春夏秋"[i]+"季",0,0,60,()=>{q=n;_=Load();}));
            quarters[i].SetQuarter(i,calendar:true);quarters[i].Font=strong;
        }
        foreach(int n in new[]{-1,1,2,3,4,5,6,7,0})
            days.Add(n,Command(f,n==-1?"全部":CalendarGrid.Week[n],0,0,60,()=>{day=n;Filter();}));
        var siteButton=Command(f,"",0,0,130,()=>OpenCalendarLink(site));
        void UpdateSource(){
            mikan=prefs.MikanEnabled;

            siteButton.Visible=mikan;
            siteButton.Text=mikan?"打开蜜柑":"";
            Reflow();
        }
        layoutNotice=Reflow;
        UpdateSource();
        reloadCalendar=date=>{
            if(date is {} start){year=start.Year;q=(start.Month-1)/3;}
            UpdateSource();return Load();
        };
        years.Text=$"{year}";
        SelectTab(quarters[q],true);Filter();
        void Reflow(){
            int U(int v)=>LogicalToDeviceUnits(v);
            int w=f.ClientSize.Width,h=f.ClientSize.Height;
            if(w<U(460)||h<U(180))return;
            int left=U(4),end=Math.Min(w-left,U(1080));
            previous.SetBounds(left,U(5),U(34),U(38));
            years.SetBounds(left+U(35),U(5),U(66),U(38));
            following.SetBounds(left+U(102),U(5),U(34),U(38));
            int start=left+U(152),span=end-start;
            int seasonHeight=span<U(480)?U(54):U(44);
            for(int i=0;i<4;i++){
                int x=start+span*i/4;
                quarters[i].SetBounds(x,U(2),start+span*(i+1)/4-x-U(6),seasonHeight);
            }
            int dayTop=seasonHeight+U(12),column=0;
            foreach(var button in days.Values){
                int x=left+(end-left)*column/9;
                button.SetBounds(x,dayTop,left+(end-left)*++column/9-x-U(6),U(34));
            }
            int top=dayTop+U(44);
            bool show=notice!=""&&history==null;
            source.Visible=show;
            if(show){
                source.SetBounds(left+U(4),top,w-2*left-U(8),U(32));
                top+=U(36);
            }
            grid.SetBounds(0,top,w,h-top-U(mikan?40:0));
            siteButton.SetBounds(w-U(141),h-U(36),U(132),U(35));
        }
        f.ClientSizeChanged+=(_,_)=>Reflow();
        DpiChanged+=(_,_)=>BeginInvoke(Reflow);
        Shown+=(_,_)=>Reflow();
        Reflow();
        f.Disposed+=(_,_)=>{fetch.Cancel();fetch.Dispose();};
    }
}
