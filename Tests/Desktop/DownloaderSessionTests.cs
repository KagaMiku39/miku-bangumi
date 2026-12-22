using System.Net;

sealed class SessionExpiryQb:HttpMessageHandler {
    internal int Logins,Starts;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
        string path=request.RequestUri!.AbsolutePath;
        if(path=="/app/version")return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("2.0.0")});
        if(path=="/auth/login"){Logins++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("Ok.")});}
        if(path=="/torrents/start"){
            Starts++;
            if(Starts==1)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden){Content=new StringContent("Forbidden")});
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("Ok.")});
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
}
