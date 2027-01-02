using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

// Isolated qBittorrent 5 lab: a throw-away profile, two synthetic MKV torrents
// served by a loopback webseed, no DHT/PeX/LSD, no tracker peers, no proxy.
// qB is supplied by the caller; nothing from the user's qB profile is read.
// The "player" is a loopback HTTP reader paced at 2 MiB/s; this measures
// first-frame wait, stalls, sustained throughput and integrity, not audio or
// video decode and not a real PotPlayer/VLC window.
static partial class LabRunner {
    const double PlayMiB = 2.0;
    const int PieceSize=256<<10;

    sealed class LabSource : IDisposable {
        readonly TcpListener listener;readonly CancellationTokenSource cancel=new();
        readonly byte[] main,other;
        const double ServeMiB=3.0;
        readonly object paceGate=new();
        long nextServeTicks;
        internal int Port{get;}
        internal long BytesServed;
        internal string BaseUrl=>$"http://127.0.0.1:{Port}";
        internal LabSource(byte[] main,byte[] other){
            this.main=main;this.other=other;
            listener=new TcpListener(IPAddress.Loopback,0);listener.Start(32);
            Port=((IPEndPoint)listener.LocalEndpoint).Port;
            _=AcceptLoop();
        }
        async Task AcceptLoop(){
            while(!cancel.IsCancellationRequested){
                TcpClient c;
                try{c=await listener.AcceptTcpClientAsync(cancel.Token);}catch{break;}
                _=Handle(c);
            }
        }
        async Task Handle(TcpClient client){
            using(client){
                try{
                    client.NoDelay=true;
                    var net=client.GetStream();
                    string? head=null;
                    var buf=new byte[8192];int n=0;
                    using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    while(n<buf.Length){
                        int r=await net.ReadAsync(buf.AsMemory(n,Math.Min(1024,buf.Length-n)),limit.Token);
                        if(r<=0)break;n+=r;
                        bool found=false;
                        for(int i=Math.Max(0,n-r-3);i<=n-4;i++)if(buf[i]=='\r'&&buf[i+1]=='\n'&&buf[i+2]=='\r'&&buf[i+3]=='\n'){found=true;break;}
                        if(found){head=Encoding.ASCII.GetString(buf,0,n);break;}
                    }
                    if(head==null)return;
                    string[] lines=head.Split("\r\n");
                    string[] first=lines[0].Split(' ');
                    if(first.Length<2)return;
                    string method=first[0],path=first[1];
                    if(path.StartsWith("/announce",StringComparison.Ordinal)){
                        byte[] body=Encoding.ASCII.GetBytes("d8:intervali60e5:peers0:e");
                        await Reply(net,200,"text/plain",body,0,body.Length,method=="HEAD",false,0);
                        return;
                    }
                    byte[]? data=path=="/main.mkv"?main:path=="/other.mkv"?other:null;
                    if(data==null){await Reply(net,404,"text/plain",Array.Empty<byte>(),0,0,false,false,0);return;}
                    long start=0,end=data.Length-1;bool partial=false;
                    string? range=null;
                    foreach(var line in lines.Skip(1)){
                        if(line.StartsWith("Range:",StringComparison.OrdinalIgnoreCase)){range=line["Range:".Length..].Trim();break;}
                    }
                    if(range!=null&&range.StartsWith("bytes=",StringComparison.OrdinalIgnoreCase)){
                        string spec=range["bytes=".Length..];
                        int dash=spec.IndexOf('-');
                        if(dash>=0&&!spec.Contains(',')){
                            if(long.TryParse(spec[..dash],out long s))start=s;
                            if(spec[(dash+1)..].Length>0&&long.TryParse(spec[(dash+1)..],out long e))end=Math.Min(e,data.Length-1);
                            if(start>=data.Length){await Reply(net,416,"text/plain",Array.Empty<byte>(),0,0,false,true,data.Length);return;}
                            partial=true;
                        }
                    }
                    await Reply(net,partial?206:200,"application/octet-stream",data,start,end,method=="HEAD",partial,data.Length);
                }catch(Exception ex)when(ex is IOException or OperationCanceledException or SocketException or ObjectDisposedException){}
            }
        }
        async Task Reply(NetworkStream net,int code,string mime,byte[] data,long start,long end,bool head,bool partial,long total){
            long len=end>=start?end-start+1:0;
            var sb=new StringBuilder();
            sb.Append("HTTP/1.1 ").Append(code).Append(' ').Append(code==200?"OK":code==206?"Partial Content":code==404?"Not Found":"Range Not Satisfiable").Append("\r\n");
            sb.Append("Content-Type: ").Append(mime).Append("\r\nContent-Length: ").Append(len).Append("\r\nAccept-Ranges: bytes\r\nConnection: close\r\n");
            if(partial)sb.Append("Content-Range: bytes ").Append(start).Append('-').Append(end).Append('/').Append(total).Append("\r\n");
            sb.Append("\r\n");
            await net.WriteAsync(Encoding.ASCII.GetBytes(sb.ToString()));
            if(head||len==0)return;
            const int chunk=128<<10;
            for(long pos=start;pos<=end;pos+=chunk){
                int n=(int)Math.Min(chunk,end-pos+1);
                await Pace(n);
                await net.WriteAsync(data.AsMemory((int)pos,n));
                Interlocked.Add(ref BytesServed,n);
            }
        }
        async Task Pace(int bytes){
            long delay;
            lock(paceGate){
                long now=Environment.TickCount64;
                long due=Math.Max(now,nextServeTicks);
                nextServeTicks=due+(long)(bytes*1000.0/(ServeMiB*1048576));
                delay=due-now;
            }
            if(delay>1)await Task.Delay((int)delay);
        }
        public void Dispose(){
            try{cancel.Cancel();}catch{}
            try{listener.Stop();}catch{}
            cancel.Dispose();
        }
    }

    static byte[] Enc(object value){
        var ms=new MemoryStream();
        Write(ms,value);
        return ms.ToArray();
    }
    static void Write(Stream o,object? value){
        switch(value){
            case byte[] b:{var n=Encoding.ASCII.GetBytes(b.Length+":");o.Write(n);o.Write(b);break;}
            case string s:{var b=Encoding.UTF8.GetBytes(s);Write(o,b);break;}
            case long l:{var n=Encoding.ASCII.GetBytes("i"+l+"e");o.Write(n);break;}
            case int i:{Write(o,(long)i);break;}
            case List<object> list:{o.WriteByte((byte)'l');foreach(var x in list)Write(o,x);o.WriteByte((byte)'e');break;}
            case SortedDictionary<string,object> dict:{o.WriteByte((byte)'d');foreach(var p in dict){Write(o,p.Key);Write(o,p.Value);}o.WriteByte((byte)'e');break;}
            default:throw new ArgumentException("bencode type "+value?.GetType());
        }
    }
    static SortedDictionary<string,object> Dict(params (string Key,object Value)[] items){
        var d=new SortedDictionary<string,object>(StringComparer.Ordinal);
        foreach(var (k,v) in items)d[k]=v;
        return d;
    }
    static long Port(){
        using var l=new TcpListener(IPAddress.Loopback,0);l.Start();
        int p=((IPEndPoint)l.LocalEndpoint).Port;l.Stop();return p;
    }
    static byte[] Sha1(byte[] data)=>SHA1.HashData(data);
    static string Sha256File(string path){using var f=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(f));}
    static (byte[] Torrent,string Hash) BuildTorrent(string name,byte[] data,string announce,string webseed){
        var pieces=new MemoryStream();
        for(int i=0;i<data.Length;i+=PieceSize)pieces.Write(Sha1(data.AsSpan(i,Math.Min(PieceSize,data.Length-i)).ToArray()));
        var info=Dict(("length",(long)data.Length),("name",name),("piece length",(long)PieceSize),("pieces",pieces.ToArray()),("private",1L));
        var infoBytes=Enc(info);
        string hash=Convert.ToHexStringLower(Sha1(infoBytes));
        var torrent=Dict(("announce",announce),("info",info),("url-list",new List<object>{webseed}));
        return (Enc(torrent),hash);
    }

    internal static async Task Run(string qbExe){
        if(!File.Exists(qbExe)){StreamingTests.Check(false,"lab qB executable not found: "+qbExe);return;}
        byte[] main=Fixtures.Mkv(16<<20,PieceSize,false); // 24 s => ~7 MiB start window
        byte[] other=Fixtures.Mkv(8<<20,PieceSize,false);
        Console.WriteLine($"LAB qB={FileVersionInfo.GetVersionInfo(qbExe).FileVersion} exe={qbExe}");
        Console.WriteLine("LAB fixture: 16 MiB synthetic MKV (main) + 8 MiB (other), loopback webseed paced at 3 MiB/s shared, 2 MiB/s reader");
        var normal=await RunOne(qbExe,"normal",main,other);
        var stream=await RunOne(qbExe,"stream",main,other);
        Console.WriteLine("LAB comparison:");
        Console.WriteLine($"  normal: appFirstFrameMs={normal.FirstFrameMs} probePlayableMs={normal.ProbePlayableMs} mainCompleteMs={normal.MainCompleteMs} otherCompleteMs={normal.OtherCompleteMs} avgMainMiBps={normal.AvgMainMiBps:0.00} stalls={normal.Stalls} streamingDoneMs={normal.PlaybackDoneMs}");
        Console.WriteLine($"  stream: appFirstFrameMs={stream.FirstFrameMs} probePlayableMs={stream.ProbePlayableMs} mainCompleteMs={stream.MainCompleteMs} otherCompleteMs={stream.OtherCompleteMs} avgMainMiBps={stream.AvgMainMiBps:0.00} stalls={stream.Stalls} stallMs={stream.StallMs} playbackDoneMs={stream.PlaybackDoneMs}");
        Console.WriteLine($"  integrity: normal main={normal.MainMatches} other={normal.OtherMatches}; stream main={stream.MainMatches} other={stream.OtherMatches}");
        Console.WriteLine($"  flags: normal trueAfterEnter={normal.FlagsTrue} stream trueAfterEnter={stream.FlagsTrue} restoredAtEnd={stream.FlagsRestored}");
        StreamingTests.Check(normal.MainMatches&&normal.OtherMatches&&normal.MainCompleteMs>0&&normal.OtherCompleteMs>0,"lab normal download completes with intact files");
        StreamingTests.Check(stream.MainMatches&&stream.OtherMatches&&stream.MainCompleteMs>0&&stream.OtherCompleteMs>0,"lab streaming download completes with intact files");
        StreamingTests.Check(stream.FirstFrameMs<stream.MainCompleteMs,"lab streaming starts before the download completes");
        StreamingTests.Check(stream.FlagsRestored,"lab streaming restores the qB flags it changed");
    }

    sealed class LabResult {
        internal long FirstFrameMs,ProbePlayableMs,MainCompleteMs,OtherCompleteMs,PlaybackDoneMs;
        internal double AvgMainMiBps;
        internal int Stalls;internal long StallMs;
        internal bool MainMatches,OtherMatches,FlagsRestored;
        internal int FlagsTrue;
    }

    static async Task<LabResult> RunOne(string qbExe,string mode,byte[] main,byte[] other){
        var result=new LabResult();
        string root=Path.Combine(Path.GetTempPath(),"Miku-StreamLab-"+Guid.NewGuid().ToString("N")[..10]);
        string lib=Path.Combine(root,"Anime"),mainFolder=Path.Combine(lib,"MainShow"),otherFolder=Path.Combine(lib,"OtherShow");
        Directory.CreateDirectory(mainFolder);Directory.CreateDirectory(otherFolder);
        string profile=Path.Combine(root,"profile");
        Directory.CreateDirectory(Path.Combine(profile,"qBittorrent","config"));
        int api= (int)Port();
        string password=Guid.NewGuid().ToString("N");
        var salt=RandomNumberGenerator.GetBytes(16);
        var digest=Rfc2898DeriveBytes.Pbkdf2(password,salt,100000,HashAlgorithmName.SHA512,64);
        string pass=$"@ByteArray({Convert.ToBase64String(salt)}:{Convert.ToBase64String(digest)})";
        File.WriteAllText(Path.Combine(profile,"qBittorrent","config","qBittorrent.ini"),$"""
        [LegalNotice]
        Accepted=true
        [GUI]
        StartUpWindowState=Hidden
        [Preferences]
        General\Locale=en
        General\CheckForUpdates=false
        Advanced\GeoIP=false
        [Application]
        FileLogger\Enabled=false
        [Network]
        PortForwardingEnabled=false
        [BitTorrent]
        Session\InterfaceAddress=127.0.0.1
        Session\Port={(int)Port()}
        Session\DHTEnabled=false
        Session\PeXEnabled=false
        Session\LSDEnabled=false
        Session\DefaultSavePath={lib.Replace('\\','/')}
        Session\AddExtensionToIncompleteFiles=true
        Session\GlobalUPSpeedLimit=64
        Session\GlobalDLSpeedLimit=4096
        Session\GlobalMaxRatio=0
        Session\GlobalMaxSeedingMinutes=0
        Session\ShareLimitAction=Stop
        Session\QueueingSystemEnabled=true
        Session\MaxActiveDownloads=2
        Session\MaxActiveTorrents=3
        Session\MaxConnections=200
        Session\MaxConnectionsPerTorrent=40
        Session\MaxUploads=8
        Session\MaxUploadsPerTorrent=2
        [WebUI]
        Enabled=true
        Address=127.0.0.1
        Port={api}
        Username=lab
        Password_PBKDF2="{pass}"
        LocalHostAuth=false
        ServerDomains="127.0.0.1;localhost"
        UseUPnP=false
        HostHeaderValidation=true
        CSRFProtection=false
        """,new UTF8Encoding(false));
        using var source=new LabSource(main,other);
        var (mainSeed,mainHash)=BuildTorrent("main.mkv",main,source.BaseUrl+"/announce",source.BaseUrl+"/main.mkv");
        var (otherSeed,otherHash)=BuildTorrent("other.mkv",other,source.BaseUrl+"/announce",source.BaseUrl+"/other.mkv");
        string oldCwd=Directory.GetCurrentDirectory();
        Process? proc=null;
        HttpClient? raw=null,apiHttp=null;
        StreamCoordinator? coord=null;StreamSession? probe=null;
        try{
            Directory.SetCurrentDirectory(root);
            proc=Process.Start(new ProcessStartInfo(qbExe){WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,ArgumentList={"--profile="+profile}});
            if(proc==null)throw new IOException("qB did not start");
            raw=new HttpClient(new HttpClientHandler{UseProxy=false}){BaseAddress=new Uri($"http://127.0.0.1:{api}/"),Timeout=TimeSpan.FromSeconds(3)};
            var sw=Stopwatch.StartNew();
            while(sw.Elapsed<TimeSpan.FromSeconds(40)){
                if(proc.HasExited)throw new IOException("qB exited before its API was ready");
                try{using var r=await raw.GetAsync("api/v2/app/version");if((int)r.StatusCode<500)break;}catch{}
                await Task.Delay(200);
            }
            apiHttp=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){BaseAddress=new Uri($"http://127.0.0.1:{api}/api/v2/"),Timeout=TimeSpan.FromSeconds(12)};
            var client=new Downloader(apiHttp,()=>true,()=>throw new InvalidOperationException(),()=>password,_=>Task.Delay(_),4,TimeSpan.FromMilliseconds(180));
            await client.Connect();
            // The isolated profile already sets the same limits/connection
            // counts in qBittorrent.ini (dl_limit 4096 KiB/s, 2 active
            // downloads); SetProfile is not needed and qB 5.3.2 differs in
            // how it applies app/setPreferences.
            long t0=sw.ElapsedMilliseconds;
            await client.Add(mainSeed,mainFolder,mainHash);
            await client.Add(otherSeed,otherFolder,otherHash);
            var props=await client.Properties(mainHash);var files=await client.FilesDetail(mainHash);
            var target=StreamProbe.BuildTarget(mainHash,props,files,out string error);
            if(target==null)throw new InvalidOperationException("lab target: "+error);
            Func<CancellationToken,Task<StreamBacking?>> refresh=async ct=>{
                var info=await client.Torrent(mainHash);if(info==null)return null;
                int[] states;
                try{states=await client.PieceStates(mainHash);}catch{states=[];}
                return new StreamBacking(states,info.state,info.progress);
            };
            probe=new StreamSession(target,lib,mainFolder,refresh);
            string url="";
            long launchMs=0;
            var launchTcs=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            if(mode=="stream"){
                coord=new StreamCoordinator(client,()=>lib,(u,_)=>{launchMs=sw.ElapsedMilliseconds;url=u;launchTcs.TrySetResult(u);return null;},_=>{});
                bool started=false;
                while(sw.Elapsed<TimeSpan.FromSeconds(20)&&!started){
                    var b=await coord.Begin(mainHash,mainFolder);
                    if(b.Started){started=true;break;}
                    await Task.Delay(100);
                }
                if(!started)throw new InvalidOperationException("lab streaming did not arm");
                result.FlagsTrue=await TrueCount(client,mainHash);
            }
            Task? player=null;
            bool playerDone=false;
            if(mode=="stream"){
                player=Task.Run(async()=>{
                    var launched=await launchTcs.Task.WaitAsync(TimeSpan.FromSeconds(30));
                    using var http=new HttpClient(new HttpClientHandler{UseProxy=false}){Timeout=TimeSpan.FromSeconds(120)};
                    var req=new HttpRequestMessage(HttpMethod.Get,launched);req.Headers.TryAddWithoutValidation("Range","bytes=0-");
                    var resp=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead);
                    using var stream=await resp.Content.ReadAsStreamAsync();
                    var buf=new byte[64<<10];long total=0;bool first=true;
                    using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    var ps=Stopwatch.StartNew();
                    while(total<main.Length){
                        var read=stream.ReadAsync(buf,0,buf.Length);
                        var done=await Task.WhenAny(read,Task.Delay(250));
                        int n;
                        if(done!=read){result.Stalls++;var st=Stopwatch.StartNew();n=await read;result.StallMs+=st.ElapsedMilliseconds;}
                        else n=await read;
                        if(n<=0)break;
                        if(first){result.FirstFrameMs=sw.ElapsedMilliseconds-t0;first=false;}
                        hash.AppendData(buf,0,n);total+=n;
                        long due=(long)(total*1000.0/(PlayMiB*1048576));
                        long wait=due-ps.ElapsedMilliseconds;if(wait>2)await Task.Delay((int)wait);
                    }
                    result.MainMatches=total==main.Length&&Convert.ToHexString(hash.GetHashAndReset())==Convert.ToHexString(SHA256.HashData(main));
                    result.PlaybackDoneMs=sw.ElapsedMilliseconds-t0;
                    playerDone=true;
                });
            }
            long probePlayable=-1,mainComplete=-1,otherComplete=-1;
            double speedSum=0;int speedSamples=0;long sumOther=0;int otherSamples=0;
            while(sw.Elapsed<TimeSpan.FromSeconds(75)){
                Transfer[] rows;
                try{rows=await client.List();}catch{await Task.Delay(120);continue;}
                var dict=rows.ToDictionary(r=>r.hash);
                var mt=rows.FirstOrDefault(r=>r.hash==mainHash);var ot=rows.FirstOrDefault(r=>r.hash==otherHash);
                if(mode=="stream"&&coord!=null)await coord.TickAsync(dict);
                var ready=await probe.EvaluateAsync(CancellationToken.None);
                if(ready.Playable&&probePlayable<0)probePlayable=sw.ElapsedMilliseconds;
                if(mt!=null){if(mt.dlspeed>0){speedSum+=mt.dlspeed;speedSamples++;}if(mt.progress>=1&&mainComplete<0)mainComplete=sw.ElapsedMilliseconds;}
                if(ot!=null){if(ot.dlspeed>0){sumOther+=ot.dlspeed;otherSamples++;}if(ot.progress>=1&&otherComplete<0)otherComplete=sw.ElapsedMilliseconds;}
                if(mainComplete>=0&&otherComplete>=0&&playerDone)break;
                await Task.Delay(100);
            }
            if(player!=null)await player.WaitAsync(TimeSpan.FromSeconds(60));
            result.ProbePlayableMs=probePlayable<0?0:probePlayable-t0;
            result.MainCompleteMs=mainComplete<0?0:mainComplete-t0;
            result.OtherCompleteMs=otherComplete<0?0:otherComplete-t0;
            if(mode!="stream"){
                // Existing behaviour: normal playback is offered only after completion.
                result.FirstFrameMs=result.MainCompleteMs;
                result.PlaybackDoneMs=result.MainCompleteMs;
                result.MainMatches=File.Exists(Path.Combine(mainFolder,"main.mkv"))&&Sha256File(Path.Combine(mainFolder,"main.mkv"))==Convert.ToHexString(SHA256.HashData(main));
            }
            result.OtherMatches=File.Exists(Path.Combine(otherFolder,"other.mkv"))&&Sha256File(Path.Combine(otherFolder,"other.mkv"))==Convert.ToHexString(SHA256.HashData(other));
            if(mode!="stream"){
                // Normal mode never enters streaming, so nothing to restore; measure the same toggle count.
                result.FlagsTrue=await TrueCount(client,mainHash);
                result.FlagsRestored=true;
            }else if(coord!=null){
                // Leave after completion; completion already restored the flags.
                var stillArmed=await client.Torrent(mainHash);
                result.FlagsRestored=stillArmed!=null&&!stillArmed.seq_dl&&!stillArmed.f_l_piece_prio;
                await coord.ShutdownAsync();
            }
            result.AvgMainMiBps=speedSamples==0?0:speedSum/speedSamples/1048576.0;
            Console.WriteLine($"LAB {mode}: firstFrameMs={result.FirstFrameMs} probePlayableMs={result.ProbePlayableMs} mainCompleteMs={result.MainCompleteMs} otherCompleteMs={result.OtherCompleteMs} avgMainMiBps={result.AvgMainMiBps:0.00} stalls={result.Stalls} stallMs={result.StallMs} playbackDoneMs={result.PlaybackDoneMs} mainOk={result.MainMatches} otherOk={result.OtherMatches} flagsTrueAfterEnter={result.FlagsTrue} flagsRestored={result.FlagsRestored}");
            return result;
        }finally{
            try{if(coord!=null)await coord.ShutdownAsync();}catch{}
            try{probe?.Dispose();}catch{}
            try{coord?.Dispose();}catch{}
            if(raw!=null&&proc!=null&&!proc.HasExited){
                try{
                    using var c=new HttpClient(new HttpClientHandler{UseProxy=false,UseCookies=true}){BaseAddress=new Uri($"http://127.0.0.1:{api}/"),Timeout=TimeSpan.FromSeconds(3)};
                    using var form=new FormUrlEncodedContent(new Dictionary<string,string>{{"username","lab"},{"password",password}});
                    await c.PostAsync("api/v2/auth/login",form);
                    await c.PostAsync("api/v2/app/shutdown",new FormUrlEncodedContent(new Dictionary<string,string>()));
                }catch{}
                try{await proc.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));}catch{}
                try{if(!proc.HasExited)proc.Kill(true);}catch{}
            }
            raw?.Dispose();apiHttp?.Dispose();
            try{Directory.SetCurrentDirectory(oldCwd);}catch{}
            for(int i=0;i<5&&Directory.Exists(root);i++){
                try{Directory.Delete(root,true);}catch{await Task.Delay(200);}
            }
        }
    }
    static async Task<int> TrueCount(Downloader client,string hash){
        // Flags are the observable qB state; the fake-qB tests count toggles.
        var t=await client.Torrent(hash);
        return t==null?0:(t.seq_dl?1:0)+(t.f_l_piece_prio?1:0);
    }
}
