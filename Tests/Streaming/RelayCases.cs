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
        foreach(string ip in new[]{"0.0.0.0","10.1.2.3","100.64.0.1","127.0.0.1","169.254.169.254","172.31.1.1","192.168.1.1","198.18.0.1","203.0.113.4","224.1.2.3","::1","::ffff:127.0.0.1"})
            Check(!WatchEndpoint.Allowed(new(System.Net.IPAddress.Parse(ip),50000)),"reject special address "+ip);
        Check(!WatchEndpoint.Allowed(new(System.Net.IPAddress.Parse("1.1.1.1"),443)),"reject reserved port");
        Check((await WatchWire.List(uri,series,ct)).Length==0,"sharing off");
        using var host=await WatchWire.Connect(uri,new("host",series,resource,7,Name:"米库"),ct);
        var id=Guid.Parse(await WatchWire.Read<string>(host,ct));
        await WatchWire.Send(host,new WatchTick(8000,true,["1.1.1.1:50000"]),ct);
        Check(await WatchWire.Read<WatchReceipt>(host,ct)==new WatchReceipt(0,null),"host receipt without spoofed peers");
        await Task.Delay(100,ct);
        using var other=await WatchWire.Connect(uri,new("host",series,resource,8,Name:"米库"),ct);
        await WatchWire.Read<string>(other,ct);
        await WatchWire.Send(other,new WatchTick(1234,false),ct);
        await Task.Delay(100,ct);
        Check((await List(series)).Length==2&&(await List(WatchWire.Series("other"))).Length==0,"same series only, two hosts");
        var names=await WatchWire.List(uri,series,ct);
        Check(names.All(r=>r.Name=="米库")&&names.Select(r=>WatchNames.Display(r,names)).Distinct().Count()==2,"duplicate names disambiguated");
        Check(!WatchNames.Valid("  ")&&!WatchNames.Valid("同步\\n")&&!WatchNames.Valid("一二三四五六七八九十零")&&
            !WatchNames.Valid("a\u202eb")&&WatchNames.Valid("小米 39🌙"),"nickname boundaries");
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
