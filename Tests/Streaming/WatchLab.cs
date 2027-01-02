using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

// Explicit --watch-lab only. Each profile has a fresh password, no automatic
// peer sources and its own copy of an incomplete, synthetic file.
static partial class LabRunner {
    sealed class Node : IAsyncDisposable {
        readonly Process process;
        readonly HttpClient api;
        readonly string folder;
        readonly int port;
        internal readonly Downloader Engine;
        bool authenticated;
        internal Node(string exe,string root){
            folder=Directory.CreateDirectory(Path.Combine(root,"media")).FullName;
            string profile=Directory.CreateDirectory(Path.Combine(root,"profile")).FullName;
            string config=Directory.CreateDirectory(Path.Combine(profile,"qBittorrent","config")).FullName;
            string password=Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            byte[] salt=RandomNumberGenerator.GetBytes(16);
            byte[] digest=Rfc2898DeriveBytes.Pbkdf2(password,salt,100000,HashAlgorithmName.SHA512,64);
            int web=(int)Port();
            do{port=(int)Port();}while(port==web);
            File.WriteAllText(Path.Combine(config,"qBittorrent.ini"),$"""
            [LegalNotice]
            Accepted=true
            [GUI]
            StartUpWindowState=Hidden
            [Preferences]
            General\CheckForUpdates=false
            Advanced\GeoIP=false
            [Application]
            FileLogger\Enabled=false
            [Network]
            PortForwardingEnabled=false
            [BitTorrent]
            Session\InterfaceAddress=127.0.0.1
            Session\Port={port}
            Session\DHTEnabled=false
            Session\PeXEnabled=false
            Session\LSDEnabled=false
            Session\DefaultSavePath={folder.Replace('\\','/')}
            Session\GlobalUPSpeedLimit=1024
            Session\IgnoreLimitsOnLAN=false
            [WebUI]
            Enabled=true
            Address=127.0.0.1
            Port={web}
            Username=mikandesk
            Password_PBKDF2="@ByteArray({Convert.ToBase64String(salt)}:{Convert.ToBase64String(digest)})"
            LocalHostAuth=true
            ServerDomains="127.0.0.1;localhost"
            UseUPnP=false
            """,new UTF8Encoding(false));
            process=Process.Start(new ProcessStartInfo(exe){WorkingDirectory=root,UseShellExecute=false,
                CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,ArgumentList={"--profile="+profile}})
                ??throw new IOException("qB failed to start");
            api=new(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){
                BaseAddress=new($"http://127.0.0.1:{web}/api/v2/"),Timeout=TimeSpan.FromSeconds(5)};
            Engine=new(api,()=>!process.HasExited,()=>throw new IOException("lab process exited"),()=>password,Task.Delay);
        }
        internal string FileName=>Path.Combine(folder,"test.mkv");
        internal async Task Init(byte[] seed,byte[] data){
            for(int i=0;i<100;i++){
                if(process.HasExited)throw new IOException("isolated qB exited");
                try{using var probe=await api.GetAsync("app/version");break;}
                catch(HttpRequestException){await Task.Delay(150);}
            }
            await Engine.Connect();
            var p=await api.GetFromJsonAsync<JsonElement>("app/preferences");
            if(p.GetProperty("listen_port").GetInt32()!=port||p.GetProperty("current_interface_address").GetString()!="127.0.0.1"||
                p.GetProperty("dht").GetBoolean()||p.GetProperty("pex").GetBoolean()||p.GetProperty("lsd").GetBoolean())
                throw new IOException("qB isolation mismatch");
            authenticated=true;
            await File.WriteAllBytesAsync(FileName,data);
            using var form=new MultipartFormDataContent();
            form.Add(new ByteArrayContent(seed),"torrents","test.torrent");
            form.Add(new StringContent(folder),"savepath");
            using var result=await api.PostAsync("torrents/add",form);
            result.EnsureSuccessStatusCode();
        }
        public async ValueTask DisposeAsync(){
            try{
                if(authenticated&&!process.HasExited){
                    using var response=await api.PostAsync("app/shutdown",new StringContent(""));
                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));
                }
            }catch(Exception e) when(e is HttpRequestException or TimeoutException or OperationCanceledException){}
            finally{
                if(!process.HasExited){process.Kill();await process.WaitForExitAsync();}
                process.Dispose();
                api.Dispose();
            }
        }
    }

    internal static async Task Watch(string exe){
        exe=Path.GetFullPath(exe);
        var root=Directory.CreateTempSubdirectory("MikuWatch-");
        Console.WriteLine($"watch lab {FileVersionInfo.GetVersionInfo(exe).FileVersion} {root.FullName}");
        try{await Exchange(exe,root);}
        finally{
            if(root.Parent?.FullName!=Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()))||
                !root.Name.StartsWith("MikuWatch-",StringComparison.Ordinal))throw new IOException("lab boundary");
            RemoveFixture(root);
        }
    }
    static void RemoveFixture(DirectoryInfo directory){
        directory.Refresh();
        if(directory.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("lab link");
        foreach(var entry in directory.EnumerateFileSystemInfos()){
            if(entry.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("lab link");
            if(entry is DirectoryInfo child)RemoveFixture(child);
            else entry.Delete();
        }
        directory.Delete();
    }
    static async Task Exchange(string exe,DirectoryInfo root){
        byte[] source=Fixtures.Mkv(8<<20,PieceSize,false);
        int half=source.Length/2;
        // Distinct pieces even in the synthetic container's padding.
        for(int i=0;i<source.Length;i+=PieceSize)source[i+PieceSize-1]=(byte)(i/PieceSize+1);
        var pieces=new MemoryStream();
        for(int i=0;i<source.Length;i+=PieceSize)pieces.Write(SHA1.HashData(source.AsSpan(i,PieceSize)));
        var info=Dict(("length",source.Length),("name","test.mkv"),("piece length",PieceSize),("pieces",pieces.ToArray()));
        string hash=Convert.ToHexStringLower(Sha1(Enc(info)));
        byte[] torrent=Enc(Dict(("info",info)));
        byte[] a=source.ToArray(),b=source.ToArray();
        Array.Clear(a,half,half);
        Array.Clear(b,0,half);
        await using var left=new Node(exe,Path.Combine(root.FullName,"left"));
        await left.Init(torrent,a);
        await using var right=new Node(exe,Path.Combine(root.FullName,"right"));
        await right.Init(torrent,b);
        await using var idle=new Node(exe,Path.Combine(root.FullName,"idle"));
        await idle.Init(torrent,new byte[source.Length]);
        async Task Until(Func<Task<bool>> ready,string phase){
            for(int i=0;i<150;i++){
                await Task.Delay(200);
                if(await ready())return;
            }
            throw new TimeoutException(phase);
        }
        async Task<int> Count(Node n)=>(await n.Engine.PieceStates(hash)).Count(s=>s==2);
        int total=source.Length/PieceSize;
        await Until(async()=>await Count(left)==total/2&&await Count(right)==total/2&&await Count(idle)==0,"initial pieces");
        var target=new StreamTarget(hash,"test.mkv",0,source.Length,PieceSize,total);
        var pair=new WatchPair(target,TimeProvider.System);
        ushort l=await left.Engine.WatchPort(hash),r=await right.Engine.WatchPort(hash);
        if(l==0||r==0)throw new IOException("peer policy refused");
        await using var listener=new WatchListener(new(IPAddress.Loopback,0),pair,l);
        var observed=new TaskCompletionSource<IPEndPoint>(TaskCreationOptions.RunContinuationsAsynchronously);
        listener.Peer+=ep=>observed.TrySetResult(ep);
        using var client=await WatchClient.Connect(listener.Endpoint,listener.Code,Guid.NewGuid(),target,r,default);
        await client.Send(new(1,WatchAction.Ready),default);
        var remote=await observed.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var watch=Stopwatch.StartNew();
        var added=await Task.WhenAll(left.Engine.AddWatchPeer(hash,remote),right.Engine.AddWatchPeer(hash,client.Peer!));
        Console.WriteLine($"qB addPeers accepted {added[0]} / {added[1]}");
        StreamingTests.Check(added.All(x=>x),"both qB endpoints accepted");
        long seq=1;
        await Until(async()=>{
            await client.Send(new(++seq,WatchAction.Poll),default);
            return await Count(left)==total&&await Count(right)==total;
        },"peer transfer");
        watch.Stop();
        Console.WriteLine($"both directions {half} bytes each, {watch.ElapsedMilliseconds} ms, aggregate {source.Length/1048576.0/watch.Elapsed.TotalSeconds:F2} MiB/s");
        await client.Send(new(++seq,WatchAction.Leave),default);
        StreamingTests.Check(pair.State.Closed&&await Count(idle)==0,"control closed and idle peer unchanged");
        string expected=Convert.ToHexString(SHA256.HashData(source));
        StreamingTests.Check(Sha256File(left.FileName)==expected&&Sha256File(right.FileName)==expected,"both files verified");
    }
}
