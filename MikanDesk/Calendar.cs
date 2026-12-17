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
    void CalendarView()=>OpenCalendar(DateTime.Today);
    void OpenCalendar(DateTime initial,Action<string>? navigate=null){
        navigate??=Open;
        bool mikan=testing||prefs.MikanEnabled;
        string searchSite=mikan?"蜜柑":"动漫花园";
        using var f=Dialog("新番表",906,650);
        f.FormBorderStyle=FormBorderStyle.Sizable;f.MaximizeBox=true;
        int year=initial.Year,q=(initial.Month-1)/3,day=-1;
        int Season()=>year*100+1+q*3;
        var years=Say(f,"",72,16,90,36,true);years.TextAlign=ContentAlignment.MiddleCenter;
        var info=Say(f,"",22,598,674,35);
        var query=new TextBox{PlaceholderText="搜索番剧",Font=Font,ForeColor=ink,MaxLength=150};
        var field=Put(f,new SearchField(query),602,16,279,36);
        using var hint=new ToolTip{ShowAlways=true};
        hint.SetToolTip(field,$"输入筛选本季，按 Enter 在{searchSite}搜索");
        hint.SetToolTip(query,$"按 Enter 在{searchSite}搜索");
        string summary="";
        var grid=Put(f,new CalendarGrid{BackColor=paper,Font=small,LoadImages=!testing},18,118,870,470);
        string? hoverName=null;
        async Task Describe(string? name){
            hoverName=name;
            if(name==null){if(!f.IsDisposed)info.Text=summary;return;}
            info.Text=name;
            var meta=await BangumiInfo.Get(name);
            if(!f.IsDisposed&&hoverName==name&&meta!=null)info.Text=BangumiInfo.Display(name,meta);
        }
        grid.Describe=name=>_ =Describe(name);
        grid.IsFollowed=IsDirectSubscribed;
        async Task ToggleDirect(Airing a){
            string key=TitleMatch.Key(a.Name);
            var existing=DirectStore.All.Values.FirstOrDefault(s=>TitleMatch.Key(s.Title)==key);
            if(existing!=null){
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
        grid.OpenTitle=id=>{var row=rows.FirstOrDefault(a=>a.Id==id);if(row!=null)_=ToggleDirect(row);};
        var quarters=new List<SoftButton>();var days=new List<SoftButton>();
        CancellationTokenSource fetch=new();
        bool cached=false;
        void SelectTab(SoftButton b,bool on){b.BackColor=on?aqua:soft;b.ForeColor=on?Color.White:ink;}
        void Filter(bool reset=true){
            for(int i=0;i<days.Count;i++)SelectTab(days[i],i-1==day);
            if(rows.Length==0)return;
            string key=query.Text.Trim();
            if(reset)grid.Bind(day<0&&key.Length==0?rows:rows.Where(a=>(day<0||a.Day==day)&&
                a.Name.Contains(key,StringComparison.OrdinalIgnoreCase)).ToArray());
            int count=grid.Items.Count;
            info.Text=summary=count==0?(key.Length==0?"暂无番剧":$"未匹配，按 Enter 在{searchSite}搜索"):
                (testing||mikan&&prefs.CalendarSource=="mikan"?"蜜柑":"yuc.wiki")+$"  ·  {count} 部"+(cached?"  ·  离线缓存":"")+(key.Length>0?$"  ·  Enter 在{searchSite}搜索":"");
        }
        query.TextChanged+=(_,_)=>Filter();
        f.KeyDown+=(_,e)=>{
            if(e.KeyData==(Keys.Control|Keys.F)){e.SuppressKeyPress=true;query.Focus();query.SelectAll();}
            if(e.KeyData==Keys.Enter&&query.Focused){
                e.SuppressKeyPress=true;
                var value=query.Text.Trim();
                if(value.Length>0)navigate((mikan?site+"/Home/Search?searchstr=":Dmhy+"topics/list?keyword=")+Uri.EscapeDataString(value));
            }
        };
        async Task Load(){
            fetch.Cancel();fetch.Dispose();fetch=new();
            var token=fetch.Token;
            years.Text=year+" 年";rows=[];grid.Bind([],seasonChanged:true);
            for(int i=0;i<4;i++)SelectTab(quarters[i],q==i);
            bool useYuc=!testing&&(!mikan||prefs.CalendarSource!="mikan");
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
        Command(f,"‹",22,16,47,()=>{if(year>2012){year--;_=Load();}});
        Command(f,"›",164,16,47,()=>{if(year<DateTime.Today.Year+1){year++;_=Load();}});
        for(int i=0;i<4;i++){
            int n=i;
            quarters.Add(Command(f,new[]{"冬季","春季","夏季","秋季"}[i],228+92*i,16,83,()=>{q=n;_=Load();}));
        }
        for(int i=-1;i<8;i++){
            int n=i;
            days.Add(Command(f,i==-1?"全部":CalendarGrid.Week[i],22+(i+1)*96,66,90,()=>{if(day!=n){day=n;Filter();}}));
        }
        var siteButton=Command(f,mikan?"打开蜜柑":"打开动漫花园",709,598,172,()=>navigate(mikan?site:Dmhy));
        if(testing)f.Opacity=0;
        ScaleDialog(f);
        void Reflow(){
            int U(int v)=>f.LogicalToDeviceUnits(v);
            int width=Math.Max(U(808),f.ClientSize.Width),height=Math.Max(U(430),f.ClientSize.Height);
            var offset=f.AutoScrollPosition;
            f.SuspendLayout();
            try{
                field.SetBounds(offset.X+U(602),offset.Y+U(16),width-U(627),U(36));
                int span=width-U(42);
                for(int i=0;i<days.Count;i++)
                    days[i].SetBounds(offset.X+U(22)+span*i/9,offset.Y+U(66),span/9-U(6),U(36));
                grid.SetBounds(offset.X+U(18),offset.Y+U(118),width-U(36),height-U(180));
                info.SetBounds(offset.X+U(22),offset.Y+height-U(52),width-U(232),U(35));
                siteButton.SetBounds(offset.X+width-U(197),offset.Y+height-U(52),U(172),U(36));
            }finally{f.ResumeLayout(true);}
        }
        void FitCalendar(){
            var min=f.LogicalToDeviceUnits(new Size(808,430));
            var outer=f.Size-f.ClientSize+min;
            var area=Screen.FromControl(f).WorkingArea;
            f.MinimumSize=new Size(Math.Min(outer.Width,area.Width),Math.Min(outer.Height,area.Height));
            f.AutoScroll=outer.Width>area.Width||outer.Height>area.Height;
            f.AutoScrollMinSize=f.AutoScroll?min:Size.Empty;
            Reflow();
        }
        f.ClientSizeChanged+=(_,_)=>Reflow();
        f.DpiChanged+=(_,_)=>f.BeginInvoke(FitCalendar);
        f.Shown+=(_,_)=>{FitCalendar();field.Align();_=Load();};
        try{f.ShowDialog(this);}finally{fetch.Cancel();fetch.Dispose();}
    }
}
