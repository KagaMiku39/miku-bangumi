using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Text.Json;

var builder=WebApplication.CreateSlimBuilder();
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(k=>{
    k.Listen(IPAddress.Loopback,49832);
    k.Limits.MaxConcurrentConnections=100;
    k.Limits.MaxConcurrentUpgradedConnections=256;
    k.Limits.MaxRequestBodySize=0;
    k.AddServerHeader=false;
});
var app=builder.Build();
var sessions=new ConcurrentDictionary<Guid,Session>();
app.UseWebSockets();
app.MapGet("/v1/watch",async (HttpContext ctx)=>{
    if(!ctx.WebSockets.IsWebSocketRequest||ctx.Request.Headers.ContainsKey("Origin")){
        ctx.Response.StatusCode=400;return;
    }
    using var socket=await ctx.WebSockets.AcceptWebSocketAsync();
    using var stop=CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted,app.Lifetime.ApplicationStopping);
    var ct=stop.Token;
    try{
        var request=await WatchWire.Read<WatchHello>(socket,ct);
        static bool Digest(string? value)=>value is {Length:64}&&value.All(char.IsAsciiHexDigit);
        if(!Digest(request.Series))return;
        if(request.Role=="list"){
            var rows=sessions.Where(p=>p.Value.Hello.Series==request.Series&&p.Value.Current!=null)
                .OrderBy(p=>p.Key).Take(24).Select(p=>new WatchListing(p.Key,p.Value.Hello.Episode,p.Value.Guests,p.Value.Hello.Name)).ToArray();
            await WatchWire.Send(socket,rows,ct);
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"",ct);
            return;
        }
        if(!Digest(request.Resource)||request.Episode is <0 or >99999)return;
        if(request.Role=="host"){
            if(!WatchNames.Valid(request.Name))return;
            var id=Guid.NewGuid();
            var session=new Session(request);
            session.Register(id,ctx,request.Port);
            if(!sessions.TryAdd(id,session))return;
            try{
                await WatchWire.Send(socket,id.ToString("N"),ct);
                while(true){
                    var tick=await WatchWire.Read<WatchTick>(socket,ct);
                    if(tick.Position is <0 or >2592000000)return;
                    session.Current=new(tick.Position,tick.Playing);
                    await WatchWire.Send(socket,new WatchReceipt(session.Guests,session.Others(id)),ct);
                    await Task.Delay(50,ct);
                }
            }finally{sessions.TryRemove(id,out _);session.Current=null;}
        }
        if(request.Role!="guest"||!sessions.TryGetValue(request.Room,out var owner)||
            owner.Hello.Series!=request.Series||owner.Hello.Episode!=request.Episode||
            owner.Hello.Resource!=request.Resource||owner.Current==null)return;
        var guestId=Guid.NewGuid();
        if(Interlocked.Increment(ref owner.Guests)>9){Interlocked.Decrement(ref owner.Guests);return;}
        try{
            // A guest sends no further frames. Close on any input without
            // forwarding it or letting a slow socket block the host.
            owner.Register(guestId,ctx,request.Port);
            var incoming=socket.ReceiveAsync(new ArraySegment<byte>(new byte[1]),ct);
            try{
                while(owner.Current is {} snapshot&&!incoming.IsCompleted){
                    await WatchWire.Send(socket,snapshot with{Peers=owner.Others(guestId)},ct);
                    if(await Task.WhenAny(incoming,Task.Delay(200,ct))==incoming)break;
                }
            }finally{
                stop.Cancel();
                await incoming;
            }
        }finally{owner.Peers.TryRemove(guestId,out _);Interlocked.Decrement(ref owner.Guests);}
    }catch(Exception ex) when(ex is OperationCanceledException or IOException or WebSocketException or JsonException or InvalidDataException){}
});
await app.RunAsync();

sealed class Session(WatchHello hello){
    internal readonly WatchHello Hello=hello;
    internal volatile WatchTick? Current;
    internal int Guests;
    internal readonly ConcurrentDictionary<Guid,IPEndPoint> Peers=new();
    internal void Register(Guid member,HttpContext context,ushort port){
        // Only the local TLS front end is allowed to supply the observed IP.
        if(Environment.GetEnvironmentVariable("WATCH_TRUST_PROXY")!="1"||
            !IPAddress.TryParse(context.Request.Headers["X-Watch-IP"].ToString(),out var ip))return;
        var endpoint=new IPEndPoint(ip,port);
        if(WatchEndpoint.Allowed(endpoint))Peers[member]=endpoint;
    }
    internal string[]? Others(Guid member)=>Peers.TryGetValue(member,out var self)
        ?Peers.Values.Where(p=>!p.Address.Equals(self.Address)).Select(p=>p.ToString()).Distinct().Take(9).ToArray():null;
}
