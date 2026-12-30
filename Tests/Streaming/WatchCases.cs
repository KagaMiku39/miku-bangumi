using static StreamingTests;

static class WatchCases {
    sealed class Clock:TimeProvider {
        public long Millis;
        public override long TimestampFrequency=>1000;
        public override long GetTimestamp()=>Millis;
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
