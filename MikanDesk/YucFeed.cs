using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;

// Reads the public yuc.wiki season page, keeps a bounded plain-text cache, and
// joins each row to Mikan only for matching/open targets. The displayed title
// and schedule fields come from Yuc unless a public fallback is explicitly labelled.
static class YucFeed {
    static readonly Dictionary<string,string> names=LoadNames();
    static readonly Dictionary<string,int> days=LoadDays();
    static Dictionary<string,int> LoadDays(){
        try{if(File.Exists("yuc-days.json")){var data=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,int>>(File.ReadAllBytes("yuc-days.json"));if(data!=null)return data;}}catch(Exception ex)when(ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException){}
        return new();
    }
    static Dictionary<string,string> LoadNames(){
        try{if(File.Exists("yuc-names.json")){var data=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllBytes("yuc-names.json"));if(data!=null)return data;}}catch(Exception ex)when(ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException){}
        return new();
    }
    internal static string Name(string id,string fallback){
        lock(names)return names.TryGetValue(id,out var value)&&!string.IsNullOrWhiteSpace(value)?value:fallback;
    }
    internal static (string Id,string Name)? ResolveLocalFolder(string folder){
        try{
            var mikan=Seasons.LocalIndex().Values.SelectMany(x=>x).GroupBy(a=>a.Id).Select(g=>g.First()).ToArray();
            if(mikan.Length==0)return null;
            int hit=TitleMatch.Match(folder,mikan.Select(a=>a.Name).ToArray(),out _);
            if(hit<0)return null;
            string id=mikan[hit].Id;string title=Name(id,mikan[hit].Name);int day=0;
            lock(days)days.TryGetValue(id,out day);
            var files=Directory.Exists("calendar")?Directory.EnumerateFiles("calendar","yuc-*.html").OrderByDescending(f=>f).Take(2).ToArray():Array.Empty<string>();
            foreach(string file in files){
                var yrows=YucCalendar.Parse(File.ReadAllText(file));
                int y=TitleMatch.Match(folder,yrows.Select(r=>r.Title).ToArray(),out _);
                if(y>=0){title=yrows[y].Title;day=yrows[y].Day;break;}
            }
            if(day>0){
                bool changed=false;lock(names)if(!names.TryGetValue(id,out var old)||old!=title){names[id]=title;changed=true;}
                lock(days)if(!days.TryGetValue(id,out var d)||d!=day){days[id]=day;changed=true;}
                if(changed)try{File.WriteAllBytes("yuc-names.json",System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(names));File.WriteAllBytes("yuc-days.json",System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(days));}catch(IOException){}
            }
            return (id,title);
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or InvalidDataException or RegexMatchTimeoutException){return null;}
    }
    static void Remember(IEnumerable<Airing> rows){
        bool changed=false;
        lock(names){
            foreach(var a in rows)if(a.Openable&&a.MikanId.Length>0&&(!names.TryGetValue(a.MikanId,out var old)||old!=a.Name)){names[a.MikanId]=a.Name;changed=true;}
            lock(days)foreach(var a in rows)if(a.Openable&&a.MikanId.Length>0&&(!days.TryGetValue(a.MikanId,out var oldDay)||oldDay!=a.Day)){days[a.MikanId]=a.Day;changed=true;}
            if(!changed)return;
            try{File.WriteAllBytes("yuc-names.json",System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(names));File.WriteAllBytes("yuc-days.json",System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(days));}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    internal static Airing? Meta(string id){
        lock(names)lock(days)if(days.TryGetValue(id,out int day)&&day>0&&names.TryGetValue(id,out var title))return new Airing(id,title,"",day,"");
        return null;
    }
    internal static void RegisterDirect(string id,string title,int day){
        lock(names)lock(days){names[id]=title;if(day>0)days[id]=day;}
        try{File.WriteAllBytes("yuc-names.json",System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(names));File.WriteAllBytes("yuc-days.json",System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(days));}catch(IOException){}
    }
    static readonly HttpClient web=new(new SiteGate(new HttpClientHandler{
        // Calendar metadata only: follow the system proxy when available.
        // qBittorrent's peer/tracker traffic is a separate process and stays direct.
        AllowAutoRedirect=false,UseCookies=false,UseProxy=true,AutomaticDecompression=DecompressionMethods.All
    })){Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=4<<20};
    static YucFeed()=>web.DefaultRequestHeaders.UserAgent.ParseAdd("MikuBangumi/0.4.0");
    static string CacheFile(int season){
        var dir=Directory.CreateDirectory("calendar");
        if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException();
        string path=Path.Combine(dir.FullName,$"yuc-{season}.html");
        if(File.Exists(path)&&File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
        return path;
    }
    static List<Airing> Join(int season,List<YucEntry> rows,List<Airing> mikan){
        var names=mikan.Select(x=>x.Name).ToArray();
        var result=new List<Airing>(rows.Count);
        for(int i=0;i<rows.Count;i++){
            var e=rows[i];int hit=TitleMatch.Match(e.Title,names,out _);
            result.Add(new Airing($"yuc-{season}-{i+1}",e.Title,e.Cover,e.Day,e.Updated,
                hit>=0?mikan[hit].Id:"",hit>=0));
        }
        return result;
    }
    internal const string FailedNotice="排期来源失败";
    internal record Schedule(List<Airing> Rows,bool Offline,List<Airing> Mikan,string Notice="");
    internal static async Task<Schedule> Read(int season,CancellationToken token,Action<List<Airing>>? preview=null,bool withMikan=false,
        Func<CancellationToken,Task<byte[]>>? request=null,Func<CancellationToken,Task<byte[]>>? publicRequest=null){
        if(season<201201||season>999910||season%100 is not (1 or 4 or 7 or 10))throw new ArgumentException(nameof(season));
        string path=CacheFile(season);
        List<YucEntry> cached=[];
        if(season>=201910&&File.Exists(path)&&new FileInfo(path).Length is >0 and <4*1024*1024){
            try{cached=YucCalendar.Parse(await File.ReadAllTextAsync(path,token),season);}catch(IOException){}catch(RegexMatchTimeoutException){}
        }
        async Task<(List<Airing> Rows,bool Offline,bool Failed)> Index(){
            try{
                var (items,stale)=await Seasons.Read(season,token,request:publicRequest);
                return (items,stale,false);
            }catch(Exception ex) when(ex is IOException or HttpRequestException or InvalidDataException or OperationCanceledException or RegexMatchTimeoutException){
                token.ThrowIfCancellationRequested();
                return ([],false,true);
            }
        }
        var indexTask=withMikan?Index():null;
        List<YucEntry> rows=cached;bool offline=false,failed=false;
        bool fresh=cached.Count>0&&File.GetLastWriteTimeUtc(path)>DateTime.UtcNow.AddHours(-4);
        if(cached.Count>0&&(!fresh||withMikan))preview?.Invoke(Join(season,cached,[]));
        if(!fresh&&season>=201910){
            try{
                var bytes=await (request?.Invoke(token)??web.GetByteArrayAsync($"https://yuc.wiki/{season}/",token));
                token.ThrowIfCancellationRequested();
                var fetched=YucCalendar.Parse(Encoding.UTF8.GetString(bytes),season);
                if(Seasons.Accept(fetched.Count,cached.Count)){
                    rows=fetched;offline=false;
                    if(withMikan)preview?.Invoke(Join(season,rows,[]));
                    try{
                        string temp=path+Guid.NewGuid().ToString("N")+".tmp";
                        try{await File.WriteAllBytesAsync(temp,bytes,token);File.Move(temp,path,true);}
                        finally{if(File.Exists(temp))File.Delete(temp);}
                    }catch(IOException){}catch(UnauthorizedAccessException){}
                }else{
                    offline=cached.Count>0;
                    failed=fetched.Count==0&&!string.IsNullOrWhiteSpace(Encoding.UTF8.GetString(bytes));
                }
            }catch(Exception ex) when(ex is HttpRequestException or OperationCanceledException or IOException or InvalidOperationException or RegexMatchTimeoutException){
                if(token.IsCancellationRequested)throw;
                offline=cached.Count>0;
                failed=ex is not HttpRequestException{StatusCode:HttpStatusCode.NotFound};
            }
        }
        token.ThrowIfCancellationRequested();
        if(rows.Count==0){
            var fallback=await (indexTask??Index());
            token.ThrowIfCancellationRequested();
            if(fallback.Rows.Count==0)return new([],false,[],failed||fallback.Failed?FailedNotice:"该季度暂无可用排期");
            var items=fallback.Rows.Select(a=>a with{MikanId=a.Id,Openable=true}).ToList();
            string stamp=fallback.Offline?" · 离线缓存 "+Seasons.Stamp(season):"";
            return new(items,fallback.Offline,fallback.Rows,"来源：蜜柑公共排期（可能不完整）"+stamp);
        }
        var mikan=indexTask==null?[]:(await indexTask).Rows;
        token.ThrowIfCancellationRequested();
        var joined=Join(season,rows,mikan);
        if(withMikan)Remember(joined);
        return new(joined,offline,mikan,offline?$"来源：yuc.wiki · 离线缓存 {File.GetLastWriteTime(path):yyyy-MM-dd HH:mm}":"");
    }
}
