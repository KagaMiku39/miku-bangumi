using System.Net;
using static StreamingTests;
static class PlayerLab {
    internal static async Task Run(string exe){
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
        foreach(int size in new[]{5,10})await Play(exe,video,size);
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
