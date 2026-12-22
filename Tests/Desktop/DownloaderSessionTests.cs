using System.Net;

sealed class SessionExpiryQb:HttpMessageHandler {
    internal int Logins,Starts,Adds;
    internal string? NextHash;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
        string path=request.RequestUri!.AbsolutePath;
        if(path=="/app/version")return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("2.0.0")});
        if(path=="/auth/login"){Logins++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("Ok.")});}
        if(path=="/torrents/start"){
            Starts++;
            if(Starts==1)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden){Content=new StringContent("Forbidden")});
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("Ok.")});
        }
        if(path=="/torrents/add"){
            Adds++;
            if(Adds%2==1)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden){Content=new StringContent("Forbidden")});
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("Ok.")});
        }
        if(path=="/torrents/info"){
            var list=new[]{new Transfer(NextHash??throw new InvalidOperationException("NextHash not configured"),
                "种子","stoppedDL",0,0,"","folder",100)};
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){
                Content=new StringContent(System.Text.Json.JsonSerializer.Serialize(list),System.Text.Encoding.UTF8,"application/json")});
        }
        throw new InvalidOperationException("unexpected fake qB request "+path);
    }
}

sealed class MutationRetryQb:HttpMessageHandler {
    internal int Logins,Starts,Adds;
    internal string Mode="";
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
        string path=request.RequestUri!.AbsolutePath;
        if(path=="/app/version")return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("2.0.0")});
        if(path=="/auth/login"){
            Logins++;
            if(Mode=="login403")return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden){Content=new StringContent("Forbidden")});
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("Ok.")});
        }
        if(path=="/torrents/start"){
            Starts++;
            if(Mode=="start500"&&Starts==1)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError){Content=new StringContent("error")});
            if(Mode=="startdrop"&&Starts==1)throw new HttpRequestException("connection dropped");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("Ok.")});
        }
        if(path=="/torrents/add"){
            Adds++;
            if(Mode=="add403")return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden){Content=new StringContent("Forbidden")});
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("Ok.")});
        }
        throw new InvalidOperationException("unexpected fake qB request "+path);
    }
}

sealed class ReadRetryQb(HttpStatusCode failStatus,int failuresBeforeSuccess):HttpMessageHandler {
    internal int Logins,InfoCalls;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
        string path=request.RequestUri!.AbsolutePath;
        if(path=="/app/version")return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("2.0.0")});
        if(path=="/auth/login"){Logins++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("Ok.")});}
        if(path=="/torrents/info"){
            InfoCalls++;
            if(InfoCalls<=failuresBeforeSuccess)return Task.FromResult(new HttpResponseMessage(failStatus){Content=new StringContent("fail")});
            var rows=new[]{new Transfer(new string('e',40),"测试","downloading",0,0,"","folder",100)};
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){
                Content=new StringContent(System.Text.Json.JsonSerializer.Serialize(rows),System.Text.Encoding.UTF8,"application/json")});
        }
        throw new InvalidOperationException("unexpected fake qB request "+path);
    }
}

static partial class DesktopTests {
    static async Task ExerciseDownloaderSessionRefresh(){
        var qb=new SessionExpiryQb();
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        var client=new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"test-secret",
            _=>Task.CompletedTask,2,TimeSpan.Zero);
        await client.Connect();
        await client.Start(new string('a',40));
        Check(qb.Starts==2&&qb.Logins==2,"expired qB session refreshes once and retries a forbidden start");
    }
    static async Task ExerciseDownloaderAuthRefreshAdds(){
        var qb=new SessionExpiryQb();
        using var http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
        var client=new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"test-secret",
            _=>Task.CompletedTask,2,TimeSpan.Zero);
        await client.Connect();
        string magnetHash=new string('b',40);
        await client.AddMagnet("magnet:?xt=urn:btih:"+magnetHash,"folder",magnetHash,false);
        Check(qb.Adds==2&&qb.Logins==2,"forbidden magnet add refreshes the session once and retries");
        qb.Adds=0;
        const string info="d6:lengthi100e4:name5:a.mkv12:piece lengthi100e6:pieces20:12345678901234567890e";
        byte[] seed=System.Text.Encoding.ASCII.GetBytes("d4:info"+info+"e");
        string hash=Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.ASCII.GetBytes(info)));
        qb.NextHash=hash;
        await client.Add(seed,"folder",hash,test:true);
        Check(qb.Adds==2&&qb.Logins==3,"forbidden multipart torrent add refreshes the session once and retries");
    }
    static async Task ExerciseDownloaderMutationNoReplay(){
        static Downloader Client(MutationRetryQb qb,out HttpClient http){
            http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
            return new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"test-secret",
                _=>Task.CompletedTask,2,TimeSpan.Zero);
        }
        var q500=new MutationRetryQb{Mode="start500"};
        var c500=Client(q500,out var http500);using var hold500=http500;
        await c500.Connect();
        bool threw500=false;
        try{await c500.Start(new string('c',40));}catch(HttpRequestException){threw500=true;}
        Check(threw500&&q500.Starts==1&&q500.Logins==1,"5xx mutation is not retried and does not trigger relogin");
        var qdrop=new MutationRetryQb{Mode="startdrop"};
        var cdrop=Client(qdrop,out var httpdrop);using var holddrop=httpdrop;
        await cdrop.Connect();
        bool threwdrop=false;
        try{await cdrop.Start(new string('c',40));}catch(HttpRequestException){threwdrop=true;}
        Check(threwdrop&&qdrop.Starts==1&&qdrop.Logins==1,"transport failure never replays a mutation");
        var qadd=new MutationRetryQb{Mode="add403"};
        var cadd=Client(qadd,out var httpadd);using var holdadd=httpadd;
        await cadd.Connect();
        bool threwadd=false;
        try{await cadd.AddMagnet("magnet:?xt=urn:btih:"+new string('d',40),"folder",new string('d',40),false);}
        catch(HttpRequestException){threwadd=true;}
        Check(threwadd&&qadd.Adds==2&&qadd.Logins==2,"persistent 403 on Add retries at most once");
        var qlogin=new MutationRetryQb{Mode="login403"};
        var clogin=Client(qlogin,out var httplogin);using var holdlogin=httplogin;
        bool threwlogin=false;
        try{await clogin.Connect();}catch(HttpRequestException){threwlogin=true;}
        Check(threwlogin&&qlogin.Logins==1,"a forbidden auth/login is never recursively retried");
    }
    static async Task ExerciseDownloaderReadRetryBoundaries(){
        static Downloader Client(ReadRetryQb qb,out HttpClient http){
            http=new HttpClient(qb){BaseAddress=new Uri("http://fake.invalid/")};
            return new Downloader(http,()=>true,()=>throw new InvalidOperationException(),()=>"test-secret",
                _=>Task.CompletedTask,2,TimeSpan.Zero);
        }
        var recover=new ReadRetryQb(HttpStatusCode.Forbidden,1);
        var c1=Client(recover,out var h1);using var hold1=h1;
        await c1.Connect();
        var rows=await c1.List();
        Check(rows.Length==1&&recover.Logins==2&&recover.InfoCalls==2,"GET 403 refreshes the session and retries once");
        var forbidden=new ReadRetryQb(HttpStatusCode.Forbidden,99);
        var c2=Client(forbidden,out var h2);using var hold2=h2;
        await c2.Connect();
        bool threw403=false;
        try{await c2.List();}catch(HttpRequestException ex){threw403=ex.StatusCode==HttpStatusCode.Forbidden;}
        Check(threw403&&forbidden.InfoCalls==2&&forbidden.Logins==2,"persistent GET 403 is bounded by readAttempts");
        var serverError=new ReadRetryQb(HttpStatusCode.InternalServerError,99);
        var c3=Client(serverError,out var h3);using var hold3=h3;
        await c3.Connect();
        bool threw500=false;
        try{await c3.List();}catch(HttpRequestException ex){threw500=ex.StatusCode==HttpStatusCode.InternalServerError;}
        Check(threw500&&serverError.InfoCalls==2&&serverError.Logins==1,"GET 5xx retries readAttempts times without a new login");
    }
}
