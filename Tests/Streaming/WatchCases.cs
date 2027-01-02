using static StreamingTests;

static class WatchCases {
    sealed class Clock:TimeProvider {
        public long Millis;
        public override long TimestampFrequency=>1000;
        public override long GetTimestamp()=>Millis;
    }
    internal static async Task Network(){
        var media=new StreamTarget(new string('c',40),"local.mkv",0,2048,256,8);
        var pair=new WatchPair(media,TimeProvider.System);
        await using var server=new WatchListener(new(System.Net.IPAddress.Loopback,0),pair,43210);
        var guest=Guid.NewGuid();
        var endpoint=new TaskCompletionSource<System.Net.IPEndPoint>(TaskCreationOptions.RunContinuationsAsynchronously);
        server.Peer+=remote=>endpoint.TrySetResult(remote);
        using var deadline=new CancellationTokenSource(15000);
        var ct=deadline.Token;
        async Task<bool> Refused(string code,StreamTarget resource){
            try{
                using var other=await WatchClient.Connect(server.Endpoint,code,Guid.NewGuid(),resource,43211,ct);
                return false;
            }catch(Exception e) when(e is InvalidDataException or System.Security.Authentication.AuthenticationException){return true;}
        }
        byte[] wrong=Convert.FromBase64String(server.Code);
        wrong[47]^=1;
        Check(await Refused(Convert.ToBase64String(wrong),media),"watch TLS wrong secret");
        wrong[0]^=1;
        Check(await Refused(Convert.ToBase64String(wrong),media),"watch TLS wrong certificate");
        Check(await Refused(server.Code,media with{FileOffset=2048})&&!endpoint.Task.IsCompleted,"watch TLS wrong resource");
        using(var client=await WatchClient.Connect(server.Endpoint,server.Code,guest,media,43211,ct)){
            Check(await Refused(server.Code,media),"watch TLS third client denied");
            await client.Send(new(1,WatchAction.Ready),ct);
            var peer=await endpoint.Task.WaitAsync(ct);
            Check(peer.Port==43211&&peer.Address.Equals(server.Endpoint.Address)&&client.Peer?.Port==43210,"watch TLS observed peer addresses");
            pair.Host(new(1,WatchAction.Seek,12000));
            Check((await client.Send(new(2,WatchAction.Poll),ct)).PositionMs==12000,"watch TLS host seek");
            Check((await client.Send(new(3,WatchAction.Play),ct)).Playing&&pair.State.Playing,"watch TLS guest play");
        }
        while(pair.State.Connected)await Task.Delay(10,ct);
        Check(!pair.State.Playing&&await Refused(server.Code,media),"watch TLS disconnect reserves seat");
        using var back=await WatchClient.Connect(server.Endpoint,server.Code,guest,media,43211,ct);
        Check(!(await back.Send(new(1,WatchAction.Ready),ct)).Playing,"watch TLS reconnect paused");
        Check((await back.Send(new(2,WatchAction.Leave),ct)).Closed&&pair.State.Closed,"watch TLS leave");
    }
    internal static void Run(){
        var target=new StreamTarget(new string('a',40),"private/show.mkv",0,1024,256,4);
        string id=WatchResource.Id(target);
        Check(id==WatchResource.Id(target with{Name="other.mkv",Hash=target.Hash.ToUpperInvariant()}),"watch independent local names");
        var time=new Clock();
        var pair=new WatchPair(target,time);
        var guest=Guid.NewGuid();
        Check(pair.Join(guest,WatchResource.Id(target with{FileOffset=1024}))==Guid.Empty,"watch wrong episode");
        var first=pair.Join(guest,id);
        Check(first!=Guid.Empty&&pair.Join(Guid.NewGuid(),id)==Guid.Empty,"watch only two clients");
        Check(!pair.Host(new(1,WatchAction.Play)).Playing,"watch wait for guest");
        pair.Guest(first,new(1,WatchAction.Ready));
        time.Millis+=500;
        pair.Guest(first,new(2,WatchAction.Buffer));
        time.Millis+=2000;
        Check(pair.State.PositionMs==500&&!pair.State.Playing,"watch slow guest freezes clock");
        pair.Host(new(2,WatchAction.Pause));
        Check(!pair.Guest(first,new(3,WatchAction.Ready)).Playing,"watch pause survives buffering");
        pair.Guest(first,new(4,WatchAction.Seek,3000));
        pair.Guest(first,new(5,WatchAction.Play));
        time.Millis+=200;
        pair.Disconnect(first);
        Check(pair.State.PositionMs==3200&&!pair.State.Playing&&pair.Join(Guid.NewGuid(),id)==Guid.Empty,"watch reconnect reserved");
        var next=pair.Join(guest,id);
        pair.Disconnect(first);
        bool stale=false,duplicate=false;
        try{pair.Guest(first,new(6,WatchAction.Play));}catch(InvalidOperationException){stale=true;}
        pair.Guest(next,new(1,WatchAction.Ready));
        try{pair.Guest(next,new(1,WatchAction.Play));}catch(InvalidDataException){duplicate=true;}
        Check(stale&&duplicate&&pair.State.Connected&&!pair.State.Playing,"watch stale and duplicate rejected");
        Check(pair.Host(new(3,WatchAction.Leave)).Closed&&pair.Join(guest,id)==Guid.Empty,"watch host exit");
    }
}
