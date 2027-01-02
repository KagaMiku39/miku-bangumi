using System.Net;
using static StreamingTests;
static class PlayerLab {
    internal static async Task Run(string exe,Uri? relay=null){
        using var tmp=new Tmp();
        var video=Path.Combine(tmp.Folder("多人"),"sample.y4m");
        using(var file=File.Create(video)){
            file.Write("YUV4MPEG2 W160 H90 F25:1 Ip A1:1 C420jpeg\n"u8);
            byte[] frame=new byte[160*90*3/2];
            for(int i=0;i<750;i++){
                file.Write("FRAME\n"u8);
                Array.Fill(frame,(byte)(i%200+20));
                file.Write(frame);
            }
        }
        foreach(int size in new[]{5,10}){
            if(relay==null)await Play(exe,video,size);
            else await PlayRelay(exe,video,size,relay);
        }
    }
    static async Task PlayRelay(string exe,string video,int size,Uri relay){
        using var limit=new CancellationTokenSource(30000);
        var ct=limit.Token;
        var series=WatchWire.Series(Guid.NewGuid().ToString());
        string resource=WatchResource.Id(new(new string('b',40),"sample.y4m",0,new FileInfo(video).Length,262144,62));
        using var main=new WatchPlayer(exe,video,0);
        using var host=await WatchWire.Connect(relay,new("host",series,resource,1,Name:"星空"),ct);
        var room=Guid.Parse(await WatchWire.Read<string>(host,ct));
        var publish=Task.Run(async()=>{
            while(true){
                await WatchWire.Send(host,new WatchTick(Math.Max(0,main.Position),main.State==3),ct);
                await WatchWire.Read<WatchReceipt>(host,ct);
                await Task.Delay(180,ct);
            }
        });
        List<WatchPlayer> players=[];
        List<Task> loops=[publish];
        async Task Follow(WatchPlayer p){
            using var guest=await WatchWire.Connect(relay,new("guest",series,resource,1,room),ct);
            while(true){
                var tick=await WatchWire.Read<WatchTick>(guest,ct);
                p.Follow(new(0,tick.Position,tick.Playing,true,false));
            }
        }
        async Task Measure(string label){
            await Task.Delay(2200,ct);
            long pos=main.Position;
            var errors=players.Select(p=>Math.Abs(p.Position-pos)).ToArray();
            Console.WriteLine($"Relay VLC {size} {label} {pos} ms, delta {string.Join(',',errors)}");
            Check(loops.All(t=>!t.IsCompleted)&&pos>0&&main.State is 3 or 4&&players.All(p=>p.State==main.State)&&errors.Max()<=750,label);
        }
        try{
            while(main.State!=3||main.Position<400)await Task.Delay(50,ct);
            Check(main.Position>0,"clock advances from zero without initial seek");
            for(int i=1;i<size;i++){
                var p=new WatchPlayer(exe,video,0);
                players.Add(p);loops.Add(Follow(p));
            }
            await Measure("join");
            Check((await WatchWire.List(relay,series,ct)).Single().Guests==size-1,"all seats reported");
            main.Pause(true);await Measure("pause");
            main.Seek(15000);await Measure("seek");
            Check(Math.Abs(main.Position-15000)<500,"paused seek applied");
            main.Pause(false);await Measure("resume");
            Check(main.Position>16000,"clock advances again");
        }finally{
            limit.Cancel();
            try{await Task.WhenAll(loops);}catch(OperationCanceledException){}
            finally{foreach(var p in players)p.Dispose();}
        }
    }
    static async Task Play(string exe,string video,int size){
        var media=new StreamTarget(new string('b',40),"sample.y4m",0,new FileInfo(video).Length,262144,62);
        var room=new WatchRoom(media);
        using var main=new WatchPlayer(exe,video,0);
        await using var server=new WatchListener(new(IPAddress.Loopback,0),room,0);
        using var limit=new CancellationTokenSource(30000);
        var token=limit.Token;
        List<(WatchClient Channel,WatchPlayer Player)> followers=[];
        long seq=0;
        async Task Measure(string label,int duration){
            var timer=System.Diagnostics.Stopwatch.StartNew();
            do{
                room.Publish(Math.Max(0,main.Position),main.State==3);
                seq++;
                await Task.WhenAll(followers.Select(async f=>f.Player.Follow(await f.Channel.Send(new(seq,WatchAction.Poll),token))));
                await Task.Delay(100,token);
            }while(timer.ElapsedMilliseconds<duration);
            var errors=followers.Select(f=>Math.Abs(f.Player.Position-main.Position)).ToArray();
            Console.WriteLine($"VLC {size} {label}: state {main.State} at {main.Position}/{main.Length} delta ms {string.Join(',',errors)}");
            Check(main.Position>0&&main.State is 3 or 4&&followers.All(f=>f.Player.State==main.State)&&errors.Max()<=750,label);
        }
        try{
            while(main.State!=3)await Task.Delay(50,token);
            main.Seek(3000);
            while(main.Position<3800)await Task.Delay(50,token);
            long before=main.Position;
            room.Publish(Math.Max(0,main.Position),true);
            for(int i=1;i<size;i++)followers.Add((await WatchClient.Connect(server.Endpoint,server.Code,Guid.NewGuid(),media,0,token),new WatchPlayer(exe,video,0)));
            await Measure("join",2500);
            Check(main.Position>before+1200,"host clock advances after joining");
            main.Pause(true);
            await Measure("pause",1500);
            Check(main.State==4,"paused");
            main.Seek(15000);
            await Measure("jump",1500);
            Check(Math.Abs(main.Position-15000)<500,"seek applied");
            main.Pause(false);
            await Measure("resume",2000);
            Check(main.Position>16000,"advanced");
        }finally{foreach(var f in followers){f.Channel.Dispose();f.Player.Dispose();}}
    }
}
