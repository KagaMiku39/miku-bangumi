using System.Diagnostics;
using System.Buffers.Binary;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using static StreamingTests;

// Coordinator cases: a fake qB Web API plus real loopback HTTP, real temp
// files and real processes; no qB process, no network and no user data.
sealed class FakeQb : HttpMessageHandler {
    internal string Hash=new string('d',40);
    internal string Folder="";
    internal string Name="video.mkv";
    internal int PieceSize=256<<10;
    internal long FileSize=8<<20;
    internal int Pieces=32;
    internal int[] States=Fixtures.States(32);
    internal string State="downloading";
    internal double Progress;
    internal bool Seq,First,Present=true;
    internal int ToggleSeq,ToggleFirst,Adds,Starts,Stops;
    internal readonly List<string> Calls=new();
    internal Transfer Row()=>new(Hash,"测试",State,Progress,0,Path.Combine(Folder,Name),Folder,(long)PieceSize*Pieces,
        seq_dl:Seq,f_l_piece_prio:First);
    static HttpResponseMessage Text(string s)=>new(HttpStatusCode.OK){Content=new StringContent(s,Encoding.UTF8,"text/plain")};
    static HttpResponseMessage Json(string s)=>new(HttpStatusCode.OK){Content=new StringContent(s,Encoding.UTF8,"application/json")};
    static HttpResponseMessage Fail(HttpStatusCode code)=>new(code){Content=new StringContent("err",Encoding.UTF8,"text/plain")};
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
        string path=request.RequestUri!.AbsolutePath;
        lock(Calls)Calls.Add(request.Method.Method+" "+path+request.RequestUri.Query);
        if(path=="/app/version")return Text("5.3.1");
        if(path=="/auth/login")return Text("Ok.");
        if(path=="/torrents/info")return Json(Present?JsonSerializer.Serialize(new[]{Row()}):"[]");
        if(path=="/torrents/files")return Present?Json(JsonSerializer.Serialize(new[]{new TorrentFile(0,Name,PieceSize*Pieces,Progress,1)})):Fail(HttpStatusCode.NotFound);
        if(path=="/torrents/properties")return Present?Json(JsonSerializer.Serialize(new TorrentProperties(PieceSize,FileSize,Pieces))):Fail(HttpStatusCode.NotFound);
        if(path=="/torrents/pieceStates")return Present?Json(JsonSerializer.Serialize(States)):Fail(HttpStatusCode.NotFound);
        if(path is "/torrents/toggleSequentialDownload" or "/torrents/toggleFirstLastPiecePrio"){
            await request.Content!.ReadAsStringAsync(ct);
            lock(this){
                if(path.EndsWith("toggleSequentialDownload",StringComparison.Ordinal)){Seq=!Seq;ToggleSeq++;}
                else{First=!First;ToggleFirst++;}
            }
            return Text("Ok.");
        }
        if(path=="/torrents/add"){Adds++;return Text("Fails.");}
        if(path=="/torrents/start"){Starts++;return Text("Ok.");}
        if(path=="/torrents/stop"){Stops++;return Text("Ok.");}
        if(path=="/transfer/info")return Json("""{"dl_rate_limit":0,"connection_status":"connected"}""");
        throw new InvalidOperationException("unexpected fake qB request "+path);
    }
}

sealed class Scenario : IDisposable {
    internal readonly Tmp Tmp=new();
    internal readonly FakeQb Qb=new();
    internal readonly List<string> Launches=new(),Subs=new(),Notes=new();
    internal readonly HttpClient Http;
    internal readonly StreamCoordinator Coordinator;
    internal readonly string Folder,Hash;
    internal readonly byte[] Data;
    internal Scenario(int complete=4,string state="downloading",bool seq=false,bool first=false,bool goodHeader=true,Func<string,string[],Process?>? launch=null,string? file=null,byte[]? bytes=null){
        Folder=Tmp.Folder("Show");
        Data=bytes??(goodHeader?Fixtures.Mkv(8<<20,256<<10,false):Fixtures.Pattern(8<<20));
        Qb.Name=file??"video.mkv";
        File.WriteAllBytes(Path.Combine(Folder,Qb.Name+".!qB"),Data);
        Qb.Folder=Folder;Qb.State=state;Qb.Seq=seq;Qb.First=first;
        Qb.States=Fixtures.States(32,Enumerable.Range(0,complete).ToArray());
        Hash=Qb.Hash;
        Http=new HttpClient(Qb){BaseAddress=new Uri("http://fake.invalid/")};
        var dl=new Downloader(Http,()=>true,()=>throw new InvalidOperationException(),()=>"secret",_=>Task.CompletedTask,2,TimeSpan.Zero);
        Coordinator=new StreamCoordinator(dl,()=>Tmp.Lib,(url,subs)=>{
            Launches.Add(url);lock(Subs)Subs.AddRange(subs);
            if(launch!=null)return launch(url,subs);
            return null;
        },m=>{lock(Notes)Notes.Add(m);});
    }
    internal Dictionary<string,Transfer> Rows()=>new(){[Hash]=Qb.Row()};
    internal bool NoteContains(string text){lock(Notes)return Notes.Any(n=>n.Contains(text));}
    public void Dispose(){Coordinator.Dispose();Http.Dispose();Tmp.Dispose();}
}

static class CoordinatorCases {
    static readonly HttpClient Http=new(new HttpClientHandler{UseProxy=false}){Timeout=TimeSpan.FromSeconds(20)};
    static async Task<(HttpStatusCode Status,string? Range,byte[] Body)> Read(string url,string? range=null){
        var req=new HttpRequestMessage(HttpMethod.Get,url);
        if(range!=null)req.Headers.TryAddWithoutValidation("Range",range);
        using var r=await Http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead);
        return (r.StatusCode,r.Content.Headers.ContentRange?.ToString(),await r.Content.ReadAsByteArrayAsync());
    }
    static bool Loopback(string url)=>Uri.TryCreate(url,UriKind.Absolute,out var u)&&u.Scheme=="http"&&u.Host=="127.0.0.1"&&u.Port is >0 and <65536;

    internal static async Task Run(){
        using(var sc=new Scenario(16)){
            object lease=new();
            var start=await sc.Coordinator.Begin(sc.Hash,sc.Folder,watchOwner:lease);
            await sc.Coordinator.TickAsync(sc.Rows());
            Check(start.Started&&sc.Coordinator.WatchSession(sc.Hash,lease) is {Playable:true}&&sc.Launches.Count==0,"embedded player owns verified stream");
            Check(!(await sc.Coordinator.Begin(sc.Hash,sc.Folder)).Started,"no competing external playback");
            Check(!await sc.Coordinator.Leave(sc.Hash,watchOwner:new object())&&sc.Coordinator.Has(sc.Hash),"stale exit keeps current playback");
            Check(await sc.Coordinator.Leave(sc.Hash,watchOwner:lease)&&!sc.Qb.Seq&&!sc.Qb.First&&sc.Qb.Stops==0,"watch exit restores only its own flags");
        }
        // ---- enter: flags read, toggled once, read back; waiting for data; auto-launch when ready.
        using(var sc=new Scenario()){
            File.WriteAllText(Path.Combine(sc.Folder,"video.chs.ass"),"[Script Info]\n");
            File.WriteAllText(Path.Combine(sc.Folder,"video.en.srt"),"reference only");
            var start=await sc.Coordinator.Begin(sc.Hash,sc.Folder);
            Check(start.Started&&sc.Qb.Seq&&sc.Qb.First&&sc.Qb.ToggleSeq==1&&sc.Qb.ToggleFirst==1,"entering streaming enables sequential and first/last piece priority once");
            Check(sc.Coordinator.Label(sc.Hash)=="正在缓冲"&&sc.Launches.Count==0,"armed task with only a verified prefix shows 正在缓冲 and does not launch yet");
            Check(sc.Qb.Adds==0&&sc.Qb.Starts==0&&sc.Qb.Stops==0,"entering streaming never adds, starts or stops a torrent");
            sc.Qb.States=Fixtures.States(32,Enumerable.Range(0,16).ToArray());
            await sc.Coordinator.TickAsync(sc.Rows());
            Check(sc.Launches.Count==1&&Loopback(sc.Launches[0])&&sc.Launches[0].EndsWith("/video.mkv")&&sc.Launches[0].Contains(sc.Hash),"playable task auto-launches the loopback URL with the video extension");
            Check(sc.Subs.Count==1&&sc.Subs[0].EndsWith("video.chs.ass"),"existing same-stem subtitle is attached; en reference and missing files are not");
            Check(sc.Coordinator.Label(sc.Hash)=="可播放","launched task with verified head reports 可播放");
            var session=sc.Coordinator.SessionForTest(sc.Hash)!;
            Check(session.Playable&&session.Prefix==4<<20,"session exposes the verified 4 MiB prefix");
            var again=await sc.Coordinator.Begin(sc.Hash,sc.Folder);
            Check(again.Started&&sc.Launches.Count==1&&sc.Qb.ToggleSeq==1&&sc.Qb.ToggleFirst==1,"re-pressing play reuses the current session and does not toggle again");
            var first=await Read(sc.Launches[0],"bytes=0-1023");
            Check(first.Status==HttpStatusCode.PartialContent&&first.Body.SequenceEqual(sc.Data.AsSpan(0,1024).ToArray()),"playback URL serves the verified start bytes");
            // seek to a not-yet-downloaded piece: wait, then continue without any restart.
            var seek=Read(sc.Launches[0],"bytes="+(20*256*1024+10)+"-"+(20*256*1024+109));
            await Task.Delay(350);
            Check(!seek.IsCompleted&&session.Waiting>=1,"seeking to an unverified piece waits");
            Check(sc.Coordinator.Label(sc.Hash)=="正在缓冲","a waiting seek on an active download reports 正在缓冲");
            sc.Qb.State="stoppedDL";
            await Task.Delay(250);
            Check(sc.Coordinator.Label(sc.Hash)=="等待数据"&&sc.Qb.Starts==0,"a paused task shows 等待数据 and is never resumed by streaming");
            sc.Qb.State="downloading";
            sc.Qb.States[20]=2;
            var got=await seek.WaitAsync(TimeSpan.FromSeconds(8));
            Check(got.Status==HttpStatusCode.PartialContent&&got.Range=="bytes "+(20*256*1024+10)+"-"+(20*256*1024+109)+"/8388608"&&got.Body.SequenceEqual(sc.Data.AsSpan(20*256*1024+10,100).ToArray()),"the pending seek completes once that piece is verified");
            // complete: qB renames and the player still reads; flags are restored once.
            File.Move(Path.Combine(sc.Folder,"video.mkv.!qB"),Path.Combine(sc.Folder,"video.mkv"));
            sc.Qb.Progress=1;sc.Qb.State="uploading";
            await sc.Coordinator.TickAsync(sc.Rows());
            Check(sc.Coordinator.Label(sc.Hash)=="已完成","progress 100% reports 已完成");
            Check(!sc.Qb.Seq&&!sc.Qb.First&&sc.Qb.ToggleSeq==2&&sc.Qb.ToggleFirst==2,"completion restores the flags changed by this session");
            Check(sc.NoteContains("已恢复本次修改的下载策略"),"completion notes the restored policy");
            var after=await Read(sc.Launches[0],"bytes=100-199");
            Check(after.Body.SequenceEqual(sc.Data.AsSpan(100,100).ToArray()),"the player URL keeps working on the final renamed file after completion");
            Check(sc.Qb.Starts==0&&sc.Qb.Stops==0&&sc.Qb.Adds==0,"no start/stop/add occurred across pause, seek, completion");
            await sc.Coordinator.Leave(sc.Hash);
            Check(!sc.Coordinator.Has(sc.Hash)&&!sc.Coordinator.Any,"explicit leave closes the session");
        }

        // ---- explicit leave restores only our change that the user has not changed again.
        using(var sc=new Scenario(complete:4)){
            var start=await sc.Coordinator.Begin(sc.Hash,sc.Folder);
            Check(start.Started&&sc.Qb.Seq&&sc.Qb.First&&sc.Qb.ToggleSeq==1&&sc.Qb.ToggleFirst==1,"second scenario enters streaming");
            sc.Qb.Seq=false; // user turned sequential download off in qB meanwhile
            sc.Qb.States=Fixtures.States(32,Enumerable.Range(0,16).ToArray());
            await sc.Coordinator.TickAsync(sc.Rows());
            await sc.Coordinator.Leave(sc.Hash,"已退出边看");
            Check(!sc.Qb.Seq&&!sc.Qb.First,"leave keeps the user's change and restores our untouched change");
            Check(sc.Qb.ToggleSeq==1&&sc.Qb.ToggleFirst==2,"leave does not toggle the user-changed flag");
            Check(sc.NoteContains("已退出边看"),"leave reports exit");
        }

        // ---- toggling off and back on between polls is still treated as a user change.
        using(var sc=new Scenario(complete:4)){
            var start=await sc.Coordinator.Begin(sc.Hash,sc.Folder);
            Check(start.Started&&sc.Qb.Seq&&sc.Qb.First,"third scenario enters streaming");
            sc.Qb.Seq=false;await sc.Coordinator.TickAsync(sc.Rows()); // the user turns sequential off
            sc.Qb.Seq=true;await sc.Coordinator.TickAsync(sc.Rows());  // ...and back on before exit
            await sc.Coordinator.Leave(sc.Hash);
            Check(sc.Qb.Seq&&!sc.Qb.First&&sc.Qb.ToggleSeq==1&&sc.Qb.ToggleFirst==2,
                "an observed user toggle is respected even if it ends at our value; only the untouched flag is restored");
        }

        // ---- originally-enabled flags are never changed or restored.
        using(var sc=new Scenario(complete:16,seq:true,first:false)){
            var start=await sc.Coordinator.Begin(sc.Hash,sc.Folder);
            Check(start.Started&&sc.Qb.Seq&&sc.Qb.First&&sc.Qb.ToggleSeq==0&&sc.Qb.ToggleFirst==1,"already-enabled sequential is left untouched");
            Check(sc.Launches.Count==1,"a ready task launches immediately on entry");
            await sc.Coordinator.Leave(sc.Hash);
            Check(sc.Qb.Seq&&!sc.Qb.First&&sc.Qb.ToggleSeq==0&&sc.Qb.ToggleFirst==2,"only the flag changed by this session is restored");
        }

        // ---- queued/paused tasks wait without being started; move inside the library is followed.
        using(var sc=new Scenario(complete:4,state:"queuedDL")){
            var start=await sc.Coordinator.Begin(sc.Hash,sc.Folder);
            Check(start.Started&&sc.Coordinator.Label(sc.Hash)=="等待数据"&&sc.Qb.Starts==0,"a queued task arms in 等待数据 without being started");
            sc.Qb.State="downloading";
            sc.Qb.States=Fixtures.States(32,Enumerable.Range(0,16).ToArray());
            await sc.Coordinator.TickAsync(sc.Rows());
            Check(sc.Launches.Count==1&&sc.Qb.Starts==0,"resuming the queue by the user lets the same session launch without a start call");
            string moved=sc.Tmp.Folder("Moved");
            File.Move(Path.Combine(sc.Folder,"video.mkv.!qB"),Path.Combine(moved,"video.mkv.!qB"));
            sc.Qb.Folder=moved;
            await sc.Coordinator.TickAsync(sc.Rows());
            var session=sc.Coordinator.SessionForTest(sc.Hash)!;
            Check(session.Folder==moved,"a qB folder change inside the library is followed");
            var read=await Read(sc.Launches[0],"bytes=0-99");
            Check(read.Status==HttpStatusCode.PartialContent&&read.Body.SequenceEqual(sc.Data.AsSpan(0,100).ToArray()),"playback continues from the moved folder");
            Check(sc.Qb.Starts==0&&sc.Qb.Stops==0,"moving does not start or stop the task");
            string outside=Path.Combine(Path.GetTempPath(),"Miku-Outside-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(outside);
            try{
                File.Move(Path.Combine(moved,"video.mkv.!qB"),Path.Combine(outside,"video.mkv"));
                sc.Qb.Folder=outside;
                await sc.Coordinator.TickAsync(sc.Rows());
                Check(!sc.Coordinator.Has(sc.Hash)&&!sc.Qb.Seq&&!sc.Qb.First,"a move outside the library exits streaming and restores flags");
            }finally{try{Directory.Delete(outside,true);}catch{}}
        }

        // ---- unsupported containers / missing piece state / missing task fall back without touching qB flags.
        using(var sc=new Scenario(complete:4,goodHeader:false)){
            var start=await sc.Coordinator.Begin(sc.Hash,sc.Folder);
            Check(!start.Started&&start.Message.Contains("继续")&&!sc.Coordinator.Has(sc.Hash),"unsupported container falls back to normal download");
            Check(!sc.Qb.Seq&&!sc.Qb.First&&sc.Qb.ToggleSeq==0&&sc.Qb.ToggleFirst==0&&sc.Qb.Adds==0,"unsupported container changes no qB setting");
        }
        using(var sc=new Scenario(complete:0,goodHeader:false)){
            var start=await sc.Coordinator.Begin(sc.Hash,sc.Folder);
            Check(start.Started&&sc.Qb.Seq&&sc.Qb.First,"a not-yet-verified header arms before the container can be judged");
            sc.Qb.States=Fixtures.States(32,0,1);
            await sc.Coordinator.TickAsync(sc.Rows());
            Check(!sc.Coordinator.Has(sc.Hash)&&!sc.Qb.Seq&&!sc.Qb.First&&sc.NoteContains("继续"),"an unsupported container found later exits streaming, restores flags and keeps normal download");
        }
        // A corrupt moov with an empty mvhd must fail closed once its bytes are verified.
        byte[] emptyMvhd=(byte[])Fixtures.Mp4(8<<20,256<<10,false).Clone();
        BinaryPrimitives.WriteUInt32BigEndian(emptyMvhd.AsSpan(40,4),8);
        using(var sc=new Scenario(complete:0,file:"video.mp4",bytes:emptyMvhd)){
            var start=await sc.Coordinator.Begin(sc.Hash,sc.Folder);
            Check(start.Started&&sc.Qb.Seq&&sc.Qb.First,"a not-yet-verified MP4 header arms before the container can be judged");
            sc.Qb.States=Fixtures.States(32,0,1,2,3);
            await sc.Coordinator.TickAsync(sc.Rows());
            Check(!sc.Coordinator.Has(sc.Hash)&&!sc.Qb.Seq&&!sc.Qb.First&&sc.NoteContains("继续"),
                "empty-mvhd MP4 is rejected after header pieces arrive, exits streaming and restores flags");
        }
        using(var sc=new Scenario(complete:4)){
            sc.Qb.States=[];
            var start=await sc.Coordinator.Begin(sc.Hash,sc.Folder);
            Check(!start.Started&&start.Message.Contains("分片状态")&&sc.Qb.ToggleSeq==0&&sc.Qb.ToggleFirst==0,"unavailable piece states fall back without changing flags");
        }
        using(var sc=new Scenario(complete:4)){
            sc.Qb.Present=false;
            var start=await sc.Coordinator.Begin(sc.Hash,sc.Folder);
            Check(!start.Started&&!sc.Coordinator.Has(sc.Hash)&&sc.Qb.ToggleSeq==0,"missing qB task is rejected");
        }

        // ---- player exit ends the session; shutdown restores pending policy.
        using(var sc=new Scenario(complete:16,launch:(_,_)=>Process.Start(new ProcessStartInfo("cmd.exe","/c exit"){CreateNoWindow=true,UseShellExecute=false}))){
            var start=await sc.Coordinator.Begin(sc.Hash,sc.Folder);
            Check(start.Started&&sc.Coordinator.SessionForTest(sc.Hash)!.Player!=null,"a real player process handle is tracked");
            var process=sc.Coordinator.SessionForTest(sc.Hash)!.Player!;
            await process.WaitForExitAsync();
            await Task.Delay(4400);
            await sc.Coordinator.TickAsync(sc.Rows());
            Check(!sc.Coordinator.Has(sc.Hash)&&sc.NoteContains("播放器已关闭"),"player exit ends streaming");
            Check(!sc.Qb.Seq&&!sc.Qb.First,"player exit restores the changed flags");
        }
        using(var sc=new Scenario(complete:4)){
            var start=await sc.Coordinator.Begin(sc.Hash,sc.Folder);
            Check(start.Started&&sc.Qb.Seq&&sc.Qb.First,"session armed before application exit");
            await sc.Coordinator.ShutdownAsync();
            Check(!sc.Coordinator.Any&&!sc.Qb.Seq&&!sc.Qb.First,"application shutdown closes sessions and restores changed flags");
        }

        // ---- a player launch failure must not report a started session or leave flags changed.
        using(var sc=new Scenario(complete:16,launch:(_,_)=>throw new InvalidOperationException("no player"))){
            var start=await sc.Coordinator.Begin(sc.Hash,sc.Folder);
            Check(!start.Started&&start.Message.Contains("播放器启动失败")&&!sc.Coordinator.Has(sc.Hash)&&!sc.Qb.Seq&&!sc.Qb.First&&sc.NoteContains("播放器启动失败"),
                "a launch failure exits the session, restores flags and is not reported as started");
        }
    }
}
