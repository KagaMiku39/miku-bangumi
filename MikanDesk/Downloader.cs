using System.Net.Http;
using System.Net.Http.Json;
using System.Net;
using System.Text.Json;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

record Transfer(string hash,string name,string state,double progress,long dlspeed,string content_path,string save_path,long amount_left,
    long upspeed=0,long creation_date=0,int priority=0,long downloaded=0,long uploaded=0,long num_seeds=0,long num_leechs=0,
    double availability=0,long eta=0,long total_size=0,long dl_limit=0,long completed=0,long downloaded_session=0,int trackers_count=0,
    bool seq_dl=false,bool f_l_piece_prio=false);
record TorrentFile(int index,string name,long size,double progress,int priority);
record TorrentProperties(long piece_size,long total_size,int pieces_num);
class Downloader {
    // 64 attempts × 500ms ≈ 31.5s covers the full 30s deadline when qB rejects
    // connections immediately; the linked deadline still caps slower probes.
    const int DefaultReadAttempts=4,StartupAttempts=64;
    readonly HttpClient api;
    readonly Func<bool> runningCheck;
    readonly Action startEngine;
    readonly Func<string> readSecret;
    readonly Func<TimeSpan,Task> pause;
    readonly int readAttempts;
    readonly TimeSpan retryDelay;
    public Downloader():this(new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){BaseAddress=new($"http://127.0.0.1:{Host.Port}/api/v2/"),Timeout=TimeSpan.FromSeconds(12)},Running,()=>{if(Host.BackgroundEngine(Running))Launch(Exe);},()=>Feed.Secret("qb.key"),ms=>Task.Delay(ms),DefaultReadAttempts,TimeSpan.FromMilliseconds(180)){}
    internal Downloader(HttpClient http,Func<bool> running,Action launch,Func<string> secret,Func<TimeSpan,Task> wait,int attempts=DefaultReadAttempts,TimeSpan? delay=null){
        if(attempts<1)throw new ArgumentOutOfRangeException(nameof(attempts));
        if(delay<TimeSpan.Zero)throw new ArgumentOutOfRangeException(nameof(delay));
        api=http;runningCheck=running;startEngine=launch;readSecret=secret;pause=wait;
        readAttempts=attempts;retryDelay=delay??TimeSpan.FromMilliseconds(180);
    }
    public static string Exe=>Path.GetFullPath(@"qb\qbittorrent.exe");
    public static bool Running()=>Process.GetProcessesByName("qbittorrent").Any(p=>{try{return string.Equals(p.MainModule?.FileName,Exe,StringComparison.OrdinalIgnoreCase);}catch{return false;}});
    public static void Launch(string exe,params string[] args){
        var p=new ProcessStartInfo(exe){WorkingDirectory=Path.GetDirectoryName(exe)!,UseShellExecute=false};
        foreach(var arg in args)p.ArgumentList.Add(arg);
        Process.Start(p);
    }
    internal bool EngineRunning=>runningCheck();
    internal Func<bool> BlockSubmissions=()=>false;
    internal Func<bool> HoldTransfers=()=>false;
    void RequireTransferPermission(){
        if(HoldTransfers())throw new InvalidOperationException("提示：严格暂停中，请在设置中核实网络。");
    }
    async Task<HttpResponseMessage> SendMutation(string path,Func<HttpContent> body,CancellationToken token=default){
        int observed=session;
        for(int attempt=1;;attempt++){
            if(path is "torrents/addPeers" or "torrents/add" or "torrents/start" or "transfer/resumeSession")RequireTransferPermission();
            if(path=="torrents/add"&&BlockSubmissions())throw new OperationCanceledException("已全部暂停");
            using var content=body();
            token.ThrowIfCancellationRequested();
            var resp=await api.PostAsync(path,content,token);
            // qB rejects an expired session before applying the mutation. Refresh
            // once for 403 only; transport/5xx errors must never replay a mutation.
            if(resp.StatusCode==HttpStatusCode.Forbidden&&path!="auth/login"&&attempt==1){
                resp.Dispose();
                await Authenticate(observed);
                observed=session;
                continue;
            }
            return resp;
        }
    }
    async Task<string> Post(string path,Dictionary<string,string> data,CancellationToken token=default){
        using var resp=await SendMutation(path,()=>new FormUrlEncodedContent(data),token);
        return await resp.EnsureSuccessStatusCode().Content.ReadAsStringAsync();
    }
    readonly SemaphoreSlim login=new(1,1);
    int session;
    public Task Connect()=>Authenticate(0);
    async Task Authenticate(int expired) {
        await login.WaitAsync();
        try{
            if(session!=expired&&runningCheck())return;
            await Login();
            session++;
        }finally{login.Release();}
    }
    async Task WaitReady(){
        Exception? last=null;
        // Cold qBittorrent starts (first run / antivirus scan / GeoDB init) can
        // take >12s. Keep retrying for 30s instead of failing the first add.
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(30));
        for(int i=0;i<StartupAttempts&&!deadline.IsCancellationRequested;i++){
            try{using var r=await api.GetAsync("app/version",deadline.Token);
                if(!Transient(r.StatusCode))return;
                last=new HttpRequestException("下载器尚未就绪",null,r.StatusCode); }
            catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException){last=ex;}
            if(i+1<StartupAttempts&&!deadline.IsCancellationRequested)await pause(TimeSpan.FromMilliseconds(500));
        }
        throw new HttpRequestException("内置 qBittorrent 启动后仍未就绪。",last);
    }
    async Task Login(){
        if(!runningCheck()){RequireTransferPermission();startEngine();}
        await WaitReady();
        await Post("auth/login",new(){["username"]="mikandesk",["password"]=readSecret()});
        using var check=await api.GetAsync("app/version");
        check.EnsureSuccessStatusCode();
    }
    public static string Hashes(IEnumerable<string> hashes){
        var values=hashes.Distinct().ToArray();
        if(values.Length==0||values.Any(h=>h.Length!=40||!h.All(char.IsAsciiHexDigit)))throw new InvalidDataException();
        return string.Join('|',values);
    }
    // Magnet submission for the manual-add dialog. Only an unauthenticated 403
    // refreshes the session and retries once; transport/5xx errors never replay.
    public async Task AddMagnet(string magnet,string folder,string hash,bool stopped){
        if(Hashes([hash])!=hash.ToLowerInvariant())throw new InvalidDataException();
        using var resp=await SendMutation("torrents/add",()=>new FormUrlEncodedContent(new Dictionary<string,string>{
            ["urls"]=magnet,["savepath"]=folder,["autoTMM"]="false",["stopped"]=stopped?"true":"false",["tags"]="MikanManual"}));
        resp.EnsureSuccessStatusCode();
        string text=await resp.Content.ReadAsStringAsync();
        if(text.Contains("Fails",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        if(text.TrimStart().StartsWith('{')&&JsonSerializer.Deserialize<JsonElement>(text).TryGetProperty("failure_count",out var fail)&&fail.GetInt32()>0)throw new InvalidDataException();
    }
    // Ask qB to stop at metadata. A preview never starts the payload. Only
    // remove the record if both the hash and our random preview directory match.
    internal static async Task<byte[]?> CachedPreview(string hash,CancellationToken token){
        if(Hashes([hash])!=hash.ToLowerInvariant())throw new InvalidDataException();
        var file=Cache(hash);
        if(File.Exists(file)&&new FileInfo(file).Length<6<<20&&!File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)){
            var cached=await File.ReadAllBytesAsync(file,token);
            TorrentGuard.Validate(cached,hash);
            return cached;
        }
        return null;
    }
    internal static string PreviewUrl(string hash,string[] trackers)=>
        "magnet:?xt=urn:btih:"+hash+string.Concat(trackers.Select(t=>"&tr="+Uri.EscapeDataString(t)));
    internal async Task<byte[]> PreviewMagnet(string hash,string[] trackers,string root,CancellationToken token){
        if(await CachedPreview(hash,token) is {} cached)return cached;
        await Connect();
        async Task<Transfer?> Current()=> (await List()).SingleOrDefault(t=>t.hash.Equals(hash,StringComparison.OrdinalIgnoreCase));
        if(await Current()!=null)throw new InvalidOperationException("该任务已在下载列表中");
        string folder=Path.Combine(root,".miku-preview-"+Guid.NewGuid().ToString("N"));
        bool Mine(Transfer t)=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(t.save_path)).Equals(folder,StringComparison.OrdinalIgnoreCase);
        token.ThrowIfCancellationRequested();
        try{
            var text=await Post("torrents/add",new(){["urls"]=PreviewUrl(hash,trackers),["autoTMM"]="false",
                ["savepath"]=folder,["stopCondition"]="MetadataReceived",["stopped"]="false",["tags"]="MikuPreview"});
            if(text.Contains("Fails",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
            for(int i=0;i<90;i++){
                await Task.Delay(400,token);
                if(await Current() is not {} t)continue;
                if(!Mine(t))throw new InvalidOperationException("该任务已存在");
                if(t.state is not ("stoppedDL" or "pausedDL"))continue;
                var bytes=await api.GetByteArrayAsync("torrents/export?hash="+hash,token);
                TorrentGuard.Validate(bytes,hash);
                return bytes;
            }
            throw new InvalidOperationException("读取磁链超时，请重试或打开种子");
        }finally{
            if(await Current() is {} owned&&Mine(owned)){
                await RemoveLinks([hash]);
                for(int i=0;i<10&&await Current()!=null;i++)await Task.Delay(120);
            }
            try{if(Directory.Exists(folder)&&!File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))Directory.Delete(folder,false);}
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
        }
    }
    // qB 5.3.1 exposes a boolean in a full snapshot (no incremental rid).
    // Only an unsupported command permits the per-torrent compatibility path.
    internal async Task<bool> IsSessionPaused(){
        var snapshot=await Read<JsonElement>("sync/maindata");
        return snapshot.GetProperty("server_state").GetProperty("session_state").GetBoolean();
    }
    internal async Task<bool> SetSessionPaused(bool stop){
        using var response=await SendMutation(stop?"transfer/pauseSession":"transfer/resumeSession",
            ()=>new FormUrlEncodedContent([]));
        if(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented)return false;
        response.EnsureSuccessStatusCode();
        for(int i=0;i<4;i++){
            if(i!=0)await pause(TimeSpan.FromMilliseconds(i*150));
            if(await IsSessionPaused()==stop)return true;
        }
        throw new InvalidDataException("下载器会话状态未确认");
    }
    public Task Stop(string hash)=>PauseSet([hash],true);
    // A missing private flag (including missing metadata) is not consent to
    // connect. Never enable sharing by changing qB proxy or network settings.
    internal async Task<ushort> WatchPort(string hash){
        RequireTransferPermission();
        var properties=await Read<JsonElement>("torrents/properties?hash="+Hashes([hash]));
        if(!properties.TryGetProperty("private",out var flag)||flag.ValueKind!=JsonValueKind.False)return 0;
        var prefs=await Read<JsonElement>("app/preferences");
        if(!prefs.TryGetProperty("proxy_type",out var proxy)||proxy.GetString()!="None")return 0;
        RequireTransferPermission();
        return prefs.TryGetProperty("listen_port",out var port)&&port.TryGetUInt16(out ushort value)?value:(ushort)0;
    }
    internal async Task<bool> AddWatchPeer(string hash,IPEndPoint endpoint,CancellationToken token=default){
        token.ThrowIfCancellationRequested();
        if(endpoint.Port==0||endpoint.Address.Equals(IPAddress.Any)||endpoint.Address.Equals(IPAddress.IPv6Any))
            throw new ArgumentException("无效的对端地址");
        if(await WatchPort(hash)==0)return false;
        string result=await Post("torrents/addPeers",new(){["hashes"]=Hashes([hash]),["peers"]=endpoint.ToString()},token);
        using var json=JsonDocument.Parse(result);
        return json.RootElement.TryGetProperty(hash.ToLowerInvariant(),out var row)&&
            row.TryGetProperty("added",out var added)&&added.TryGetInt32(out int count)&&count==1;
    }

    internal Task StepPriority(string hash,bool up)=>Post(up?"torrents/increasePrio":"torrents/decreasePrio",new(){["hashes"]=Hashes([hash])});
    public Task Prioritize(string hash)=>Post("torrents/topPrio",new(){["hashes"]=Hashes([hash])});
    public Task Start(string hash)=>PauseSet([hash],false);
    public Task PauseSet(IEnumerable<string> hashes,bool stop)=>Post("torrents/"+(stop?"stop":"start"),new(){["hashes"]=Hashes(hashes)});
    public Task RemoveLinks(IEnumerable<string> hashes)=>Post("torrents/delete",new(){["hashes"]=Hashes(hashes),["deleteFiles"]="false"});
    // REQ-042: read-only streaming metadata. Every caller validates the hash
    // through Hashes(), so a malformed or empty value never reaches the API.
    internal async Task<Transfer?> Torrent(string hash){
        var rows=await Read<Transfer[]>("torrents/info?hashes="+Hashes([hash]));
        return rows?.FirstOrDefault(t=>t.hash.Equals(hash,StringComparison.OrdinalIgnoreCase));
    }
    internal async Task<TorrentFile[]> FilesDetail(string hash){
        var files=await Read<TorrentFile[]>("torrents/files?hash="+Hashes([hash]));
        return files??[];
    }
    internal async Task<TorrentProperties?> Properties(string hash)=>
        await Read<TorrentProperties>("torrents/properties?hash="+Hashes([hash]));
    internal async Task<int[]> PieceStates(string hash){
        var states=await Read<int[]>("torrents/pieceStates?hash="+Hashes([hash]));
        return states??[];
    }
    // Toggles are not idempotent. The streaming coordinator reads the current
    // flags first, calls these at most once per desired change, and reads back
    // to confirm; it never replays a failed toggle just because the response
    // was lost.
    internal Task ToggleSequential(string hash)=>Post("torrents/toggleSequentialDownload",new(){["hashes"]=Hashes([hash])});
    internal Task ToggleFirstLast(string hash)=>Post("torrents/toggleFirstLastPiecePrio",new(){["hashes"]=Hashes([hash])});
    // Trial cutover needs the selected file's expected size as well as its
    // name. Do not mistake one finished video in a partial selection for success.
    internal async Task<(string Name,long Size)?> TrialVideo(string hash){
        var files=await Read<JsonElement[]>("torrents/files?hash="+Hashes([hash]))??[];
        (string Name,long Size)? video=null;
        foreach(var file in files){
            if(file.GetProperty("priority").GetInt32()<=0)continue;
            if(file.GetProperty("progress").GetDouble()!=1)return null;
            string name=file.GetProperty("name").GetString()!;
            if(!VideoName(name))continue;
            long size=file.GetProperty("size").GetInt64();
            if(video!=null||size<=0)return null;
            video=(name,size);
        }
        return video;
    }
    static bool VideoName(string name)=>Path.GetExtension(name).ToLowerInvariant() is ".mkv" or ".mp4" or ".webm" or ".m4v" or ".ts";
    internal async Task<string[]> CompletedVideos(string hash){
        var files=await Read<JsonElement[]>("torrents/files?hash="+Hashes([hash]))??[];
        return files.Where(x=>x.GetProperty("priority").GetInt32()>0&&x.GetProperty("progress").GetDouble()>=1)
            .Select(x=>x.GetProperty("name").GetString()!).Where(VideoName).ToArray();
    }
    public async Task<string[]> Files(string hash){
        var files=await Read<JsonElement[]>("torrents/files?hash="+Hashes([hash]));
        return files!.Select(x=>x.GetProperty("name").GetString()!).ToArray();
    }
    static bool Transient(HttpStatusCode? status)=>status is null or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
        or HttpStatusCode.InternalServerError or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;
    // Only read-only GETs use this loop. Mutations go through Post (or one-shot
    // PostAsync) and are deliberately never retried on transport/status errors.
    async Task<T?> Read<T>(string path){
        int observed=session;
        for(int attempt=1;;attempt++){
            try{return await api.GetFromJsonAsync<T>(path);}
            catch(HttpRequestException ex) when(ex.StatusCode==HttpStatusCode.Forbidden){
                if(attempt>=readAttempts)throw;
                await Authenticate(observed);
                observed=session;
                await pause(TimeSpan.FromTicks(retryDelay.Ticks<<(attempt-1)));
            }
            catch(HttpRequestException ex) when(Transient(ex.StatusCode)){
                if(attempt>=readAttempts)throw;
                await pause(TimeSpan.FromTicks(retryDelay.Ticks<<(attempt-1)));
            }
            catch(TaskCanceledException){
                if(attempt>=readAttempts)throw;
                await pause(TimeSpan.FromTicks(retryDelay.Ticks<<(attempt-1)));
            }
        }
    }
    internal event Action<Transfer[]>? Listed;
    public async Task<Transfer[]> List(){
        var rows=await Read<Transfer[]>("torrents/info")??[];
        Listed?.Invoke(rows);
        return rows;
    }
    internal async Task<bool> UnrestrictedDownload()=>await TransferReady()==true;
    // qB's listener status is a negative signal only. A local API response
    // (even "connected") cannot establish Internet reachability or egress.
    internal async Task<bool?> TransferReady(){
        var info=await Read<JsonElement>("transfer/info");
        if(!info.TryGetProperty("dl_rate_limit",out var limit)||!limit.TryGetInt64(out long value))
            throw new InvalidDataException("无法确认下载限速");
        if(!info.TryGetProperty("connection_status",out var status)||status.GetString() is not ("connected" or "firewalled"))return null;
        return value==0;
    }
    // Split routing can be intentional. Only flag a BT proxy that cannot be used.
    internal static bool ProxyConflict(JsonElement p){
        if(!p.TryGetProperty("proxy_type",out var type)||type.ValueKind!=JsonValueKind.String||type.GetString()=="None"||
            !p.TryGetProperty("proxy_bittorrent",out var bt)||bt.ValueKind!=JsonValueKind.True)return false;
        return !p.TryGetProperty("proxy_ip",out var host)||host.ValueKind!=JsonValueKind.String||
            string.IsNullOrWhiteSpace(host.GetString())||host.GetString() is "0.0.0.0" or "::"||
            !p.TryGetProperty("proxy_port",out var port)||port.ValueKind!=JsonValueKind.Number||
            !port.TryGetInt32(out int value)||value is <1 or >65535;
    }
    internal event Action? InvalidProxy;
    internal async Task<(string Proxy,string Details)> RouteDetails(){
        var p=await Read<JsonElement>("app/preferences");
        string Flag(string name)=>!p.TryGetProperty(name,out var v)?"未知":
            v.ValueKind switch{JsonValueKind.True=>"开",JsonValueKind.False=>"关",_=>"未知"};
        string proxy=p.TryGetProperty("proxy_type",out var kind)&&kind.ValueKind==JsonValueKind.String?
            kind.GetString() switch{"None"=>"未配置","HTTP" or "SOCKS4" or "SOCKS5"=>"已配置",_=>"未知"}:"未知";
        string Binding(string name)=>p.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.String?
            string.IsNullOrEmpty(v.GetString())?"无":"有":"未知";
        if(ProxyConflict(p))proxy="BT 代理无效，请先修正";
        string label=proxy switch{
            "已配置"=>kind.GetString()!,
            "未配置"=>"未设置",
            "未知"=>"未知",
            _=>"代理无效，请检查"
        };
        return (label,$"qB 代理 {proxy} · BT 开关 {Flag("proxy_bittorrent")} · Peer 开关 {Flag("proxy_peer_connections")}"+
            $"\n网卡绑定 {Binding("current_network_interface")} · 地址绑定 {Binding("current_interface_address")}");
    }
    public async Task SetProfile(Profile target){
        bool fast=target.Down==0;
        int connections=fast?1000:200,perTorrent=fast?200:40,uploads=fast?100:8,uploadsPerTorrent=fast?20:2;
        async Task<bool> Matches(){
            var p=await Read<JsonElement>("app/preferences");
            if(ProxyConflict(p)){
                InvalidProxy?.Invoke();
                throw new InvalidOperationException("提示：内置下载器 BT 代理配置无效。");
            }
            return p.GetProperty("dl_limit").GetInt32()==target.Down && p.GetProperty("up_limit").GetInt32()==target.Up
                && p.GetProperty("max_active_downloads").GetInt32()==target.Jobs && p.GetProperty("max_active_torrents").GetInt32()==target.Jobs+1
                && p.GetProperty("max_connec").GetInt32()==connections&&p.GetProperty("max_connec_per_torrent").GetInt32()==perTorrent
                && p.GetProperty("max_uploads").GetInt32()==uploads&&p.GetProperty("max_uploads_per_torrent").GetInt32()==uploadsPerTorrent;
        }
        if(await Matches())return;
        // Full-speed mode removes the download cap and raises qB connection and
        // upload-slot ceilings so more peers can be used concurrently. Quiet mode
        // restores conservative limits. 256 KiB/s upload reciprocity is retained.
        var settings=new Dictionary<string,object?>{["dl_limit"]=target.Down,["up_limit"]=target.Up,
            ["max_active_downloads"]=target.Jobs,["max_active_torrents"]=target.Jobs+1,
            ["max_connec"]=connections,["max_connec_per_torrent"]=perTorrent,
            ["max_uploads"]=uploads,["max_uploads_per_torrent"]=uploadsPerTorrent};
        await Post("app/setPreferences",new(){["json"]=JsonSerializer.Serialize(settings)});
        if(!await Matches())throw new InvalidOperationException();
    }
    public static string Cache(string hash)=>Path.GetFullPath(@"seeds\"+Hashes([hash])+".torrent");
    public static void StoreSeed(string hash,byte[] data){
        Validate(data,hash);
        CacheValidated(hash,data);
    }
    static void CacheValidated(string hash,byte[] data){
        var dir=Directory.CreateDirectory("seeds");
        if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException();
        string file=Cache(hash),tmp=Path.Combine(dir.FullName,Path.GetRandomFileName());
        try{
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write))stream.Write(data);
            File.Move(tmp,file,true);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public async Task Relocate(string hash,string folder){
        await Post("torrents/setLocation",new(){["hashes"]=Hashes([hash]),["location"]=folder});
        for(int i=0;i<40;i++){
            await Task.Delay(250);
            if((await List()).Any(x=>x.hash==hash&&x.save_path.Equals(folder,StringComparison.OrdinalIgnoreCase)&&x.state=="stoppedDL"))return;
        }
        throw new IOException("尚未确认续传数据的保存位置");
    }
    public static void Validate(byte[] data,string hash,bool test=false)=>TorrentGuard.Validate(data,hash,test);
    public async Task Add(byte[] seed,string folder,string hash,bool test=false,bool stopped=false){
        if(test)Validate(seed,hash,true);
        else StoreSeed(hash,seed);
        await AddChecked(seed,folder,hash,test,stopped);
    }
    async Task AddChecked(byte[] seed,string folder,string hash,bool test,bool stopped){
        Directory.CreateDirectory(folder);
        using var resp=await SendMutation("torrents/add",()=>{
            var data=new MultipartFormDataContent();
            data.Add(new ByteArrayContent(seed),"torrents",hash+".torrent");
            data.Add(new StringContent(folder),"savepath");
            data.Add(new StringContent("false"),"autoTMM");
            data.Add(new StringContent(test||stopped?"true":"false"),"stopped");
            data.Add(new StringContent(test?"MikanTest":"Mikan"),"tags");
            return data;
        });
        resp.EnsureSuccessStatusCode();
        var message=await resp.Content.ReadAsStringAsync();
        if(message.Contains("Fails"))throw new InvalidDataException();
        if(message.TrimStart().StartsWith('{') && JsonSerializer.Deserialize<JsonElement>(message).TryGetProperty("failure_count",out var failures) && failures.GetInt32()>0)throw new InvalidDataException();
        string check="torrents/info?hashes="+Hashes([hash]);
        for(int i=0;i<13;i++){
            await Task.Delay(i==0?60:i==1?140:420);
            var added=await Read<Transfer[]>(check);
            if(added?.Any(t=>t.hash==hash)==true)return;
        }
        throw new IOException();
    }
    // Never run a collection until qB has acknowledged the exact set of wanted paths.
    internal async Task AddSelection(byte[] seed,string folder,string hash,string[] selected){
        var all=TorrentGuard.Inspect(seed,hash,selective:true).Files.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var wanted=selected.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(wanted.Any(TorrentGuard.FontArchive)||wanted.Count==0||!wanted.IsSubsetOf(all))throw new InvalidDataException();
        async Task<Transfer?> Current()=> (await List()).SingleOrDefault(t=>t.hash.Equals(hash,StringComparison.OrdinalIgnoreCase));
        if(await Current()!=null)throw new InvalidOperationException("该合集已在下载列表中。");
        CacheValidated(hash,seed);
        await AddChecked(seed,folder,hash,false,true);
        bool ours=false;
        try{
            var t=await Current();
            if(t==null||!Path.GetFullPath(t.save_path).TrimEnd('\\').Equals(Path.GetFullPath(folder).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))
                throw new IOException("无法确认合集目录。");
            ours=true;
            async Task<JsonElement[]> Files()=>await Read<JsonElement[]>("torrents/files?hash="+Hashes([hash]))??[];
            static string Name(JsonElement row)=>row.GetProperty("name").GetString()!.Replace('\\','/').Normalize();
            var rows=await Files();
            if(rows.Length!=all.Count||!all.SetEquals(rows.Select(Name)))throw new InvalidDataException("合集文件列表不一致。");
            var skip=rows.Where(x=>!wanted.Contains(Name(x))).Select(x=>x.GetProperty("index").GetInt32()).ToArray();
            if(skip.Length>0)await Post("torrents/filePrio",new(){["hash"]=hash,["id"]=string.Join('|',skip),["priority"]="0"});
            for(int i=0;i<18;i++){
                var check=await Files();
                if(check.Length==all.Count&&all.SetEquals(check.Select(Name))&&
                    check.All(x=>wanted.Contains(Name(x))==(x.GetProperty("priority").GetInt32()>0))&&
                    (await Current())?.state is "stoppedDL" or "pausedDL")return;
                await Task.Delay(150);
            }
            throw new IOException("选集未生效，下载已取消。");
        }catch{
            if(ours)await RemoveLinks([hash]);
            throw;
        }
    }
    internal async Task EnableExtras(string hash,string[] paths){
        var names=paths.Select(x=>x.Replace('\\','/').Normalize()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        async Task<JsonElement[]> ReadExtras(){
            var files=await Read<JsonElement[]>("torrents/files?hash="+Hashes([hash]))??[];
            var rows=files.Where(x=>names.Contains(x.GetProperty("name").GetString()!.Replace('\\','/').Normalize())).ToArray();
            if(rows.Length!=names.Count||rows.Length==0)throw new InvalidDataException("附加文件不匹配");
            return rows;
        }
        var skipped=(await ReadExtras()).Where(x=>x.GetProperty("priority").GetInt32()==0).ToArray();
        if(skipped.Length>0)await Post("torrents/filePrio",new(){["hash"]=hash,
            ["id"]=string.Join('|',skipped.Select(x=>x.GetProperty("index").GetInt32())),["priority"]="1"});
        for(int i=0;i<12;i++){
            if((await ReadExtras()).All(x=>x.GetProperty("priority").GetInt32()>0))return;
            await Task.Delay(160);
        }
        throw new IOException("附加文件尚未启用");
    }
    public async Task Play(Transfer t,Action<string>? launch=null){
        if(t.progress<1)throw new InvalidOperationException();
        var files=await Read<JsonElement[]>("torrents/files?hash="+t.hash);
        var media=files!.Where(x=>x.GetProperty("priority").GetInt32()>0).OrderByDescending(x=>x.GetProperty("size").GetInt64()).Select(x=>Path.GetFullPath(Path.Combine(t.save_path,x.GetProperty("name").GetString()!))).First(f=>f.StartsWith(Host.Prefix,StringComparison.OrdinalIgnoreCase)&&File.Exists(f)&&Path.GetExtension(f).ToLowerInvariant() is ".mp4" or ".mkv" or ".webm" or ".ts" or ".m4v");
        if(launch!=null)launch(media);else Host.Play(media);
    }
}
