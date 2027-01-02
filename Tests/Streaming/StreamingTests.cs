using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

static class StreamingTests {
    static int passed,failed;
    internal static void Check(bool ok,string name){
        if(ok){passed++;Console.WriteLine("ok "+name);}
        else{failed++;Console.WriteLine("FAIL "+name);}
    }
    internal static async Task<int> Main(string[] args){
        try{
            Pure();
            Targets();
            Labels();
            await WatchCases.Run();
            if(args.Length==2&&args[0]=="--watch-lab")await LabRunner.Watch(args[1]);
            if(args.Length==2&&args[0]=="--relay")await RelayCases.Run(new Uri(args[1]));
            if(args is ["--relay-players",var exe,var relay])await PlayerLab.Run(exe,new Uri(relay));
            if(args.Length==2&&args[0]=="--players")await PlayerLab.Run(args[1]);
            await HttpCases.Run();
            await CoordinatorCases.Run();
            if(args.Length==2&&args[0]=="--lab")await LabRunner.Run(args[1]);
        }catch(Exception ex){failed++;Console.WriteLine("FAIL harness "+ex);}
        Console.WriteLine($"Streaming tests: {passed} passed, {failed} failed");
        return failed==0?0:1;
    }

    static void Pure(){
        using var tmp=new Tmp();
        string folder=tmp.Folder("Show");
        // ---- Matroska: 8 MiB, 256 KiB pieces, 24 s duration => 4 MiB start window.
        byte[] mkv=Fixtures.Mkv(8<<20,256<<10,false);
        string name="video.mkv";
        File.WriteAllBytes(Path.Combine(folder,name),mkv);
        var t=new StreamTarget(new string('a',40),name,0,mkv.Length,256<<10,32);
        var view=new StreamView(tmp.Lib,folder,name);
        var r=StreamProbe.Evaluate(t,Fixtures.States(32,Enumerable.Range(0,16).ToArray()),view);
        Check(r.Supported&&r.Kind=="mkv"&&r.Playable&&r.Required==4<<20,"MKV plays only after a verified 4 MiB start window");
        r=StreamProbe.Evaluate(t,Fixtures.States(32,Enumerable.Range(0,15).ToArray()),view);
        Check(r.Supported&&!r.Playable,"MKV with 15 verified pieces stays waiting");
        r=StreamProbe.Evaluate(t,Fixtures.States(32),view);
        Check(r.Supported&&!r.Playable&&r.Prefix==0,"MKV preallocated file with no verified piece is not playable");
        r=StreamProbe.Evaluate(t,Fixtures.States(32,Enumerable.Range(16,16).ToArray()),view);
        Check(r.Supported&&!r.Playable,"MKV tail pieces alone are not playable");
        r=StreamProbe.Evaluate(t,Fixtures.States(32,Enumerable.Range(0,32).ToArray()),view);
        Check(r.Supported&&r.Playable&&r.Prefix==8<<20,"MKV complete file is playable");
        // A 'downloading' piece (state 1) is never treated as readable.
        var downloading=Fixtures.States(32,Enumerable.Range(0,16).ToArray());
        downloading[16]=1;
        r=StreamProbe.Evaluate(t,downloading,view);
        Check(r.Playable&&r.Prefix==4<<20,"MKV ignores a downloading piece beyond the verified prefix");
        var gapped=Fixtures.States(32,Enumerable.Range(0,16).ToArray());
        gapped[7]=1;
        r=StreamProbe.Evaluate(t,gapped,view);
        Check(!r.Playable&&r.Prefix==7*(256<<10),"a downloading piece breaks the verified prefix");

        // Bad magic / wrong doc type / no video track: unsupported, not merely "waiting".
        File.WriteAllBytes(Path.Combine(folder,"bad.mkv"),Fixtures.Pattern(8<<20));
        r=StreamProbe.Evaluate(new("a".PadRight(40,'a'),"bad.mkv",0,8<<20,256<<10,32),Fixtures.States(32,Enumerable.Range(0,32).ToArray()),new StreamView(tmp.Lib,folder,"bad.mkv"));
        Check(!r.Supported,"MKV with bad magic falls back to normal download");
        File.WriteAllBytes(Path.Combine(folder,"webm.webm"),Fixtures.Mkv(8<<20,256<<10,false,"webm"));
        r=StreamProbe.Evaluate(new("a".PadRight(40,'a'),"webm.webm",0,8<<20,256<<10,32),Fixtures.States(32,Enumerable.Range(0,32).ToArray()),new StreamView(tmp.Lib,folder,"webm.webm"));
        Check(r.Supported&&r.Playable,"WebM uses the same EBML probe");
        File.WriteAllBytes(Path.Combine(folder,"audio.mkv"),Fixtures.Mkv(8<<20,256<<10,false,"matroska",false));
        r=StreamProbe.Evaluate(new("a".PadRight(40,'a'),"audio.mkv",0,8<<20,256<<10,32),Fixtures.States(32,Enumerable.Range(0,32).ToArray()),new StreamView(tmp.Lib,folder,"audio.mkv"));
        Check(!r.Supported,"a Matroska without a video track falls back");

        // Cues at the end: SeekHead locates it; Cues does not block sequential start.
        byte[] cues=Fixtures.Mkv(8<<20,256<<10,true);
        File.WriteAllBytes(Path.Combine(folder,"cues.mkv"),cues);
        var ct=new StreamTarget("a".PadRight(40,'a'),"cues.mkv",0,cues.Length,256<<10,32);
        r=StreamProbe.Evaluate(ct,Fixtures.States(32,Enumerable.Range(0,16).ToArray()),new StreamView(tmp.Lib,folder,"cues.mkv"));
        Check(r.Playable&&r.IndexKnown&&!r.IndexReady,"MKV with tail Cues starts without the index and marks it pending");
        r=StreamProbe.Evaluate(ct,Fixtures.States(32,Enumerable.Range(0,16).Concat([31]).ToArray()),new StreamView(tmp.Lib,folder,"cues.mkv"));
        Check(r.Playable&&r.IndexKnown&&r.IndexReady,"MKV reports index ready once the tail Cues piece is verified");

        // ---- MP4: moov at front needs the following mdat window.
        byte[] mp4=Fixtures.Mp4(8<<20,256<<10,false);
        File.WriteAllBytes(Path.Combine(folder,"front.mp4"),mp4);
        var mt=new StreamTarget("a".PadRight(40,'a'),"front.mp4",0,mp4.Length,256<<10,32);
        r=StreamProbe.Evaluate(mt,Fixtures.States(32,Enumerable.Range(0,16).ToArray()),new StreamView(tmp.Lib,folder,"front.mp4"));
        Check(r.Supported&&!r.Playable&&r.IndexReady,"MP4 front moov without enough mdat window waits");
        r=StreamProbe.Evaluate(mt,Fixtures.States(32,Enumerable.Range(0,17).ToArray()),new StreamView(tmp.Lib,folder,"front.mp4"));
        Check(r.Playable&&r.IndexReady,"MP4 front moov becomes playable with moov and mdat window");
        // moov at the end after mdat: needs the tail piece, then can start with a short prefix only.
        byte[] tail=Fixtures.Mp4(8<<20,256<<10,true);
        File.WriteAllBytes(Path.Combine(folder,"tail.mp4"),tail);
        var tt=new StreamTarget("a".PadRight(40,'a'),"tail.mp4",0,tail.Length,256<<10,32);
        r=StreamProbe.Evaluate(tt,Fixtures.States(32,Enumerable.Range(0,17).ToArray()),new StreamView(tmp.Lib,folder,"tail.mp4"));
        Check(r.Supported&&!r.Playable,"MP4 tail moov waits until the index piece is verified");
        r=StreamProbe.Evaluate(tt,Fixtures.States(32,Enumerable.Range(0,17).Concat([31]).ToArray()),new StreamView(tmp.Lib,folder,"tail.mp4"));
        Check(r.Playable&&r.IndexKnown&&r.IndexReady,"MP4 tail moov plays from verified head plus verified tail index");
        // moov present and verified but the start window is split by a hole => wait.
        var hole=Fixtures.States(32,Enumerable.Range(0,8).Concat(Enumerable.Range(10,7)).Concat([31]).ToArray());
        r=StreamProbe.Evaluate(tt,hole,new StreamView(tmp.Lib,folder,"tail.mp4"));
        Check(!r.Playable&&r.Prefix==8*(256<<10),"MP4 does not read across an unverified gap");

        // ---- TS: sync bytes and contiguous prefix.
        byte[] ts=Fixtures.Ts(8<<20);
        File.WriteAllBytes(Path.Combine(folder,"video.ts"),ts);
        var st=new StreamTarget("a".PadRight(40,'a'),"video.ts",0,ts.Length,256<<10,32);
        r=StreamProbe.Evaluate(st,Fixtures.States(32,Enumerable.Range(0,16).ToArray()),new StreamView(tmp.Lib,folder,"video.ts"));
        Check(r.Supported&&r.Playable,"TS plays with sync header and 4 MiB prefix");
        r=StreamProbe.Evaluate(st,Fixtures.States(32,Enumerable.Range(0,15).ToArray()),new StreamView(tmp.Lib,folder,"video.ts"));
        Check(r.Supported&&!r.Playable,"TS waits below its start window");
        File.WriteAllBytes(Path.Combine(folder,"fake.ts"),Fixtures.Pattern(8<<20));
        r=StreamProbe.Evaluate(new("a".PadRight(40,'a'),"fake.ts",0,8<<20,256<<10,32),Fixtures.States(32,Enumerable.Range(0,32).ToArray()),new StreamView(tmp.Lib,folder,"fake.ts"));
        Check(!r.Supported,"TS with a bad sync byte falls back");

        // Unknown extension is unsupported.
        File.WriteAllBytes(Path.Combine(folder,"video.avi"),Fixtures.Pattern(1<<20));
        r=StreamProbe.Evaluate(new("a".PadRight(40,'a'),"video.avi",0,1<<20,256<<10,4),Fixtures.States(4,0,1,2,3),new StreamView(tmp.Lib,folder,"video.avi"));
        Check(!r.Supported,"unknown containers fall back to normal download");

        // Multi-file torrent: file offset maps piece ranges; preceding file pieces are respected.
        // file B starts at 1 MiB + 100 KiB inside a 256 KiB-piece torrent.
        long off=(1<<20)+(100<<10);
        var multi=new StreamTarget("a".PadRight(40,'a'),"B.mkv",off,4<<20,256<<10,24);
        int firstPiece=(int)(off/(256<<10));
        var ms=new int[24];
        for(int i=firstPiece;i<firstPiece+17;i++)ms[i]=2;
        Check(StreamProbe.VerifiedPrefix(multi,ms)==4<<20,"multi-file prefix maps from the file offset to verified pieces");
        Check(StreamProbe.RangeComplete(multi,ms,0,1000)&&!StreamProbe.RangeComplete(multi,ms,4<<20,1),"multi-file range checks the torrent pieces covering the file range");
        ms[firstPiece]=1;
        Check(StreamProbe.VerifiedPrefix(multi,ms)==0,"an incomplete piece overlapping the file start yields no prefix");
        Check(StreamProbe.RangeComplete(multi,Fixtures.States(24,firstPiece),0,1),"a complete shared piece can cover the file start");
    }

    static void Targets(){
        // 4 files of 64 KiB; only "b.mkv" (second) is the selected video, offset 64 KiB.
        var props=new TorrentProperties(65536,4*65536,4);
        var files=new[]{
            new TorrentFile(0,"a.txt",65536,1,1),
            new TorrentFile(1,"show/b.mkv",65536,0,1),
            new TorrentFile(2,"c.mkv",65536,0,0),
            new TorrentFile(3,"d.srt",65536,1,1)};
        var t=StreamProbe.BuildTarget("A".PadRight(40,'A'),props,files,out string error);
        Check(t!=null&&t.Name=="show/b.mkv"&&t.FileOffset==65536&&t.FileSize==65536&&t.PieceSize==65536&&t.PieceCount==4&&t.Hash=="a".PadRight(40,'a'),
            "target picks the largest selected video at its torrent offset");
        var props2=new TorrentProperties(65536,5*65536,5);
        Check(StreamProbe.BuildTarget("a".PadRight(40,'a'),props2,files,out error)==null&&error.Contains("不一致"),"file size sum mismatch is rejected");
        var gap=new[]{new TorrentFile(0,"a.mkv",65536,0,1),new TorrentFile(2,"b.mkv",65536,0,1)};
        Check(StreamProbe.BuildTarget("a".PadRight(40,'a'),new TorrentProperties(65536,2*65536,2),gap,out error)==null,"non-contiguous file indexes are rejected");
        var noVideo=new[]{new TorrentFile(0,"a.srt",65536,0,1),new TorrentFile(1,"b.nfo",65536,0,1)};
        Check(StreamProbe.BuildTarget("a".PadRight(40,'a'),new TorrentProperties(65536,2*65536,2),noVideo,out error)==null,"a torrent without a selected video is rejected");
        var unselected=new[]{new TorrentFile(0,"big.mkv",131072,0,0),new TorrentFile(1,"small.mkv",65536,0,1)};
        var pick=StreamProbe.BuildTarget("a".PadRight(40,'a'),new TorrentProperties(65536,3*65536,3),unselected,out error);
        Check(pick!=null&&pick.Name=="small.mkv"&&pick.FileOffset==131072,"unselected larger video is ignored");
        var escaping=new[]{new TorrentFile(0,"../evil.mkv",65536,0,1)};
        Check(StreamProbe.BuildTarget("a".PadRight(40,'a'),new TorrentProperties(65536,65536,1),escaping,out error)==null,"escaping relative paths are rejected");
        Check(StreamProbe.BuildTarget("a".PadRight(40,'a'),new TorrentProperties(0,65536,1),files,out error)==null,"zero piece size is rejected");
        Check(StreamProbe.BuildTarget("a".PadRight(40,'a'),new TorrentProperties(65536,4*65536,3),files,out error)==null,"piece count mismatch is rejected");

        Check(StreamFiles.SafeRelative("show/01.mkv",out var n1)&&n1=="show/01.mkv","safe relative video name");
        Check(!StreamFiles.SafeRelative("../x.mkv",out _)&&!StreamFiles.SafeRelative("a/../x.mkv",out _)&&!StreamFiles.SafeRelative("C:/x.mkv",out _)&&!StreamFiles.SafeRelative("/x.mkv",out _)&&!StreamFiles.SafeRelative("a//b.mkv",out _),"unsafe relative names are rejected");
    }

    static void Labels(){
        Check(StreamProbe.Label(false,true,0,"downloading")=="可播放","ready task is 可播放");
        Check(StreamProbe.Label(false,true,1,"downloading")=="正在缓冲","a waiting request while downloading is 正在缓冲");
        Check(StreamProbe.Label(false,false,0,"downloading")=="正在缓冲","an armed active task is 正在缓冲");
        Check(StreamProbe.Label(false,false,0,"forcedDL")=="正在缓冲","forcedDL counts as buffering");
        Check(StreamProbe.Label(false,false,0,"stoppedDL")=="等待数据","paused task is 等待数据");
        Check(StreamProbe.Label(false,true,1,"stoppedDL")=="等待数据","a waiting request on a paused task is 等待数据");
        Check(StreamProbe.Label(false,false,0,"queuedDL")=="等待数据","queued task is 等待数据");
        Check(StreamProbe.Label(false,false,0,"stalledDL")=="等待数据","stalled task is 等待数据");
        Check(StreamProbe.Label(false,false,0,"metaDL")=="等待数据","metadata wait is 等待数据");
        Check(StreamProbe.Label(true,true,0,"downloading")=="已完成","progress 100% is 已完成");
        Check(StreamProbe.Label(true,false,3,"stoppedDL")=="已完成","completion wins over stale waiting state");
        Check(StreamProbe.Window(300L<<20,1440)==4L<<20&&Math.Abs(StreamProbe.Window(1400L<<20,1440)-10194488)<2,"start window follows estimated bitrate and bounds");
        Check(StreamProbe.Window(4L<<20,0)==2L<<20,"small file window does not require the whole file");
    }
}

sealed class Tmp : IDisposable {
    internal readonly string Root,Lib;
    internal Tmp(){
        Root=Path.Combine(Path.GetTempPath(),"Miku-Stream-"+Guid.NewGuid().ToString("N"));
        Lib=Path.Combine(Root,"Anime");
        Directory.CreateDirectory(Lib);
    }
    internal string Folder(string show="Show"){
        string f=Path.Combine(Lib,show);Directory.CreateDirectory(f);return f;
    }
    public void Dispose(){
        try{Directory.Delete(Root,true);}catch{}
    }
}
