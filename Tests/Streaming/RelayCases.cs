using System.Net.WebSockets;
using static StreamingTests;
static class RelayCases {
    internal static async Task Run(Uri uri){
        using var timeout=new CancellationTokenSource(25000);
        var ct=timeout.Token;
        string series=WatchWire.Series(Guid.NewGuid().ToString()),resource=new string('b',64);
        async Task<WatchListing[]> List(string key){
            using var socket=await WatchWire.Connect(uri,new("list",key),ct);
            return await WatchWire.Read<WatchListing[]>(socket,ct);
        }
        Check((await List(series)).Length==0,"sharing off");
        using var host=await WatchWire.Connect(uri,new("host",series,resource,7),ct);
        var id=Guid.Parse(await WatchWire.Read<string>(host,ct));
        await WatchWire.Send(host,new WatchTick(8000,true),ct);
        await Task.Delay(100,ct);
        using var other=await WatchWire.Connect(uri,new("host",series,resource,8),ct);
        await WatchWire.Read<string>(other,ct);
        await WatchWire.Send(other,new WatchTick(1234,false),ct);
        await Task.Delay(100,ct);
        Check((await List(series)).Length==2&&(await List(WatchWire.Series("other"))).Length==0,"same series only, two hosts");
        WatchHello join=new("guest",series,resource,7,id);
        async Task Reject(WatchHello request,string label){
            using var denied=await WatchWire.Connect(uri,request,ct);
            try{await WatchWire.Read<WatchTick>(denied,ct);Check(false,label);}
            catch(Exception e) when(e is WebSocketException or IOException){Check(true,label);}
        }
        await Reject(join with{Resource=new string('a',64)},"other resource blocked");
        var guests=await Task.WhenAll(Enumerable.Range(0,9).Select(_=>WatchWire.Connect(uri,join,ct)));
        try{
            var initial=await Task.WhenAll(guests.Select(s=>WatchWire.Read<WatchTick>(s,ct)));
            Check(initial.All(t=>t==new WatchTick(8000,true)),"ten users in selected room");
            await Reject(join,"room full");
            await WatchWire.Send(guests[0],new WatchTick(0,false),ct);
            await Task.Delay(300,ct);
            Check((await List(series)).Single(x=>x.Room==id).Guests==8,"unauthorized sender removed");
            await WatchWire.Send(host,new WatchTick(12345,false),ct);
            foreach(var guest in guests.Skip(1)){
                for(int i=0;;i++){
                    var value=await WatchWire.Read<WatchTick>(guest,ct);
                    if(value==new WatchTick(12345,false))break;
                    if(i>6||value!=new WatchTick(8000,true))throw new IOException("unexpected update");
                }
            }
            Check(true,"remaining clients follow host pause and seek");
            host.Dispose();
            await Task.Delay(300,ct);
            await Reject(join,"closed share rejected");
            Check((await List(series)).Length==1,"other host unaffected");
        }finally{foreach(var guest in guests)guest.Dispose();}
    }
}
