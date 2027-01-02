using System.Diagnostics;
using System.Net;
using System.Net.WebSockets;
using System.Text.Json;

var builder=WebApplication.CreateSlimBuilder();
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(o=>{
    o.Listen(IPAddress.Loopback,0);
    o.Limits.MaxConcurrentConnections=20;
    o.Limits.MaxRequestBodySize=0;
    o.AddServerHeader=false;
});
var app=builder.Build();
var target=new StreamTarget(new string('c',40),"synthetic",0,100,100,1);
var room=new WatchRoom(target);
room.Publish(0,true);
var clock=Stopwatch.StartNew();
app.UseWebSockets();
app.MapGet("/sample",async (HttpContext ctx)=>{
    if(!ctx.WebSockets.IsWebSocketRequest){ctx.Response.StatusCode=400;return;}
    var lease=room.Join(Guid.NewGuid(),WatchResource.Id(target));
    if(lease==Guid.Empty){ctx.Response.StatusCode=429;return;}
    try{
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted,app.Lifetime.ApplicationStopping);
        deadline.CancelAfter(TimeSpan.FromSeconds(65));
        using var ws=await ctx.WebSockets.AcceptWebSocketAsync();
        long sequence=0;
        Console.WriteLine($"joined {DateTime.UtcNow:O} count={room.Guests}");
        try{
            while(!deadline.IsCancellationRequested){
                var state=room.Guest(lease,new(++sequence,WatchAction.Poll));
                var payload=JsonSerializer.SerializeToUtf8Bytes(new{seq=sequence,ms=state.PositionMs,playing=state.Playing,revision=state.Revision});
                await ws.SendAsync(payload,WebSocketMessageType.Text,true,deadline.Token);
                await Task.Delay(250,deadline.Token);
            }
        }catch(Exception e) when(e is IOException or WebSocketException or OperationCanceledException){}
    }finally{room.Disconnect(lease);Console.WriteLine($"left count={room.Guests}");}
});
await app.StartAsync();
Console.WriteLine(app.Urls.Single());
using var tick=new PeriodicTimer(TimeSpan.FromMilliseconds(50));
while(clock.Elapsed<TimeSpan.FromMinutes(60)&&!app.Lifetime.ApplicationStopping.IsCancellationRequested&&await tick.WaitForNextTickAsync()){
    long ms=clock.ElapsedMilliseconds%16000;
    room.Publish(ms<5000?ms:ms<9000?5000:ms+11000,ms<5000||ms>=9000);
}
room.Close();
await app.StopAsync();

sealed record StreamTarget(string Hash,string Name,long FileOffset,long FileSize,int PieceSize,int PieceCount);
