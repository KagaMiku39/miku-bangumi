using System.Net;
using static StreamingTests;

static class WatchCases {
    internal static async Task Run(){
        foreach(int count in new[]{5,10})await Group(count);
    }
    static async Task Group(int count){
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct=limit.Token;
        var target=new StreamTarget(new string('a',40),"local.mkv",0,8388608,262144,32);
        var room=new WatchRoom(target);
        room.Publish(61234,true);
        await using var host=new WatchListener(new(IPAddress.Loopback,0),room,0);
        Task<WatchClient> Join(Guid id,StreamTarget media)=>WatchClient.Connect(host.Endpoint,host.Code,id,media,0,ct);
        async Task Rejected(StreamTarget media,string label){
            try{using var extra=await Join(Guid.NewGuid(),media);Check(false,label);}
            catch(InvalidDataException){Check(true,label);}
        }
        await Rejected(target with{FileOffset=100},"wrong file ignored");
        var ids=Enumerable.Range(1,count-1).Select(_=>Guid.NewGuid()).ToArray();
        var guests=await Task.WhenAll(ids.Select(id=>Join(id,target)));
        try{
            async Task CheckAll(long seq,long ms,bool playing,string label,bool closed=false){
                var states=await Task.WhenAll(guests.Select(c=>c.Send(new(seq,WatchAction.Poll),ct)));
                Check(states.All(s=>s.Playing==playing&&s.PositionMs==ms&&s.Closed==closed&&s.Connected!=closed),$"{count} people {label}");
            }
            Check(room.Guests==count-1,$"{count} people simultaneous TLS joins");
            if(count==10)await Rejected(target,"eleventh rejected");
            await CheckAll(1,61234,true,"initial");
            room.Publish(82500,false);
            await CheckAll(2,82500,false,"pause");
            room.Publish(12500,true);
            await CheckAll(3,12500,true,"seek");
            try{await guests[0].Send(new(4,WatchAction.Poll,888),ct);Check(false,"remote seek");}
            catch(IOException){Check(true,"remote seek rejected");}
            guests[0].Dispose();
            guests[0]=await Join(ids[0],target);
            await CheckAll(5,12500,true,"rejoin");
            var left=await guests[0].Send(new(6,WatchAction.Leave),ct);
            Check(!left.Connected&&!left.Closed&&room.Guests==count-2,"individual exit");
            guests[0].Dispose();
            guests[0]=await Join(Guid.NewGuid(),target);
            room.Publish(33333,true);
            await Task.WhenAll(guests.Skip(1).Select(c=>c.Send(new(7,WatchAction.Poll),ct)));
            await CheckAll(8,33333,true,"slow client catches up");
            room.Close();
            await CheckAll(9,33333,false,"host ends",true);
            await Rejected(target,"expired session");
        }finally{foreach(var guest in guests)guest.Dispose();}
    }
}
