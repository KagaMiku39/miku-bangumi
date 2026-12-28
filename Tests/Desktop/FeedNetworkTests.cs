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
    sealed class FaultSource:HttpMessageHandler {
        public int Reads;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
            if(++Reads<=2)throw new TaskCanceledException();
            return Task.FromResult(new HttpResponseMessage{Content=new StringContent("<rss><channel><title>x</title></channel></rss>")});
        }
    }
    static async Task ExerciseFeedNetworkFallbacks(){
        Check(Desk.TemporaryLookupFailure(new TaskCanceledException())&&
            Desk.TemporaryLookupFailure(new HttpRequestException())&&
            Desk.TemporaryLookupFailure(new HttpRequestException("",null,HttpStatusCode.BadGateway))&&
            !Desk.TemporaryLookupFailure(new HttpRequestException("",null,HttpStatusCode.NotFound))&&
            !Desk.TemporaryLookupFailure(new InvalidDataException()),"proxy outages do not exhaust plan source attempts");
        var link=new LinkWatch();
        var wifi=new LinkState(true,1,true);
        var hotspot=new LinkState(true,2,true);
        link.Update(wifi,0);
        Check(link.Ready(6000)&&wifi.Label.Contains("非计量"),"unmetered Wi-Fi stabilizes");
        link.Update(hotspot,7000);
        Check(!link.Ready(12999)&&link.Ready(13000)&&hotspot.Label=="计量网络","metered change interrupts sampling");
        link.Update(hotspot,14000,true);
        Check(!link.Ready(19000),"same-cost address change resets observation");
        link.Update(new(false,0,false),20000);
        Check(!link.Ready(220000),"no automatic advance across long outage");
        link.Update(default,221000);
        Check(!link.Ready(240000),"unknown link gives no source evidence");
        link.Update(wifi,241000);
        Check(link.Ready(247000),"network return starts new observation");
        var at=DateTime.UtcNow;
        var prior=new PlanEpisode{LastProgressUtc=at,LastProgress=.3,Attempts=1};
        var saved=System.Text.Json.JsonSerializer.Serialize(prior);
        var restored=System.Text.Json.JsonSerializer.Deserialize<PlanEpisode>(saved)!;
        Desk.ObservePlanProgress(restored,new Transfer("x","","stalledDL",.3,0,"","",0),at.AddHours(1));
        Check(!restored.Deferred&&restored.Attempts==1,"restart downtime cannot defer a saved episode");
        const string rss="https://mikanani.me/RSS/Bangumi?bangumiId=1&subgroupid=2";
        static HttpClient Client(FeedHttpHandler handler){var c=new HttpClient(handler);return c;}
        var metadataDirect=new FaultSource();
        var metadataSystem=new FaultSource{Reads=1};
        using(var direct=new HttpClient(metadataDirect))using(var system=new HttpClient(metadataSystem)){
            bool failed=false;
            try{using var _=await BangumiInfo.SearchApi("样本",10,default,direct,system);}catch(OperationCanceledException){failed=true;}
            Check(failed&&metadataDirect.Reads==1&&metadataSystem.Reads==2,"metadata double timeout stops after two routes");
            using var recovered=await BangumiInfo.SearchApi("样本",10,default,direct,system);
            Check(recovered.IsSuccessStatusCode&&metadataSystem.Reads==3,"metadata recovers via system client");
            using var local=await BangumiInfo.SearchApi("样本",10,default,direct,system);
            Check(local.IsSuccessStatusCode&&metadataSystem.Reads==3,"working direct metadata never touches failed proxy");
        }
        var outage=new FaultSource();
        var directPath=new FeedHttpHandler(HttpStatusCode.OK);
        using(var system=new HttpClient(outage))using(var direct=Client(directPath)){
            bool timeout=false;
            try{await Feed.ReadNetwork(rss,false,direct,system);}catch(OperationCanceledException){timeout=true;}
            Check(timeout&&outage.Reads==2&&directPath.Calls.Count==0,"timeout never escapes to direct search");
            Check((await Feed.ReadNetwork(rss,false,direct,system)).Length>0&&outage.Reads==3,"next search recovers without replay");
        }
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
