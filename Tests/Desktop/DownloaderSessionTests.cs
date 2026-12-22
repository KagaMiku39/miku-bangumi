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
}
