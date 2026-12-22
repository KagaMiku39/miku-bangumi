using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;

// Only public lookup traffic. Never put qB, its peer connections or its Web API here.
sealed class SiteGate(HttpMessageHandler inner,bool artwork=false):DelegatingHandler(inner){
    sealed class Site{
        internal readonly SemaphoreSlim Start=new(1);
        internal readonly SemaphoreSlim Slots=new(2);
        internal long Next,BlockedUntil;
        internal int Failures;
    }
    static readonly ConcurrentDictionary<string,Site> sites=new(StringComparer.OrdinalIgnoreCase);
    static string Key(Uri uri)=>uri.IdnHost.TrimEnd('.').ToLowerInvariant() switch{
        "mikanani.me" or "mikanime.tv"=>"mikanani.me",
        var host=>host
    };
    static void Check(Site site){
        if(Environment.TickCount64<Interlocked.Read(ref site.BlockedUntil))
            throw new HttpRequestException("网站暂缓请求，稍后自动重试",null,HttpStatusCode.TooManyRequests);
    }
    static void Observe(Site site,HttpResponseMessage reply){
        lock(site){
            var status=reply.StatusCode;
            if(reply.IsSuccessStatusCode){site.Failures=0;return;}
            if(status is not (HttpStatusCode.TooManyRequests or HttpStatusCode.Forbidden or HttpStatusCode.ServiceUnavailable)
                &&reply.Headers.RetryAfter==null)return;
            int fallback=status switch{
                HttpStatusCode.Forbidden=>1800,
                HttpStatusCode.TooManyRequests=>300,
                _=>30
            };
            int seconds=fallback<<Math.Min(3,site.Failures++);
            var advice=reply.Headers.RetryAfter;
            var delay=advice?.Delta??(advice?.Date-DateTimeOffset.UtcNow)??TimeSpan.Zero;
            long ms=(long)Math.Max(delay.TotalMilliseconds,seconds*1000d);
            Interlocked.Exchange(ref site.BlockedUntil,Math.Max(site.BlockedUntil,Environment.TickCount64+ms));
        }
    }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
        var uri=request.RequestUri!;
        var site=sites.GetOrAdd(Key(uri),_=>new());
        Check(site);
        await site.Slots.WaitAsync(ct).ConfigureAwait(false);
        try{
            await site.Start.WaitAsync(ct).ConfigureAwait(false);
            try{
                Check(site);
                long wait=site.Next-Environment.TickCount64;
                if(wait>0)await Task.Delay((int)wait,ct).ConfigureAwait(false);
                Check(site);ct.ThrowIfCancellationRequested();
                site.Next=Environment.TickCount64+(artwork?220:uri.AbsolutePath.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase)?600:900);
            }finally{site.Start.Release();}
            var reply=await base.SendAsync(request,ct).ConfigureAwait(false);
            Observe(site,reply);
            return reply;
        }finally{site.Slots.Release();}
    }
}
