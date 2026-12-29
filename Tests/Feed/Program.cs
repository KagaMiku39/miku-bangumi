using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

// Feed tests run without desktop calendar metadata.
static class YucFeed { internal static string Name(string id,string fallback)=>fallback; }
record Transfer(string hash,string save_path,long amount_left);
class Downloader {
    public readonly List<Transfer> Jobs=new();
    public int Connected;
    public bool Fail;
    public Task Connect(){Connected++;return Task.CompletedTask;}
    public Task<Transfer[]> List()=>Task.FromResult(Jobs.ToArray());
    public static void StoreSeed(string hash,byte[] data){
        TorrentGuard.Inspect(data,hash);
        Directory.CreateDirectory("seeds");
        File.WriteAllBytes(Cache(hash),data);
    }
    public static string Cache(string hash)=>Path.GetFullPath(Path.Combine("seeds",hash+".torrent"));
    public Task Add(byte[] bytes,string folder,string hash){
        if(Fail)throw new IOException();
        Jobs.Add(new(hash,folder,1048576));return Task.CompletedTask;
    }
}
sealed class Handler(Func<Uri,HttpResponseMessage> get):HttpMessageHandler {
    public List<Uri> Calls=new();
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message,CancellationToken cancellationToken){
        Calls.Add(message.RequestUri!);return Task.FromResult(get(message.RequestUri!));
    }
}
class Tests {
    const string FeedUri="https://mikanani.me/RSS/MyBangumi?token=fake_test_secret";
    static readonly string Library=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"feed-"+Guid.NewGuid().ToString("N")));
    static int passed;
    static void Check(bool success,string message){
        if(!success)throw new Exception(message);
        Console.WriteLine("ok "+message);passed++;
    }
    static void Throws<T>(Action run,string message) where T:Exception{
        try{run();}catch(T){Check(true,message);return;}throw new Exception(message);
    }
    static string Info(int id){
        string name=$"sample-{id}.mkv";
        return $"d6:lengthi4096e4:name{name.Length}:{name}12:piece lengthi4096e6:pieces20:01234567890123456789e";
    }
    static string Hash(int id)=>Convert.ToHexStringLower(SHA1.HashData(Encoding.ASCII.GetBytes(Info(id))));
    static byte[] Fixture(string url){
        int id=Enumerable.Range(1,30).Single(i=>url.EndsWith("/"+Hash(i)+".torrent"));
        return Encoding.ASCII.GetBytes("d4:info"+Info(id)+"e");
    }
    static string Stub(int ep,int hash,string sub="简日双语",string name="测试番",string def="1080p")=>
        $"""<item><title>[测试组]{name} [{ep:00}][{sub}][{def}]</title><enclosure url="https://mikanani.me/Download/20261215/{Hash(hash)}.torrent" length="2048"/></item>""";
    static byte[] Rss(string body)=>Encoding.UTF8.GetBytes($"<rss version=\"2.0\"><channel><title>示例</title>{body}</channel></rss>");
    static async Task Main(string[] args){
        string cwd=Directory.GetCurrentDirectory();Directory.CreateDirectory(Library);
        try{
            Directory.SetCurrentDirectory(Library);
            await Network();await OrderedReads();await Workflow();await PartialHistory();Folders();Backup();
            if(args.Contains("--public-sample")){
                Feed.PreferMirror=true;
                var rows=Feed.Parse(await Feed.Fetch(Feed.History("mikanani.me",new Series("4077","364","测试"))));
                Check(rows.Count>0,"public RSS entries parsed");
                var series=await Feed.Resolve(rows[0]);
                Check(series.Id=="4077"&&series.Group=="364","public episode identified");
                var bytes=await Feed.Fetch(rows[0].Url);
                Check(TorrentGuard.Inspect(bytes,rows[0].Hash).Size>0,"public metadata hash and structure verified");
            }
            Console.WriteLine($"All {passed} tests passed.");
        }finally{Directory.SetCurrentDirectory(cwd);Directory.Delete(Library,true);}
    }
    static async Task Network(){
        static HttpResponseMessage Ok(byte[] payload)=>new(HttpStatusCode.OK){Content=new ByteArrayContent(payload)};
        var direct=new Handler(_=>Ok("<html/>"u8.ToArray()));
        var proxy=new Handler(_=>Ok(Rss(Stub(1,1))));
        using var a=new HttpClient(direct);using var b=new HttpClient(proxy);
        Check(Feed.Personal(FeedUri)&&!Feed.Personal(FeedUri.Replace("mikanani.me","mikanani.me.example.org"))&&!Feed.Personal(FeedUri.Replace("https:","http:")),"private feed allowlist");
        Check(!Feed.Personal(FeedUri+"&token=ambiguous")&&!Feed.Personal(FeedUri.Replace("https://","https://user@")),"no ambiguous credentials");
        await Feed.ReadNetwork(FeedUri,false,a,b);
        Check(direct.Calls.Count==0&&proxy.Calls.Single().Host=="mikanani.me","no opt-in never changes hosts");
        await Feed.ReadNetwork(FeedUri,true,a,b);
        Check(direct.Calls.Single().Host=="mikanime.tv"&&proxy.Calls.Last().Host=="mikanani.me","fallback on invalid XML");
        var prefer=new Handler(_=>Ok(Rss(Stub(1,1))));
        using var directOK=new HttpClient(prefer);
        int before=proxy.Calls.Count;
        await Feed.ReadNetwork(FeedUri,true,directOK,b);
        Check(proxy.Calls.Count==before&&prefer.Calls.Single().Host=="mikanime.tv","direct mirror success does not duplicate requests");
        var rate=new Handler(_=>new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        using var throttled=new HttpClient(rate);
        Throws<HttpRequestException>(()=>Feed.ReadNetwork(FeedUri,true,throttled,b).GetAwaiter().GetResult(),"429 propagated");
        Check(proxy.Calls.Count==before&&rate.Calls.Count==1,"no retries after rate limiting");
        Throws<InvalidDataException>(()=>Feed.ReadNetwork(FeedUri.Replace("mikanani.me","attacker.test"),true,a,b).GetAwaiter().GetResult(),"unknown host rejected");
        Throws<InvalidDataException>(()=>Feed.ReadNetwork("https://mikanani.me/Home/Episode/../login?token=x",true,a,b).GetAwaiter().GetResult(),"unexpected path rejected");
        Throws<System.Xml.XmlException>(()=>Feed.Parse("<!DOCTYPE rss><rss><channel><title>x</title></channel></rss>"u8.ToArray()),"DTDs rejected");
        Check(Feed.Parse(Rss(Stub(1,1)+Stub(1,1)+Stub(2,2,"繁日双语")+Stub(3,3,def:"720p")+Stub(4,4).Replace("mikanani.me","other.test"))).Count==2,"duplicate, bilingual Traditional fallback, host and quality filtering");
        foreach(string marker in new[]{"OVA01","OAD2","SP02","特典","特别篇","特別篇","Special 01","NCOP1","ED02","12.5","第12.5话","S01E12.5","EP12.5","E12.5","12.5v2"})
            Check(Feed.Analyze($"[组] 测试番 [01][{marker}][简中][1080p]").episode==0,"bonus cannot claim episode one "+marker);
        foreach(string title in new[]{"Show - 01 [ED1AC234]","Show - 01 [ABCD12ED]","Show - 01 [12ED34]","2.5次元の誘惑 - 01","2.5 Dimensional Seduction - 01","2.5-jigen no Ririsa - 01","[2.5 Dimensional Seduction] - 01","Special A - 01"})
            Check(Feed.Analyze($"[Group] {title} [1080p][CHS]").episode==1,"title and checksum are not extras "+title);
        foreach(string version in new[]{"v1.5","Version 1.5","[rev 1.5]","v 1.5","V12.5","[x265-v1.5]","[rev1.5]","[v1.5.0]"})
            Check(Feed.Analyze($"[G] Show - 01 [1080p] {version} [CHS]").episode==1,"version not half "+version);
        Check(Feed.Analyze("Show - 12.5 [01][1080p][CHS]").episode==0,"dash half episode remains excluded");
        Check(Feed.Analyze("SPEED OPEN 2.5D [12][1080p][CHS][5.1][1.5 GiB]").episode==12,"ordinary title and audio");
        Check(Feed.Analyze("[组] 测试番 [02][简中][1080p]").score>Feed.Analyze("[组] 测试番 [02][简日双语][1080p]").score&&Feed.Analyze("[组] 测试番 [02][简日双语][1080p]").score>Feed.Analyze("[组] 测试番 [02][繁中][1080p]").score,"simplified > bilingual > traditional tiers");
        Check(Feed.Analyze("[组] 测试番 [02][繁中][1080p]").episode==2&&Feed.Analyze("[组] 测试番 [02][日本語][1080p]").episode==0,"Traditional accepted as language floor; Japanese raw rejected");
        Check(Feed.Analyze("[组] 测试番 [01-12][简日双语][1080p]").episode==0,"batch excluded");
        Check(Feed.Analyze("[组] 测试番 S02E09 [简繁日内封字幕][1080p]").score>=100,"bilingual recognized");
        Check(Feed.Analyze("[组] 测试番 S01E09 [简繁日内封字幕][1080p]").key!=Feed.Analyze("[组] 测试番 S02E09 [简繁日内封字幕][1080p]").key,"explicit season labels have independent cache keys");
        Check(Feed.Analyze("[组] 测试番 [1080] [02] [简日双语]").episode==2,"resolution is not the episode");
        Sync.Note(FeedUri);
        Check(!File.ReadAllText("同步记录.txt").Contains("fake_test_secret"),"private query redacted");
    }
    static async Task OrderedReads(){
        var entries=Feed.Parse(Rss(string.Concat(Enumerable.Range(1,9).Select(i=>Stub(i,i)))));
        int reads=0,running=0,peak=0;
        async Task<byte[]> Read(string url){
            int ticket=++reads;
            Interlocked.Increment(ref running);
            peak=Math.Max(peak,running);
            await Task.Delay(ticket%3==1?60:30);
            Interlocked.Decrement(ref running);
            return Fixture(url);
        }
        foreach(var _ in SeedBatch.Ordered(entries,e=>e,Read,()=>true))throw new Exception();
        Check(reads==0,"paused batch makes no requests");
        var timer=System.Diagnostics.Stopwatch.StartNew();
        foreach(var e in entries)await Read(e.Url);
        double serial=timer.Elapsed.TotalMilliseconds;
        timer.Restart();
        var seen=new List<int>();
        foreach(var (item,task) in SeedBatch.Ordered(entries,e=>e,Read,()=>false)){
            TorrentGuard.Inspect((await task).Require(),item.Hash);
            seen.Add(item.Number);
        }
        Console.WriteLine($"9 simulated metadata reads serial {serial:F0} ms, pipelined {timer.Elapsed.TotalMilliseconds:F0} ms");
        Check(peak==3&&seen.SequenceEqual(entries.Select(e=>e.Number)),"bounded prefetch preserves submission order");
    }
    static async Task Workflow(){
        State s=new();
        var client=new Downloader();
        var personal=Rss(Stub(2,2,"简体"));
        int pages=0,histories=0;
        async Task<byte[]> Read(string url){
            await Task.Yield();
            if(url==FeedUri)return personal;
            if(url.Contains("/Home/Episode/")){
                pages++;
                return Encoding.UTF8.GetBytes("""<a href="/Home/Bangumi/42#13">测试番</a>""");
            }
            if(url.Contains("/RSS/Bangumi")){
                histories++;
                return Rss(Stub(1,1)+Stub(2,2,"简体"));
            }
            if(url.Contains("/Download/"))return Fixture(url);
            throw new Exception("Unrecognized request");
        }
        long available=100L<<30;
        Task<string> Run(bool choose=false,Func<Job,byte[],Task<string?>>? dispatch=null)=>
            new Sync(s,client){ReadUrl=Read,Library=Library,FreeBytes=_=>available}.Run(FeedUri,_=>{},dispatch:dispatch,queueOnly:_=>choose);
        client.Fail=true;await Run();
        Check(s.Pending.Count==2&&s.Wait.Count==0&&s.Covered.Count==1,"both eligible Chinese releases survive failed submission");
        s=State.Read();client.Fail=false;await Run();
        Check(client.Jobs.Count==2&&s.Jobs.Count==2&&s.Pending.Count==0&&s.Wait.Count==0,"retry both eligible episodes after restart");
        Check(histories==1&&pages==1,"retry does not refetch history");
        await Run();
        Check(client.Jobs.Count==2&&s.Pending.Count==0&&s.Wait.Count==0,"eligible simplified release needs no timeout");
        Check(s.Jobs["42-2"].Folder==Path.Combine(Library,"测试番"),"clean name");
        await Run();Check(client.Jobs.Count==2,"no duplicates");
        s.DownloadsPaused=true;
        personal=Rss(Stub(3,3,"繁体"));int connects=client.Connected;await Run(true);
        Check(s.Choices.Count==0&&s.Wait.Count==0&&client.Connected==connects,"global pause stops RSS before lookup");
        s.DownloadsPaused=false;await Run(true);
        Check(s.Choices.Count==1,"manual episodes visible after resume");
        personal=Rss(Stub(3,4));await Run(true);
        Check(s.Choices["42-3"].Entry.Hash==Hash(4),"better release wins before manual selection");
        s.DownloadsPaused=true;await Run();Check(s.Pending.Count==0&&s.Choices.Count==1&&client.Jobs.Count==2,"pause preserves pending choice");
        s.DownloadsPaused=false;
        available=(20L<<30)+client.Jobs.Sum(t=>t.amount_left)+3072;string low=await Run();
        Check(low.Contains("空间不足")&&client.Jobs.Count==2&&s.Pending.Count==1,"actual metadata size overrides lower RSS size");
        available=100L<<30;
        await Run(dispatch:(j,_)=>{
            Check(File.Exists(Downloader.Cache(j.Hash))&&Directory.Exists(j.Folder),"external seed and directory prepared");
            return Task.FromResult<string?>("Thunder");
        });
        Check(client.Jobs.Count==2&&s.ExternalJobs.Count==1&&s.Jobs.Count==3,"external dispatch avoids duplicate qB submissions");
        personal=Rss(Stub(4,5));await Run(dispatch:(_,_)=>Task.FromResult<string?>(null));
        Check(client.Jobs.Count==3&&s.Jobs.Count==4,"qB default dispatch");
        personal=Rss(Stub(5,6));await Run(true);
        Task<string> Latest()=>new Sync(s,client){ReadUrl=Read,Library=Library,FreeBytes=_=>available,LatestOnly=new HashSet<string>{"42"}}.Run(FeedUri,_=>{});
        personal=Rss(Stub(6,7)+Stub(7,8));
        s.DownloadsPaused=true;await Latest();
        Check(!s.Pending.ContainsKey("42-7")&&!s.Choices.ContainsKey("42-6")&&s.Choices.ContainsKey("42-5"),"pause retains previous choice without ingesting new episodes");
        s.DownloadsPaused=false;await Latest();
        Check(s.Jobs.ContainsKey("42-7")&&s.Jobs.Count==5,"only the newest of several missed episodes is submitted");
        personal=Rss(Stub(6,7));await Latest();
        Check(s.Jobs.Count==5&&!s.Jobs.ContainsKey("42-6"),"late old release cannot outrank a downloaded episode");
        s.Blocked.Add("42");await Run();
        Check(s.Choices.Count==0&&s.Pending.Count==0&&s.Covered.Count==0&&s.Jobs.Count==5,"local block prevents readding");
    }
    static async Task PartialHistory(){
        var s=new State();
        int good=0,bad=0;
        string main=Stub(2,20,name:"A")+Stub(3,30,name:"B");
        async Task<byte[]> Read(string url){
            await Task.Yield();
            if(url==FeedUri)return Rss(main);
            if(url.Contains("/Download/"))return Fixture(url);
            if(url.Contains("/Home/Episode/")){
                int id=url.EndsWith(Hash(20))?101:102;
                return Encoding.UTF8.GetBytes($"<a href=\"/Home/Bangumi/{id}#9\">Show {id}</a>");
            }
            if(url.Contains("bangumiId=101")){
                good++;return Rss(Stub(1,10,name:"A"));
            }
            if(++bad==1)throw new IOException();
            return Rss(Stub(1,11,name:"B"));
        }
        var d=new Downloader{Fail=true};
        Task<string> Run()=>new Sync(s,d){ReadUrl=Read,Library=Library,FreeBytes=_=>100L<<30}.Run(FeedUri,_=>{});
        await Run();
        Check(s.Covered.SetEquals(["101#9"])&&s.Pending.Count==3,"only successful histories covered");
        await Run();
        Check(good==1&&bad==2&&s.Covered.Count==2&&s.Pending.Count==4,"only unsuccessful history fetched again");
        d.Fail=false;main=Stub(2,20,name:"A");await Run();
        Check(s.Jobs.Count==2&&s.Pending.Count==2&&!s.Jobs.ContainsKey("102-3"),"do not replay absent subscriptions");
        s.ClearPending("102");Check(s.Pending.Count==0&&s.Covered.SetEquals(["101#9"]),"clear state scoped to selected series");
    }
    static void Folders(){
        var s=new State();
        var show=new Series("1","2","测试番");
        string Folder()=>s.FolderFor(show,Library);
        Check(Feed.FolderName("..\\..\\CON: Test")=="CON  Test","safe path");
        Check(Feed.FolderName("CON.mp4")=="_CON.mp4","Windows device name");
        var first=Folder();
        Directory.CreateDirectory(first);File.WriteAllText(Path.Combine(first,"unknown.txt"),"keep");
        Throws<FolderConflictException>(()=>Folder(),"unknown non-empty folder rejected");
        s.Jobs["1-1"]=new("1-1","测试番",1,"旧版",1.ToString("x40"),Path.Combine(Library,"测试番 [1]"));
        Check(Folder()==Path.Combine(Library,"测试番 [1]"),"reuse recorded legacy path");
        s.Jobs["1-1"]=s.Jobs["1-1"] with{Folder=Path.GetDirectoryName(Library)!};
        Throws<FolderConflictException>(()=>Folder(),"old job outside root rejected");
    }
    static void Backup(){
        var release=new DirectRelease("NYAA","测试番 [11]",new('c',40),"","",11,300,1048576,5);
        var intent=new DirectAddIntent("101-11","101","测试番",release,Library,JobOrigin.AutoFollow,false,false,false,true,false);
        State s=new();
        s.DirectAddIntents[intent.Key]=intent;
        s.Blocked.Add("10");s.Save();s.Blocked.Add("20");s.Save();
        File.WriteAllText("state.json","{");
        var recovered=State.Read();Check(recovered.Blocked.SetEquals(["10"]),"backup recovers previous snapshot");
        Check(recovered.DirectAddIntents[intent.Key]==intent,"backup preserves pending hash reservation for source trials");
        recovered.Save();Check(State.Read().Blocked.SetEquals(["10"])&&File.Exists("state.json.corrupt"),"corrupt file isolated");
    }
}
