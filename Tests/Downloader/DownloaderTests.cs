using System.Diagnostics;
using System.Net;
using System.Text;

sealed class ScriptedHandler : HttpMessageHandler
{
    readonly Func<HttpRequestMessage,int,Task<HttpResponseMessage>> respond;
    int sequence;
    public readonly List<string> Calls=new();
    public ScriptedHandler(Func<HttpRequestMessage,int,Task<HttpResponseMessage>> respond)=>this.respond=respond;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken){
        int n;
        lock(Calls){Calls.Add(request.Method.Method+" "+request.RequestUri!.PathAndQuery);n=++sequence;}
        return await respond(request,n);
    }
    public static HttpResponseMessage Text(string text,HttpStatusCode status=HttpStatusCode.OK)=>
        new(status){Content=new StringContent(text,Encoding.UTF8,"text/plain")};
    public static HttpResponseMessage Json(string json,HttpStatusCode status=HttpStatusCode.OK)=>
        new(status){Content=new StringContent(json,Encoding.UTF8,"application/json")};
    public int Count(string fragment){lock(Calls)return Calls.Count(x=>x.Contains(fragment));}
}

static class DownloaderTests
{
    static int passed,failed;
    static void Check(bool ok,string name){
        if(ok){passed++;Console.WriteLine("ok "+name);}
        else{failed++;Console.WriteLine("FAIL "+name);}
    }
    static async Task<Exception?> Catch(Func<Task> action){
        try{await action();return null;}
        catch(Exception ex){return ex;}
    }
    static Downloader Make(ScriptedHandler handler,Func<TimeSpan,Task>? wait=null,bool running=true,Action? launch=null,int attempts=4,TimeSpan? delay=null){
        var http=new HttpClient(handler){BaseAddress=new Uri("http://fake.invalid/api/v2/"),Timeout=TimeSpan.FromSeconds(2)};
        return new Downloader(http,()=>running,launch??(()=>throw new InvalidOperationException("launch not expected")),()=> "unit-test-secret",wait??(_=>Task.CompletedTask),attempts,delay??TimeSpan.FromMilliseconds(180));
    }

    static async Task Main(){
        var offline=Make(new ScriptedHandler((_,n)=>Task.FromResult(ScriptedHandler.Json(n==1?
            """{"dl_rate_limit":0,"connection_status":"disconnected"}""":
            """{"dl_rate_limit":0,"connection_status":"firewalled"}"""))));
        Check(!await offline.UnrestrictedDownload()&&await offline.UnrestrictedDownload(),"offline sample excluded, firewalled recovers");
        var policy=new ScriptedHandler((_,_)=>Task.FromResult(ScriptedHandler.Json(
            """{"proxy_type":"HTTP","proxy_bittorrent":true,"proxy_peer_connections":false,"proxy_ip":"sensitive","proxy_port":8080,"current_network_interface":"sensitive","current_interface_address":"sensitive"}""")));
        static bool Conflict(string json)=>Downloader.ProxyConflict(System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(json));
        Check(Conflict("""{"proxy_type":"HTTP","proxy_bittorrent":true,"proxy_ip":"","proxy_port":0}""")&&
            !Conflict("""{"proxy_type":"None","proxy_bittorrent":true}""")&&
            !Conflict("""{"proxy_type":"SOCKS5","proxy_bittorrent":true,"proxy_ip":"example.invalid","proxy_port":8080,"proxy_peer_connections":false}"""),
            "only invalid active proxy triggers the hold, explicit split is preserved");
        var guarded=Make(policy);
        guarded.HoldTransfers=()=>true;
        var (proxyLabel,summary)=await guarded.RouteDetails();
        Check(proxyLabel=="HTTP"&&!summary.Contains("8080"),"network page reports type without proxy endpoint");
        Check(!summary.Contains("sensitive")&&summary.Contains("已配置")&&summary.Contains("Peer 开关 关"),"route summary shows flags only");
        var h=new string('a',40);
        var peer=new IPEndPoint(IPAddress.IPv6Loopback,43210);
        string? posted=null;
        var peerApi=new ScriptedHandler(async (request,n)=>{
            if(n==1)return ScriptedHandler.Json("""{"private":false}""");
            if(n==2)return ScriptedHandler.Json("""{"proxy_type":"None","listen_port":5678}""");
            posted=WebUtility.UrlDecode(await request.Content!.ReadAsStringAsync());
            return ScriptedHandler.Json("{\""+h+"\":{\"added\":1,\"failed\":0}}");
        });
        Check(await Make(peerApi).AddWatchPeer(h,peer)&&posted=="hashes="+h+"&peers=[::1]:43210"&&
            peerApi.Count("POST /api/v2/torrents/addPeers")==1,"watch peer one torrent IPv6");
        foreach(string metadata in new[]{"{}","{\"private\":true}","{\"private\":null}"}){
            var denied=new ScriptedHandler((_,_)=>Task.FromResult(ScriptedHandler.Json(metadata)));
            Check(!await Make(denied).AddWatchPeer(h,peer)&&denied.Calls.Count==1,"watch peer private or unknown");
        }
        using var ended=new CancellationTokenSource();
        var endingApi=new ScriptedHandler((_,n)=>{
            if(n==2)ended.Cancel();
            return Task.FromResult(ScriptedHandler.Json(n==1?
                """{"private":false}""":"""{"proxy_type":"None","listen_port":5678}"""));
        });
        Check(await Catch(()=>Make(endingApi).AddWatchPeer(h,peer,ended.Token)) is OperationCanceledException&&
            endingApi.Count("POST")==0,"closing during peer lookup cancels add");
        var blockedPeer=Make(peerApi);
        blockedPeer.HoldTransfers=()=>true;
        Check(await Catch(()=>blockedPeer.AddWatchPeer(h,peer)) is InvalidOperationException&&peerApi.Calls.Count==3,
            "watch peer respects strict pause");
        var proxyApi=new ScriptedHandler((_,n)=>Task.FromResult(ScriptedHandler.Json(n==1?
            """{"private":false}""":"""{"proxy_type":"SOCKS5","listen_port":5678}""")));
        Check(!await Make(proxyApi).AddWatchPeer(h,peer)&&proxyApi.Count("POST")==0,"watch peer respects proxy");
        Check(await Catch(()=>guarded.Start(h)) is InvalidOperationException&&
            await Catch(()=>guarded.AddMagnet("ignored","ignored",h,false)) is InvalidOperationException&&policy.Calls.Count==1,
            "strict pause prevents transfer writes");
        await guarded.Stop(h);
        Check(policy.Count("torrents/stop")==1,"strict pause permits stop");
        var cold=Make(policy,running:false);
        cold.HoldTransfers=()=>true;
        Check(await Catch(()=>cold.Connect()) is InvalidOperationException e&&e.Message.Contains("严格暂停"),"strict restart never launches qB");
        await TransientRecovery();
        await RetryCapAndSchedule();
        await RealDelayBounded();
        await ForbiddenReauthOnce();
        await ForbiddenRetryCap();
        await ConcurrentReadsShareOneReauth();
        await StartupTooEarly();
        await StartupNeverReadyBounded();
        await WritesNeverRetried();
        var handler=new ScriptedHandler((r,n)=>Task.FromResult(ScriptedHandler.Json("[]")));
        var client=Make(handler);
        foreach(var files in new[]{Array.Empty<string>(),new[]{"c.mkv"},new[]{"a.mkv","[Fonts].zip"}}){
            Check(await Catch(()=>client.AddSelection([1],"ignored",new string('a',40),files)) is InvalidDataException&&handler.Calls.Count==0,"invalid selection never submitted");
        }
        Console.WriteLine($"Downloader tests: {passed} passed, {failed} failed");
        Environment.ExitCode=failed==0?0:1;
    }

    static async Task TransientRecovery(){
        int calls=0;var waits=new List<TimeSpan>();
        var h=new ScriptedHandler(async (req,n)=>{
            if(req.RequestUri!.AbsolutePath.EndsWith("/torrents/info")){
                calls++;
                if(calls<=2)throw new HttpRequestException("connection reset");
                return ScriptedHandler.Json("[]");
            }
            throw new InvalidOperationException("unexpected "+req.RequestUri);
        });
        var d=Make(h,t=>{waits.Add(t);return Task.CompletedTask;});
        var sw=Stopwatch.StartNew();var rows=await d.List();sw.Stop();
        Check(rows.Length==0&&calls==3,"two transient disconnects recover on the third GET");
        Check(waits.Count==2&&waits[0]==TimeSpan.FromMilliseconds(180)&&waits[1]==TimeSpan.FromMilliseconds(360),"read retry backoff is 180ms then 360ms");
        Check(sw.Elapsed<TimeSpan.FromSeconds(2),"injected short retry completes promptly");
        Check(h.Count("GET ")==3&&h.Count("POST ")==0,"recovery uses GET only");
    }

    static async Task RetryCapAndSchedule(){
        var waits=new List<TimeSpan>();int calls=0;
        var h=new ScriptedHandler((req,n)=>{
            calls++;
            return Task.FromException<HttpResponseMessage>(new HttpRequestException("connection refused"));
        });
        var d=Make(h,t=>{waits.Add(t);return Task.CompletedTask;});
        var ex=await Catch(()=>d.List());
        Check(ex is HttpRequestException&&calls==4,"persistent transport failure stops after exactly four attempts");
        Check(waits.Count==3&&waits[0]==TimeSpan.FromMilliseconds(180)&&waits[1]==TimeSpan.FromMilliseconds(360)&&waits[2]==TimeSpan.FromMilliseconds(720),"backoff is finite and exponentially bounded");
        Check(waits.Aggregate(TimeSpan.Zero,(a,b)=>a+b)==TimeSpan.FromMilliseconds(1260),"worst-case planned read delay is 1.26 seconds");

        int calls503=0;var h503=new ScriptedHandler((req,n)=>{calls503++;return Task.FromResult(ScriptedHandler.Json("{}",HttpStatusCode.ServiceUnavailable));});
        var ex503=await Catch(()=>Make(h503).List());
        Check(ex503 is HttpRequestException&&calls503==4,"503 read is retried but also capped at four attempts");
    }

    static async Task RealDelayBounded(){
        int calls=0;var h=new ScriptedHandler((req,n)=>{calls++;return Task.FromException<HttpResponseMessage>(new HttpRequestException("reset"));});
        var d=Make(h,ms=>Task.Delay(ms),delay:TimeSpan.FromMilliseconds(20));
        var sw=Stopwatch.StartNew();var ex=await Catch(()=>d.List());sw.Stop();
        Check(ex is HttpRequestException&&calls==4,"real timed retries also stop at four");
        Check(sw.Elapsed>=TimeSpan.FromMilliseconds(130),$"real elapsed includes all backoff ({sw.ElapsedMilliseconds}ms >= 140ms nominal)");
        Check(sw.Elapsed<TimeSpan.FromSeconds(2),$"real elapsed is bounded ({sw.ElapsedMilliseconds}ms)");
    }

    static async Task ForbiddenReauthOnce(){
        int info=0,logins=0,versions=0;var waits=new List<TimeSpan>();
        var h=new ScriptedHandler((req,n)=>{
            var p=req.RequestUri!.AbsolutePath;
            if(p.EndsWith("/auth/login")){logins++;return Task.FromResult(ScriptedHandler.Text("Ok."));}
            if(p.EndsWith("/app/version")){versions++;return Task.FromResult(ScriptedHandler.Text("v5"));}
            if(p.EndsWith("/torrents/info")){info++;return Task.FromResult(info==1?ScriptedHandler.Json("{}",HttpStatusCode.Forbidden):ScriptedHandler.Json("[]"));}
            throw new InvalidOperationException("unexpected "+p);
        });
        var d=Make(h,t=>{waits.Add(t);return Task.CompletedTask;});
        await d.Connect();var rows=await d.List();
        Check(rows.Length==0&&info==2,"403 triggers re-login then one successful read retry");
        Check(logins==2&&versions==4,"403 reauthenticates exactly once for the read");
        Check(waits.Count==1&&waits[0]==TimeSpan.FromMilliseconds(180),"403 retry uses bounded backoff");
    }

    static async Task ForbiddenRetryCap(){
        int info=0,logins=0;var waits=new List<TimeSpan>();
        var h=new ScriptedHandler((req,n)=>{
            var p=req.RequestUri!.AbsolutePath;
            if(p.EndsWith("/auth/login")){logins++;return Task.FromResult(ScriptedHandler.Text("Ok."));}
            if(p.EndsWith("/app/version"))return Task.FromResult(ScriptedHandler.Text("v5"));
            if(p.EndsWith("/torrents/info")){info++;return Task.FromResult(ScriptedHandler.Json("{}",HttpStatusCode.Forbidden));}
            throw new InvalidOperationException("unexpected "+p);
        });
        var d=Make(h,t=>{waits.Add(t);return Task.CompletedTask;});
        await d.Connect();
        var ex=await Catch(()=>d.List());
        Check(ex is HttpRequestException&&info==4,"persistent 403 never loops more than four read attempts");
        Check(logins==4&&waits.Count==3&&waits[2]==TimeSpan.FromMilliseconds(720),"persistent 403 reauth is finite with bounded backoff");
    }

    static async Task ConcurrentReadsShareOneReauth(){
        const int N=8;
        int active=0,maxActive=0,info=0,logins=0,versions=0,waits=0;
        var gate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var h=new ScriptedHandler(async (req,n)=>{
            var p=req.RequestUri!.AbsolutePath;
            if(p.EndsWith("/auth/login")){Interlocked.Increment(ref logins);return ScriptedHandler.Text("Ok.");}
            if(p.EndsWith("/app/version")){Interlocked.Increment(ref versions);return ScriptedHandler.Text("v5");}
            if(p.EndsWith("/torrents/info")){
                int now=Interlocked.Increment(ref active);
                int seen;
                while(now>(seen=Volatile.Read(ref maxActive)))Volatile.Write(ref maxActive,now);
                int call=Interlocked.Increment(ref info);
                if(call<=N){
                    if(now==N)gate.TrySetResult();
                    await gate.Task;
                    Interlocked.Decrement(ref active);
                    return ScriptedHandler.Json("{}",HttpStatusCode.Forbidden);
                }
                Interlocked.Decrement(ref active);
                return ScriptedHandler.Json("[]");
            }
            throw new InvalidOperationException("unexpected "+p);
        });
        var d=Make(h,t=>{Interlocked.Increment(ref waits);return Task.CompletedTask;});
        await d.Connect();
        var all=Enumerable.Range(0,N).Select(_=>d.List()).ToArray();
        var allDone=Task.WhenAll(all);
        var completed=await Task.WhenAny(allDone,Task.Delay(3000));
        if(completed!=allDone){Check(false,"concurrent reads complete without deadlock");return;}
        var rows=await allDone;
        Check(rows.Length==N&&rows.All(r=>r.Length==0),"all concurrent read callers recover");
        Check(maxActive==N,"all simulated reads were genuinely in flight at once");
        Check(info==N*2,"each caller retried its read exactly once");
        Check(logins==2&&versions==4,"concurrent 403 burst shares a single re-login");
        Check(waits==N,"each retried read applies one backoff wait");
    }

    static async Task StartupTooEarly(){
        int launches=0,versions=0,logins=0;var waits=new List<TimeSpan>();
        var h=new ScriptedHandler((req,n)=>{
            var p=req.RequestUri!.AbsolutePath;
            if(p.EndsWith("/app/version")){
                int v=Interlocked.Increment(ref versions);
                if(v<=2)return Task.FromException<HttpResponseMessage>(new HttpRequestException("connection refused: starting"));
                return Task.FromResult(ScriptedHandler.Text("v5"));
            }
            if(p.EndsWith("/auth/login")){logins++;return Task.FromResult(ScriptedHandler.Text("Ok."));}
            throw new InvalidOperationException("unexpected "+p);
        });
        var d=Make(h,t=>{waits.Add(t);return Task.CompletedTask;},running:false,launch:()=>launches++);
        await d.Connect();
        Check(launches==1&&logins==1,"not-running engine is launched once then authenticated after it becomes ready");
        Check(versions==4,"two too-early probes are retried, then readiness and post-login checks run");
        Check(waits.Count==2&&waits.All(x=>x==TimeSpan.FromMilliseconds(500)),"startup readiness retries wait 500ms per failed probe");
    }

    static async Task StartupNeverReadyBounded(){
        int launches=0,versions=0,logins=0,waits=0;
        var h=new ScriptedHandler((req,n)=>{
            var p=req.RequestUri!.AbsolutePath;
            if(p.EndsWith("/app/version")){Interlocked.Increment(ref versions);return Task.FromException<HttpResponseMessage>(new HttpRequestException("refused"));}
            if(p.EndsWith("/auth/login")){Interlocked.Increment(ref logins);return Task.FromResult(ScriptedHandler.Text("Ok."));}
            throw new InvalidOperationException("unexpected "+p);
        });
        var d=Make(h,t=>{Interlocked.Increment(ref waits);return Task.CompletedTask;},running:false,launch:()=>launches++);
        var ex=await Catch(()=>d.Connect());
        Check(ex is HttpRequestException&&ex.Message.Contains("未就绪"),"never-ready engine produces a clear bounded failure");
        Check(launches==1&&versions==64&&waits==63&&logins==0,"startup probes span 30s with bounded waits and never post login to absent engine");
    }

    static async Task WritesNeverRetried(){
        const string hash="0123456789abcdef0123456789abcdef01234567";
        var writes=new (string name,Func<Downloader,Task> run)[]{
            ("Stop",d=>d.Stop(hash)),("Start",d=>d.Start(hash)),("Prioritize",d=>d.Prioritize(hash)),("RemoveLinks",d=>d.RemoveLinks(new[]{hash}))
        };
        foreach(var (name,run) in writes){
            int posts=0;
            var h=new ScriptedHandler((req,n)=>{
                if(req.Method==HttpMethod.Post){Interlocked.Increment(ref posts);return Task.FromException<HttpResponseMessage>(new HttpRequestException("connection reset"));}
                throw new InvalidOperationException("write sent unexpected non-POST "+req.RequestUri);
            });
            var ex=await Catch(()=>run(Make(h)));
            Check(ex is HttpRequestException&&posts==1,name+" write is never auto-resent after transport failure");
        }
        int posts503=0;
        var h503=new ScriptedHandler((req,n)=>{posts503++;return Task.FromResult(ScriptedHandler.Text("error",HttpStatusCode.ServiceUnavailable));});
        var ex503=await Catch(()=>Make(h503).RemoveLinks(new[]{hash}));
        Check(ex503 is HttpRequestException&&posts503==1,"503 mutation response is never retried");
        int addPosts=0;
        var hAdd=new ScriptedHandler((req,n)=>{
            if(req.Method==HttpMethod.Post){Interlocked.Increment(ref addPosts);return Task.FromException<HttpResponseMessage>(new HttpRequestException("reset during add"));}
            throw new InvalidOperationException("unexpected");
        });
        string folder=Path.Combine(Path.GetTempPath(),"Miku-Downloader-Tests",Guid.NewGuid().ToString("N"));
        try{
            var exAdd=await Catch(()=>Make(hAdd).Add(new byte[]{1},folder,hash,true));
            Check(exAdd is HttpRequestException&&addPosts==1,"Add (multipart POST) is never auto-resent after transport failure");
        }finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
}
