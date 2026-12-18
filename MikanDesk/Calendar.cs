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
                string pic=Take(row,@"data-src=""([^""?]+)");
                if(!Covers.ValidCover(pic))pic="";
                string updated=Take(row,@"class=""date-text"">\s*[0-9]{4}/([0-9]{2}/[0-9]{2})");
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
    public static async Task<(List<Airing>,bool)> Read(int season,CancellationToken token,Action<List<Airing>>? preview=null){
        var endpoint=Endpoint(season);
        string path=FileInCache($"mikan-{season}.html");
        var cached=new List<Airing>();
        if(File.Exists(path)&&new FileInfo(path).Length<5*1024*1024){
            try{
                cached=Parse(await File.ReadAllTextAsync(path,token));
                if(cached.Count>0&&File.GetLastWriteTimeUtc(path)>DateTime.UtcNow.AddHours(-4))return(cached,false);
            }catch(IOException){}
        }
        if(cached.Count>0)preview?.Invoke(cached);
        foreach(var (client,host) in Covers.PublicRoutes()){
            token.ThrowIfCancellationRequested();
            try{
                var bytes=await client.GetByteArrayAsync("https://"+host+endpoint,token);
                var html=System.Text.Encoding.UTF8.GetString(bytes);
                if(!html.TrimEnd().EndsWith("</div>",StringComparison.Ordinal))continue;
                var items=Parse(html);
                if(items.Count==0)continue;
                Covers.RouteWorked(client,host);
                token.ThrowIfCancellationRequested();
                try{await Save(path,bytes);}catch(IOException){}catch(UnauthorizedAccessException){}
                return(items,false);
            }catch(HttpRequestException ex){if(ex.StatusCode==HttpStatusCode.TooManyRequests)break;}
            catch(OperationCanceledException) when(!token.IsCancellationRequested){}
        }
        token.ThrowIfCancellationRequested();
        if(cached.Count>0)return(cached,true);
        throw new InvalidDataException();
    }
}

partial class Desk {
    Action<string> OpenCalendarLink=Open;
    readonly Panel calendarPanel=new();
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
        Place(f,251,123,745,465);
        bool mikan=prefs.MikanEnabled;
        string searchSite=mikan?"蜜柑":"动漫花园";
        int year=initial.Year,q=(initial.Month-1)/3,day=-1;
        int Season()=>year*100+1+q*3;
        var years=Say(f,"",72,16,90,36,true);years.TextAlign=ContentAlignment.MiddleCenter;
        var info=Say(f,"",22,598,674,35);
        var query=calendarQuery=new TextBox{PlaceholderText="搜索番剧",Font=Font,ForeColor=ink,MaxLength=150};
        var field=Put(f,new SearchField(query),602,16,279,36);
        var hint=tips;
        string summary="";
        var grid=calendarGrid=Put(f,new CalendarGrid{BackColor=paper,Font=small,LoadImages=!testing},18,118,870,470);
        string? hoverName=null;
        int request=0;
        async Task Details(Airing row){
            int ticket=++request;
            hoverName=null;
            if(f.IsDisposed||ticket!=request||!home||!f.Visible||!grid.Items.Contains(row))return;
            try{
                // Search results are appropriate for abbreviated or translated
                // calendar titles; never block on, or guess, one exact subject.
                if(!testing&&MessageBox.Show(this,$"是否在浏览器打开 Bangumi 搜索《{row.Name}》？","Bangumi 检索",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button1)!=DialogResult.Yes)return;
                // Bangumi's actual search route is subject_search/{keyword};
                // /search/subject/... returns 404.
                OpenCalendarLink("https://bgm.tv/subject_search/"+Uri.EscapeDataString(row.Name));
                summary=info.Text=$"Bangumi检索 · {row.Name}";
            }catch(Exception ex)when(ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException){
                summary=info.Text="无法打开 Bangumi，请检查默认浏览器。";
            }
            await Task.CompletedTask;
        }
        f.VisibleChanged+=(_,_)=>{if(!f.Visible)request++;};
        async Task Describe(string? name){
            hoverName=name;
            if(name==null){if(!f.IsDisposed)info.Text=summary;return;}
            info.Text=name;
            if(testing)return;
            var meta=await BangumiInfo.Get(name);
            if(!f.IsDisposed&&hoverName==name&&meta!=null)info.Text=BangumiInfo.Display(name,meta);
        }
        grid.Describe=name=>_ =Describe(name);
        grid.IsFollowed=IsDirectSubscribed;
        async Task ToggleDirect(Airing a){
            string key=TitleMatch.Key(a.Name);
            var existing=DirectStore.All.Values.FirstOrDefault(s=>TitleMatch.Key(s.Title)==key);
            if(existing!=null){
                ResetSwitchWatch();
                DirectStore.All.Remove(existing.Id);DirectStore.Save();grid.RefreshTiles();
                summary=info.Text=$"已取消追番 · {a.Name}";return;
            }
            int season=Season();try{season=int.Parse(a.Id.Split('-')[1]);}catch{}
            string id=DirectId(a.Name);
            var sub=new DirectSubscription{Id=id,Title=a.Name,Query=DirectQuery(a.Name),Season=season,Day=a.Day,Cover=a.Cover,Baseline=-1};
            DirectStore.All[id]=sub;DirectStore.Save();grid.RefreshTiles();
            summary=info.Text=$"已追《{a.Name}》· 正在确认当前集号…";
            await EstablishDirectBaseline(sub);
            if(f.IsDisposed||!DirectStore.All.TryGetValue(id,out var current)||current!=sub)return;
            grid.RefreshTiles();
            if(sub.Baseline>=0)summary=info.Text=$"已追《{a.Name}》· 从第 {sub.Baseline+1} 集起只自动追新集";
            else summary=info.Text=$"已追《{a.Name}》· 来源暂时不可用，稍后自动重试";
        }
        Airing[] rows=[];
        grid.ToggleFollow=row=>_=ToggleDirect(row);
        async Task DownloadFromCalendar(Airing a,bool alsoFollow){
            if(Paused){summary=info.Text="下载已暂停，请先点顶部的「继续下载」。";return;}
            string key=TitleMatch.Key(a.Name);
            var existing=DirectStore.All.Values.FirstOrDefault(s=>TitleMatch.Key(s.Title)==key);
            if(existing==null&&alsoFollow){await ToggleDirect(a);existing=DirectStore.All.Values.FirstOrDefault(s=>TitleMatch.Key(s.Title)==key);}
            if(existing==null){
                int season=Season();try{season=int.Parse(a.Id.Split('-')[1]);}catch{}
                string id=DirectId(a.Name);
                var one=new DirectSubscription{Id=id,Title=a.Name,Query=DirectQuery(a.Name),Season=season,Day=a.Day,Cover=a.Cover,Baseline=-1};
                DirectStore.All[id]=one;DirectStore.Save();
                try{await DownloadDirectAvailable([id],false);}
                finally{DirectStore.All.Remove(id);DirectStore.Save();grid.RefreshTiles();}
                summary=info.Text=$"已请求下载《{a.Name}》最新一集 · 不加入追番";
                return;
            }
            await DownloadDirectAvailable([existing.Id],false);
        }
        grid.DownloadLatest=row=>_=DownloadFromCalendar(row,false);
        grid.FollowAndDownload=row=>_=DownloadFromCalendar(row,true);
        grid.ChooseDownload=row=>_=ChooseFromCalendar(row);
        async Task ChooseFromCalendar(Airing a){
            if(Paused){summary=info.Text="下载已暂停，请先点顶部的「继续下载」。";return;}
            string key=TitleMatch.Key(a.Name);
            var existing=DirectStore.All.Values.FirstOrDefault(s=>TitleMatch.Key(s.Title)==key);
            if(existing==null){await ToggleDirect(a);existing=DirectStore.All.Values.FirstOrDefault(s=>TitleMatch.Key(s.Title)==key);}
            if(existing==null)return;
            picked.Clear();picked.Add(existing.Id);UpdateShelf();Switch(true);OpenSelection(false);
        }
        grid.OpenTitle=id=>{var row=rows.FirstOrDefault(a=>a.Id==id);if(row!=null)_=Details(row);};
        var quarters=new List<SoftButton>();
        var days=new Dictionary<int,SoftButton>();
        CancellationTokenSource fetch=new();
        bool cached=false;
        void SelectTab(SoftButton b,bool on){b.BackColor=on?aqua:soft;b.ForeColor=on?Color.White:ink;}
        void Filter(bool reset=true){
            foreach(var (n,button) in days)SelectTab(button,n==day);
            if(rows.Length==0)return;
            string key=query.Text.Trim();
            if(reset)grid.Bind(day<0&&key.Length==0?rows:rows.Where(a=>(day<0||a.Day==day)&&
                a.Name.Contains(key,StringComparison.OrdinalIgnoreCase)).ToArray());
            int count=grid.Items.Count;
            info.Text=summary=count==0?(key.Length==0?"暂无番剧":$"未匹配，按 Enter 在{searchSite}搜索"):
                (mikan&&prefs.CalendarSource=="mikan"?"蜜柑":"yuc.wiki")+$"  ·  {count} 部"+(cached?"  ·  离线缓存":"")+(key.Length>0?$"  ·  Enter 在{searchSite}搜索":"");
        }
        query.TextChanged+=(_,_)=>Filter();
        query.KeyDown+=(_,e)=>{
            if(e.KeyData==Keys.Enter&&query.Focused){
                e.SuppressKeyPress=true;
                var value=query.Text.Trim();
                if(value.Length>0)OpenCalendarLink((mikan?site+"/Home/Search?searchstr=":Dmhy+"topics/list?keyword=")+Uri.EscapeDataString(value));
            }
        };
        async Task Load(){
            request++;fetch.Cancel();fetch.Dispose();fetch=new();
            var token=fetch.Token;
            years.Text=$"{year} 年 {1+3*q} 月";rows=[];grid.Bind([],seasonChanged:true);
            for(int i=0;i<4;i++)SelectTab(quarters[i],q==i);
            bool useYuc=(!mikan||prefs.CalendarSource!="mikan");
            Filter();info.Text=summary=useYuc?"正在读取 yuc.wiki…":"正在读取蜜柑…";
            int requested=Season();
            void ShowRows(List<Airing> items,bool offline,List<Airing>? indexRows=null){
                if(token.IsCancellationRequested)return;
                var ordered=items.OrderBy(a=>a.Day==0?8:a.Day).ToArray();
                bool changed=!rows.SequenceEqual(ordered);
                cached=offline;rows=ordered;
                var scheduled=items.Where(a=>a.Openable&&a.MikanId.Length>0).Select(a=>a with{Id=a.MikanId}).ToList();
                if(mikan)IndexSeason(requested,scheduled.Count>0?scheduled:(indexRows??items));
                Filter(changed);
            }
            if(!useYuc&&schedules.TryGetValue(requested,out var memory))ShowRows(memory.Values.ToList(),false);
            try{
                if(!useYuc){
                    IProgress<List<Airing>> preview=new Progress<List<Airing>>(items=>ShowRows(items,true));
                    var result=await Task.Run(()=>Seasons.Read(requested,token,preview.Report),token);
                    ShowRows(result.Item1,result.Item2);
                }else{
                    IProgress<List<Airing>> preview=new Progress<List<Airing>>(items=>{
                        if(!token.IsCancellationRequested){rows=items.OrderBy(a=>a.Day==0?8:a.Day).ToArray();Filter();}
                    });
                    var result=await Task.Run(()=>YucFeed.Read(requested,token,preview.Report,mikan),token);
                    ShowRows(result.Rows,result.Offline,result.Mikan);
                }
            }catch{if(!token.IsCancellationRequested)info.Text=summary=(useYuc?"yuc.wiki":"蜜柑")+"暂无数据或连接失败，点季度重试";}
        }
        var previous=Command(f,"‹",0,0,36,()=>{if(year>2012){year--;_=Load();}});
        var following=Command(f,"›",0,0,36,()=>{if(year<DateTime.Today.Year+1){year++;_=Load();}});
        for(int i=0;i<4;i++){
            int n=i;
            quarters.Add(Command(f,"冬春夏秋"[i]+"季",0,0,60,()=>{q=n;_=Load();}));
        }
        foreach(int n in new[]{-1,1,2,3,4,5,6,7,0})
            days.Add(n,Command(f,n==-1?"全部":CalendarGrid.Week[n],0,0,60,()=>{day=n;Filter();}));
        var siteButton=Command(f,"",0,0,130,()=>OpenCalendarLink(site));
        void UpdateSource(){
            mikan=prefs.MikanEnabled;
            searchSite=mikan?"蜜柑":"动漫花园";
            siteButton.Visible=mikan;
            siteButton.Text=mikan?"打开蜜柑":"";
            Reflow();
            hint.SetToolTip(field,$"输入筛选本季，按 Enter 在{searchSite}搜索");
            hint.SetToolTip(query,$"按 Enter 在{searchSite}搜索");
        }
        UpdateSource();
        reloadCalendar=date=>{
            if(date is {} start){year=start.Year;q=(start.Month-1)/3;}
            UpdateSource();return Load();
        };
        years.Text=$"{year} 年 {1+3*q} 月";
        SelectTab(quarters[q],true);Filter();
        void Reflow(){
            int U(int v)=>LogicalToDeviceUnits(v);
            int w=f.ClientSize.Width,h=f.ClientSize.Height;
            if(w<U(460)||h<U(180))return;
            previous.SetBounds(U(6),0,U(36),U(35));
            years.SetBounds(U(44),0,U(112),U(35));
            following.SetBounds(U(158),0,U(36),U(35));
            for(int i=0;i<4;i++)quarters[i].SetBounds(U(206+62*i),0,U(57),U(35));
            field.SetBounds(U(460),0,w-U(469),U(35));field.Align();
            int span=w-U(10);
            int column=0;
            foreach(var button in days.Values)
                button.SetBounds(U(6)+span*column++/9,U(44),span/9-U(5),U(33));
            grid.SetBounds(0,U(86),w,h-U(132));
            info.SetBounds(U(6),h-U(36),w-U(mikan?158:15),U(35));
            siteButton.SetBounds(w-U(141),h-U(36),U(132),U(35));
        }
        f.ClientSizeChanged+=(_,_)=>Reflow();
        DpiChanged+=(_,_)=>BeginInvoke(Reflow);
        Shown+=(_,_)=>Reflow();
        Reflow();
        f.Disposed+=(_,_)=>{fetch.Cancel();fetch.Dispose();};
    }
}
