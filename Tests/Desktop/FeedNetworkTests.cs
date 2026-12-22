using System.Net;
using System.Text;

sealed class FeedHttpHandler(HttpStatusCode primaryStatus,HttpStatusCode mirrorStatus=HttpStatusCode.OK,byte[]? body=null):HttpMessageHandler {
    internal readonly List<string> Calls=[];
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
        string host=request.RequestUri!.Host;
        Calls.Add(host);
        var status=host=="mikanani.me"?primaryStatus:mirrorStatus;
        byte[] payload=body??Encoding.UTF8.GetBytes("<rss><channel><title>x</title></channel></rss>");
        return Task.FromResult(new HttpResponseMessage(status){Content=new ByteArrayContent(status==HttpStatusCode.OK?payload:[]) });
    }
}

static partial class DesktopTests {
    static async Task ExerciseFeedNetworkFallbacks(){
        const string rss="https://mikanani.me/RSS/Bangumi?bangumiId=1&subgroupid=2";
        static HttpClient Client(FeedHttpHandler handler){var c=new HttpClient(handler);return c;}
        var limited=new FeedHttpHandler(HttpStatusCode.TooManyRequests);
        using(var proxy=Client(limited))using(var system=Client(limited)){
            bool threw=false;
            try{await Feed.ReadNetwork(rss,false,proxy,system);}catch(HttpRequestException ex){threw=ex.StatusCode==HttpStatusCode.TooManyRequests;}
            Check(threw&&limited.Calls.Count==1&&limited.Calls[0]=="mikanani.me","429 is not retried and never falls back to mirror");
        }
        var serverError=new FeedHttpHandler(HttpStatusCode.InternalServerError);
        using(var proxy=Client(serverError))using(var system=Client(serverError)){
            var data=await Feed.ReadNetwork(rss,false,proxy,system);
            Check(data.Length>0&&serverError.Calls.SequenceEqual(["mikanani.me","mikanime.tv"]),
                "non-mirror 5xx falls back to the mirror once");
        }
        var notFound=new FeedHttpHandler(HttpStatusCode.NotFound);
        using(var proxy=Client(notFound))using(var system=Client(notFound)){
            bool threw=false;
            try{await Feed.ReadNetwork(rss,false,proxy,system);}catch(HttpRequestException ex){threw=ex.StatusCode==HttpStatusCode.NotFound;}
            Check(threw&&notFound.Calls.Count==1,"non-mirror 4xx is not retried");
        }
        const string personal="https://mikanani.me/RSS/MyBangumi?token=secret";
        var privateError=new FeedHttpHandler(HttpStatusCode.InternalServerError);
        using(var proxy=Client(privateError))using(var system=Client(privateError)){
            bool threw=false;
            try{await Feed.ReadNetwork(personal,false,proxy,system);}catch(HttpRequestException){threw=true;}
            Check(threw&&privateError.Calls.Count==1&&privateError.Calls[0]=="mikanani.me",
                "private personal RSS never falls back to the mirror");
        }
        var proxyDown=new FeedHttpHandler(HttpStatusCode.InternalServerError,HttpStatusCode.InternalServerError);
        var systemOk=new FeedHttpHandler(HttpStatusCode.OK,HttpStatusCode.OK);
        using(var proxy=Client(proxyDown))using(var system=Client(systemOk)){
            var data=await Feed.ReadNetwork(rss,true,proxy,system);
            Check(data.Length>0&&proxyDown.Calls.SequenceEqual(["mikanime.tv"])&&systemOk.Calls.SequenceEqual(["mikanani.me"]),
                "explicit mirror mode uses the no-proxy client first and falls back to primary via the system client");
        }
    }
}
