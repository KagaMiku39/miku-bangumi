using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Xml;
using System.Xml.Linq;
using System.Text.RegularExpressions;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;

record Entry(string Title,string Hash,string Url,int Number,int Score,long Size,string SeriesKey);
record Series(string Id,string Group,string Name);
enum JobOrigin { Legacy, AutoFollow, ManualPlan, ManualMagnet, Backfill, DirectSelection, Bilingual, Supplement }
record Job(string Key,string Name,int Episode,string Title,string Hash,string Folder,DateOnly? ReleaseDay=null,bool Local=false,string FileName="",long Size=0,JobOrigin Origin=JobOrigin.Legacy,bool MatchChinese=false){
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? SelectedEpisode {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string[]? ManualVideos {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ReleaseSource {get;init;}
    public string? ExtraLabel {get;init;}
    public string? MainVideo {get;init;}
    public string[]? ExtraFiles {get;init;}
    public string? SubtitleGroup {get;init;}
    public string? SubtitleLanguage {get;init;}
}
record PendingEntry(Series Series,Entry Entry);
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<DirectSwitchPhase>))]
enum DirectSwitchPhase { Prepared, Submitted, Verified, Switched, Uncertain, KeptOriginal }
record DirectSwitch(Job OldJob,Job NewJob,DirectSwitchPhase Phase,DateTime AttemptUtc,string LastError=""){
    public int Attempt {get;init;}=1;
    public long OriginalRate {get;init;}
    public int LowerTier {get;init;}
    public int Floor {get;init;}=3;
    public bool Partial {get;init;}
    public bool AwaitingReceipt {get;init;}
    public bool Pending()=>Phase is DirectSwitchPhase.Prepared or DirectSwitchPhase.Submitted or DirectSwitchPhase.Verified;
}
record DirectRelease(string Source,string Title,string Hash,string TorrentUrl,string Magnet,int Episode,int Score,long Size,int Seeders=0,
    bool Sidecar=false,bool CrossVersion=false,string? ExtraLabel=null);
// Written before a qB add mutation. The episode stays owned by this exact hash
// until a fresh qB list confirms it and the job is committed to Jobs.
sealed record DirectAddIntent(string Key,string SubscriptionId,string Title,DirectRelease Release,string Folder,
    JobOrigin Origin,bool Manual,bool PausedAtRequest,bool QueuePaused,bool SeedBacked,bool StartAfterAdd);
class FolderConflictException : IOException;
record PlaybackStep(string Raised,string Before);
class State {
    public Dictionary<string,int> ExtrasAfter {get;set;}=new();
    public Dictionary<string,Series> Groups {get;set;}=new();
    public HashSet<string> Covered {get;set;}=new();
    public Dictionary<string,Job> Jobs {get;set;}=new();
    // Archive old jobs here, never in Replaced (which authorizes file cleanup).
    public List<DirectSwitch> PastTrials {get;set;}=new();
    public Dictionary<string,DirectSwitch> DirectSwitches {get;set;}=new();
    public Dictionary<string,DirectAddIntent> DirectAddIntents {get;set;}=new();
    public Dictionary<string,DateTime> Wait {get;set;}=new();
    public Dictionary<string,PendingEntry> Pending {get;set;}=new();
    public Dictionary<string,PendingEntry> Choices {get;set;}=new();
    public Dictionary<string,PendingEntry> Upgrades {get;set;}=new();
    public Dictionary<string,Job> EditionBackups {get;set;}=new();
    public Dictionary<string,Job> Replaced {get;set;}=new();
    public HashSet<string> Blocked {get;set;}=new();
    public Dictionary<string,string> ExternalJobs {get;set;}=new();
    // Original qB order of the manual group. Empty means automatic scheduling.
    public List<string> AutomaticOrder {get;set;}=new();
    // Each entry is a single adjacent step, recorded before contacting qB.
    public List<PlaybackStep> PlaybackSteps {get;set;}=new();
    public bool DownloadsPaused {get;set;}
    const string FileName="state.json", Backup=FileName+".bak";
    bool recovered;
    internal bool FromBackup {get;private set;}
    static bool BadJob(Job? job)=>job is null||job.Key is null||job.Name is null||job.Title is null||job.FileName is null||
        string.IsNullOrEmpty(job.Folder)||!Regex.IsMatch(job.Hash??"",@"\A[a-fA-F0-9]{40}\z");
    static bool BadSeries(Series? series)=>series is null||series.Id is null||series.Group is null||string.IsNullOrEmpty(series.Name);
    static bool BadEntry(Entry? entry)=>entry is null||entry.Title is null||entry.Hash is null||entry.Url is null||entry.SeriesKey is null;
    static bool BadPending(PendingEntry? pending)=>pending is null||BadSeries(pending.Series)||BadEntry(pending.Entry);
    static bool BadRelease(DirectRelease? release)=>release is null||release.Source is null||release.Title is null||
        release.Hash is null||release.TorrentUrl is null||release.Magnet is null;
    static bool BadIntent(DirectAddIntent? intent)=>intent is null||intent.Key is null||intent.SubscriptionId is null||
        intent.Title is null||intent.Folder is null||BadRelease(intent.Release);
    static bool BadSwitch(DirectSwitch? change)=>change is null||change.LastError is null||BadJob(change.OldJob)||BadJob(change.NewJob);
    static State Load(string path){
        using var data=JsonDocument.Parse(File.ReadAllBytes(path));
        if(data.RootElement.ValueKind!=JsonValueKind.Object || !data.RootElement.TryGetProperty("Jobs",out _))
            throw new InvalidDataException();
        var state=data.Deserialize<State>()??throw new InvalidDataException();
        state.ExtrasAfter??=new();state.PastTrials??=new();
        state.DirectAddIntents??=new();
        state.PlaybackSteps??=new();
        state.PlaybackSteps.RemoveAll(s=>s==null||string.IsNullOrEmpty(s.Raised)||string.IsNullOrEmpty(s.Before));
        state.AutomaticOrder??=new();state.EditionBackups??=new();
        if(state.PastTrials.Any(t=>t?.OldJob==null||t.NewJob==null||t.Attempt is <1 or >3||t.Pending()||BadSwitch(t))||
            state.DirectAddIntents.Any(p=>p.Value?.Release==null||p.Key!=p.Value.Key||BadIntent(p.Value))||
            state.DirectSwitches==null||state.DirectSwitches.Any(p=>!Regex.IsMatch(p.Key,@"\A[0-9]{1,12}-[1-9][0-9]*\z")||
            p.Value?.OldJob?.Key!=p.Key||p.Value.AttemptUtc==default||p.Value.Attempt is <1 or >3||
            p.Value.NewJob?.Key!=p.Key||!Enum.IsDefined(p.Value.Phase)||
            !Regex.IsMatch(p.Value.OldJob.Hash??"",@"\A[a-fA-F0-9]{40}\z")||
            !Regex.IsMatch(p.Value.NewJob.Hash??"",@"\A[a-fA-F0-9]{40}\z")||BadSwitch(p.Value))||
            state.Groups==null||state.Jobs==null||state.Wait==null||state.Covered==null||
            state.Pending==null||state.Choices==null||state.Upgrades==null||state.Replaced==null||state.Blocked==null||state.ExternalJobs==null||
            state.Covered.Any(x=>x is null)||state.Blocked.Any(x=>x is null)||state.ExternalJobs.Any(x=>x.Value is null)||
            state.Groups.Values.Any(s=>s==null||s.Id is null||s.Group is null||string.IsNullOrEmpty(s.Name))||
            state.Jobs.Any(x=>x.Value==null||BadJob(x.Value)||x.Value.Key!=x.Key||string.IsNullOrEmpty(x.Value.Folder)||
                !Regex.IsMatch(x.Value.Hash??"",@"\A[a-fA-F0-9]{40}\z"))||
            state.EditionBackups.Any(x=>x.Value==null||BadJob(x.Value))||
            state.Replaced.Any(x=>x.Value==null||BadJob(x.Value))||
            state.Pending.Values.Concat(state.Choices.Values).Concat(state.Upgrades.Values).Any(BadPending)||
            state.AutomaticOrder.Any(x=>x is null))throw new InvalidDataException();
        return state;
    }
    static void EnsureBackup(){
        if(File.Exists(Backup)){
            try{Load(Backup);return;}catch(Exception ex)when(ex is IOException or JsonException or InvalidDataException or UnauthorizedAccessException){}
        }
        try{File.Copy(FileName,Backup,true);}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
    }
    public static State Read(){
        if(!File.Exists(FileName)&&!File.Exists(Backup))return new();
        try{
            var data=Load(FileName);
            EnsureBackup();
            return data;
        }
        catch(Exception ex) when(ex is JsonException or InvalidDataException or FileNotFoundException){
            var result=Load(Backup);result.recovered=result.FromBackup=true;
            Sync.Note("主状态文件不可读，已恢复上次成功保存的备份。");
            return result;
        }
    }
    public void Save(){
        string tmp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                JsonSerializer.Serialize(fs,this);fs.Flush(true);
            }
            if(File.Exists(FileName))File.Replace(tmp,FileName,recovered?FileName+".corrupt":Backup);
            else{
                File.Copy(tmp,Backup,true);
                File.Move(tmp,FileName);
            }
            recovered=false;
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public void ClearPending(string seriesId){
        string token=seriesId+"-";
        foreach(string key in Pending.Keys.Where(k=>k.StartsWith(token,StringComparison.Ordinal)).ToArray())Pending.Remove(key);
        foreach(string key in Choices.Keys.Where(k=>k.StartsWith(token,StringComparison.Ordinal)).ToArray())Choices.Remove(key);
        foreach(string key in Wait.Keys.Where(k=>k.StartsWith(token,StringComparison.Ordinal)).ToArray())Wait.Remove(key);
        Covered.RemoveWhere(k=>k.StartsWith(seriesId+"#",StringComparison.Ordinal));
    }
    public string FolderFor(Series s)=>FolderFor(s,Host.Root);
    internal string FolderFor(Series s,string root){
        if(!Regex.IsMatch(s.Id,@"\A[0-9]{1,12}\z"))throw new InvalidDataException();
        var cmp=StringComparer.OrdinalIgnoreCase;
        root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string key=s.Id+"-";
        var existing=Jobs.Values.Where(j=>j.Key.StartsWith(key,StringComparison.Ordinal)).Select(j=>j.Folder).Distinct(cmp).ToArray();
        if(existing.Length>1)throw new FolderConflictException();
        var folder=existing.Length>0?existing[0]:Path.Combine(root,Feed.FolderName(YucFeed.Name(s.Id,s.Name)));
        if(!Path.IsPathFullyQualified(folder))throw new FolderConflictException();
        folder=Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if(!cmp.Equals(Path.GetDirectoryName(folder),root)||
            Jobs.Values.Any(j=>!j.Key.StartsWith(key,StringComparison.Ordinal)&&cmp.Equals(Path.TrimEndingDirectorySeparator(j.Folder),folder)))
            throw new FolderConflictException();
        foreach(var path in new[]{root,folder}){
            try{
                var attr=File.GetAttributes(path);
                if((attr&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=FileAttributes.Directory)throw new FolderConflictException();
            }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        }
        if(existing.Length==0 && Directory.Exists(folder)&&Directory.EnumerateFileSystemEntries(folder).Any())
            throw new FolderConflictException();
        return folder;
    }
}
static class Feed {
    internal static DateOnly? ReleaseDay(Entry entry){
        if(!Uri.TryCreate(entry.Url,UriKind.Absolute,out var url)||!Valid(url))return null;
        var match=Regex.Match(url.AbsolutePath,@"^/Download/(\d{8})/[0-9a-fA-F]{40}\.torrent$");
        return match.Success&&DateOnly.TryParseExact(match.Groups[1].Value,"yyyyMMdd",
            System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var day)?day:null;
    }
    const string Primary="mikanani.me",Mirror="mikanime.tv";
    public static bool PreferMirror {get;set;}
    static HttpClient Create(bool proxy){
        var handler=new SocketsHttpHandler{AllowAutoRedirect=false,UseProxy=proxy,
            UseCookies=false,AutomaticDecompression=DecompressionMethods.All,
            ConnectTimeout=TimeSpan.FromSeconds(4),PooledConnectionIdleTimeout=TimeSpan.FromMinutes(2)};
        // Windows may hand out a slow IPv6 route first. Prefer IPv4 for
        // Mikan/Cloudflare, then fall back to IPv6 if IPv4 cannot connect.
        handler.ConnectCallback=async (context,token)=>{
            var addresses=await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host,token);
            var trials=addresses.Where(a=>a.AddressFamily==AddressFamily.InterNetwork).Take(2)
                .Concat(addresses.Where(a=>a.AddressFamily==AddressFamily.InterNetworkV6).Take(1));
            Exception? last=null;
            foreach(var address in trials){
                var socket=new Socket(address.AddressFamily,SocketType.Stream,ProtocolType.Tcp){NoDelay=true};
                try{
                    using var connect=CancellationTokenSource.CreateLinkedTokenSource(token);
                    connect.CancelAfter(TimeSpan.FromSeconds(3));
                    await socket.ConnectAsync(new IPEndPoint(address,context.DnsEndPoint.Port),connect.Token);
                    return new NetworkStream(socket,true);
                }catch(Exception error)when(error is SocketException or OperationCanceledException){socket.Dispose();last=error;if(token.IsCancellationRequested)throw;}
            }
            throw new HttpRequestException("Mikan endpoint is unreachable",last);
        };
        var client=new HttpClient(new SiteGate(handler)){
            Timeout=TimeSpan.FromSeconds(28),MaxResponseContentBufferSize=6*1024*1024
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MikanDesk/1.1");
        return client;
    }
    static readonly HttpClient web=Create(true),direct=Create(false);
    static bool Valid(Uri u)=>u.IsAbsoluteUri && u.Scheme=="https" && u.IsDefaultPort && u.UserInfo=="" &&
        u.Fragment=="" && u.Host is Primary or Mirror && u.IsWellFormedOriginalString();
    public static bool Personal(string s)=>s is {Length:<=4096} && Uri.TryCreate(s,UriKind.Absolute,out var u) && Valid(u) &&
        u.AbsolutePath.Equals("/RSS/MyBangumi",StringComparison.OrdinalIgnoreCase) &&
        Regex.Matches(u.Query,@"(?i)[?&]token=").Count==1&&Regex.IsMatch(u.Query,@"(?i)[?&]token=[^&\s]+");
    public static byte[] Lock(string s)=>ProtectedData.Protect(Encoding.UTF8.GetBytes(s),null,DataProtectionScope.CurrentUser);
    public static string Secret(string f)=>Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(f),null,DataProtectionScope.CurrentUser));
    public static Task<byte[]> Fetch(string url)=>ReadNetwork(url,PreferMirror,direct,web);
    internal static async Task<byte[]> ReadNetwork(string url,bool mirror,HttpClient noProxy,HttpClient system){
        if(!Uri.TryCreate(url,UriKind.Absolute,out var uri)||!Valid(uri))throw new InvalidDataException();
        bool rss=Personal(url)||Regex.IsMatch(uri.PathAndQuery,@"\A/RSS/Bangumi\?bangumiId=[0-9]+&subgroupid=[0-9]+\z");
        bool page=Regex.IsMatch(uri.PathAndQuery,@"\A/Home/Episode/[a-f0-9]{40}\z");
        if(!rss&&!page&&!Regex.IsMatch(uri.PathAndQuery,@"\A/Download/[0-9]{8}/[a-fA-F0-9]{40}\.torrent\z"))throw new InvalidDataException();
        // Private personal RSS still only uses the mirror after explicit opt-in.
        // Public metadata has no token, so it can transparently use the faster reachable host.
        bool privateFeed=Personal(url);
        string[] hosts=mirror?[Mirror,Primary,Mirror]:
            privateFeed?[Primary]:
            uri.Host==Mirror?[Mirror,Primary]:[Primary,Mirror];
        for(int i=0; ;i++){
            bool bypass=mirror&&i==0;
            var destination=new UriBuilder(uri){Host=hosts[i]}.Uri;
            if(!Valid(destination))throw new InvalidDataException();
            try{
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(bypass?14:26));
                var data=await (bypass?noProxy:system).GetByteArrayAsync(destination,timeout.Token);
                if(data.Length==0)throw new InvalidDataException();
                if(rss)Channel(data);
                else if(page)Identify(Encoding.UTF8.GetString(data));
                else if(data[0]!='d'||data[^1]!='e')throw new InvalidDataException();
                return data;
            }catch(Exception e) when(i+1<hosts.Length && e is HttpRequestException or OperationCanceledException or InvalidDataException or XmlException){
                if(e is HttpRequestException {StatusCode:HttpStatusCode.TooManyRequests})throw;
                if(!mirror&&e is HttpRequestException {StatusCode:>=HttpStatusCode.BadRequest and <HttpStatusCode.InternalServerError})throw;
                await Task.Delay(250*(i+1));
            }
        }
    }
    static bool Has(string t,string pattern)=>Regex.IsMatch(t,pattern,RegexOptions.IgnoreCase);
    // Even a second integer tag must not turn a bonus into a regular episode.
    internal static bool BonusTitle(string t)=>Has(t,
        @"(?<![a-z0-9])(?:NCOP(?:_?ED)?|NCED|OVA|OAD|SP|OP|ED(?![a-f0-9]{6}\b))(?![a-z])|(?:[\[【(]|\s-\s)\s*Specials?(?=[ _.-]*\d|[\]】)]|$)|特典|特别篇|特別篇|" +
        // A decimal in a series name (2.5 Dimensional Seduction) is not an episode.
        @"(?:^|[\[【(第]|\s[-–—]|(?<![a-z])(?:S\d{1,2}E|EP?))\s*\d{1,4}\.5(?:v\d)?(?=话|話|集|回|\s*(?:[\]】)/\[]|$))");
    public static (int episode,int score,string key) Analyze(string text)=>Analyze(text,out _);
    internal static (int episode,int score,string key) Analyze(string text,out string stem) {
        stem="";
        string t=text.Normalize(NormalizationForm.FormKC);
        // Default ceiling is 1080p: heavier 1440p/4K releases are not auto-selected.
        if(BonusTitle(t)||Has(t,@"合集|全集|合[集輯]|无字幕|無字幕|\b(?:PV|batch)\b|第?\d{1,4}\s*[~～\-–至]\s*\d{1,4}(?!\d|[pP])") || !Has(t,@"(?<!\d)1080(?:[pi]|(?!\d))") || Has(t,@"(?<!\d)(?:1440|2160|4320)(?:[pi]|(?!\d))|\b[48]K\b")) return default;
        var matches=Regex.Matches(t,@"(?i)(?:(?<season>S\d{1,2})E|(?:^|\s)E(?:P)?\s*|第\s*|[\[【(]\s*|(?:\s[-–—]\s*))(?<n>[0-9]{1,4})(?:v[2-9])?(?=\s*(?:[话話集回\]】)]|END|\[|【|\(|$|\s))");
        var m=matches.FirstOrDefault(x=>int.TryParse(x.Groups["n"].Value,out var n)&&n is >0 and <1900 and not (720 or 1080 or 1440));
        if(m==null)return default;
        int ep=int.Parse(m.Groups["n"].Value);
        bool simp=Has(t,@"简|簡|(?<![a-z])(?:chs|sc|gb|zh-hans|zh-cn)(?![a-z])");
        bool cht=Has(t,@"繁|繁體|繁体|(?<![a-z])(?:cht|tc|big5|zh-hant|zh-tw)(?![a-z])");
        bool dual=Has(t,@"[简簡](?:繁)?(?:中)?(?:日|双语|雙語)|中日|日中|[简簡].{0,8}(?:日文|双语|雙語)|(?:chs|gb)[_+. &/-]*(?:jpn?|ja)|双语简|繁(?:體|体)?(?:日|中日|双语|雙語)|繁.{0,8}(?:日文|双语|雙語)|(?:cht|big5|zht)[_+. &/-]*(?:jpn?|ja)");
        // Hard floor: only Chinese-subtitled releases are accepted. Traditional
        // Chinese is the lowest accepted tier, never raw/Japanese-only.
        if(!simp&&!dual&&!cht)return default;
        // Language hierarchy is strictly above every quality bonus:
        // pure Simplified (300) > bilingual (200) > Traditional-only (100).
        int language=dual?200:simp?300:100;
        int score=language+(Has(t,@"2160|4320|[48]K")?30:Has(t,"1440")?15:0)+(Has(t,"内封|內封|外挂|外掛")?8:0)+(Has(t,"HEVC|265|AV1|10bit")?4:0)+(Has(t,@"v[2-9]")?2:0);
        stem=t[..m.Index]+m.Groups["season"].Value;
        string key=Regex.Replace(stem,@"\s+","").ToLowerInvariant();
        if(key.Length==0)return default;
        return(ep,score,key);
    }
    static XElement Channel(byte[] bytes){
        using var stream=new MemoryStream(bytes);
        using var xml=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,
            XmlResolver=null,MaxCharactersInDocument=6*1024*1024});
        var root=XDocument.Load(xml).Root;
        if(root?.Name!="rss"||root.Element("channel") is not XElement channel||!channel.HasElements)
            throw new InvalidDataException();
        return channel;
    }
    public static List<Entry> Parse(byte[] bytes) {
        var channel=Channel(bytes);
        var result=new List<Entry>();
        foreach(var node in channel.Elements("item")){
            var title=(string?)node.Element("title")??"";
            var enc=node.Element("enclosure");
            if(title.Length>500||!Uri.TryCreate((string?)enc?.Attribute("url"),UriKind.Absolute,out var u)||!Valid(u))continue;
            var hash=Regex.Match(u.AbsolutePath,@"(?i)^/Download/\d{8}/([0-9a-f]{40})\.torrent$");
            if(!hash.Success)continue;
            var (ep,score,key)=Analyze(title);
            if(ep==0)continue;
            long.TryParse((string?)enc?.Attribute("length"),out long size);
            if(size<0||size>16L<<30)continue;
            result.Add(new(title,hash.Groups[1].Value.ToLowerInvariant(),u.GetLeftPart(UriPartial.Path),ep,score,size,key));
        }
        return result.DistinctBy(e=>e.Hash).ToList();
    }
    public static string FolderName(string raw){
        var name=Regex.Replace(raw.Normalize(),@"[\\/:*?""<>|\x00-\x1f]"," ").Trim(' ','.');
        if(name.Length>72)name=name[..(char.IsHighSurrogate(name[71])?71:72)].TrimEnd(' ','.');
        if(string.IsNullOrWhiteSpace(name))throw new InvalidDataException();
        if(Regex.IsMatch(name,@"(?i)^(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:LPT|COM)[1-9¹²³]) *(?:\.|$)"))name="_"+name;
        return name;
    }
    public static Series Identify(string html){
        var m=Regex.Match(html,@"(?i)href=[""']/Home/Bangumi/([0-9]{1,12})#([0-9]{1,12})[""'][^>]*>([^<]+)</a>");
        if(!m.Success)throw new InvalidDataException();
        return new(m.Groups[1].Value,m.Groups[2].Value,FolderName(WebUtility.HtmlDecode(m.Groups[3].Value).Trim()));
    }
    public static async Task<Series> Resolve(Entry e)=>Identify(Encoding.UTF8.GetString(await Fetch("https://"+new Uri(e.Url).Host+"/Home/Episode/"+e.Hash)));
    public static string History(string host,Series s)=>$"https://{host}/RSS/Bangumi?bangumiId={s.Id}&subgroupid={s.Group}";
}
