using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

record Transfer(string hash,string name,string state,double progress,long dlspeed,string content_path,string save_path,long amount_left,
    long upspeed=0,long creation_date=0,int priority=0);
class Downloader {
    readonly HttpClient api=new(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){BaseAddress=new($"http://127.0.0.1:{Host.Port}/api/v2/"),Timeout=TimeSpan.FromSeconds(12)};
    public static string Exe=>Path.GetFullPath(@"qb\qbittorrent.exe");
    public static bool Running()=>Process.GetProcessesByName("qbittorrent").Any(p=>{try{return p.MainModule?.FileName==Exe;}catch{return false;}});
    public static void Launch(string exe,params string[] args){
        var p=new ProcessStartInfo(exe){WorkingDirectory=Path.GetDirectoryName(exe)!,UseShellExecute=false};
        foreach(var arg in args)p.ArgumentList.Add(arg);
        Process.Start(p);
    }
    async Task<string> Post(string path,Dictionary<string,string> data){
        using var resp=await api.PostAsync(path,new FormUrlEncodedContent(data));
        return await resp.EnsureSuccessStatusCode().Content.ReadAsStringAsync();
    }
    readonly SemaphoreSlim login=new(1,1);
    int session;
    public Task Connect()=>Authenticate(0);
    async Task Authenticate(int expired) {
        await login.WaitAsync();
        try{
            if(session!=expired&&Running())return;
            await Login();
            session++;
        }finally{login.Release();}
    }
    async Task Login(){
        if(!Running()){Launch(Exe); for(int i=0;i<24;i++){await Task.Delay(500);try{using var r=await api.GetAsync("app/version");break;}catch(HttpRequestException){}}}
        await Post("auth/login",new(){["username"]="mikandesk",["password"]=Feed.Secret("qb.key")});
        using var check=await api.GetAsync("app/version");
        check.EnsureSuccessStatusCode();
    }
    public static string Hashes(IEnumerable<string> hashes){
        var values=hashes.Distinct().ToArray();
        if(values.Length==0||values.Any(h=>h.Length!=40||!h.All(char.IsAsciiHexDigit)))throw new InvalidDataException();
        return string.Join('|',values);
    }
    public Task Stop(string hash)=>PauseSet([hash],true);
    public Task Prioritize(string hash)=>Post("torrents/topPrio",new(){["hashes"]=Hashes([hash])});
    public Task Start(string hash)=>PauseSet([hash],false);
    public Task PauseSet(IEnumerable<string> hashes,bool stop)=>Post("torrents/"+(stop?"stop":"start"),new(){["hashes"]=Hashes(hashes)});
    public Task RemoveLinks(IEnumerable<string> hashes)=>Post("torrents/delete",new(){["hashes"]=Hashes(hashes),["deleteFiles"]="false"});
    public async Task<string[]> Files(string hash){
        var files=await api.GetFromJsonAsync<JsonElement[]>("torrents/files?hash="+Hashes([hash]));
        return files!.Select(x=>x.GetProperty("name").GetString()!).ToArray();
    }
    // Retry read-only calls once on expiry. Never replay a mutation on a transport error.
    async Task<T?> Read<T>(string path){
        int observed=session;
        try{return await api.GetFromJsonAsync<T>(path);}
        catch(HttpRequestException ex) when(ex.StatusCode==System.Net.HttpStatusCode.Forbidden){
            await Authenticate(observed);
            return await api.GetFromJsonAsync<T>(path);
        }
    }
    public async Task<Transfer[]> List()=>await Read<Transfer[]>("torrents/info")??[];
    public async Task SetProfile(Profile target){
        async Task<bool> Matches(){
            var p=await Read<JsonElement>("app/preferences");
            return p.GetProperty("dl_limit").GetInt32()==target.Down && p.GetProperty("up_limit").GetInt32()==target.Up
                && p.GetProperty("max_active_downloads").GetInt32()==target.Jobs && p.GetProperty("max_active_torrents").GetInt32()==target.Jobs+1;
        }
        if(await Matches())return;
        var settings=new{dl_limit=target.Down,up_limit=target.Up,max_active_downloads=target.Jobs,max_active_torrents=target.Jobs+1};
        await Post("app/setPreferences",new(){["json"]=JsonSerializer.Serialize(settings)});
        if(!await Matches())throw new InvalidOperationException();
    }
    public static string Cache(string hash)=>Path.GetFullPath(@"seeds\"+Hashes([hash])+".torrent");
    public static void StoreSeed(string hash,byte[] data){
        Validate(data,hash);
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
    public async Task Add(byte[] seed,string folder,string hash,bool test=false){
        Validate(seed,hash,test);
        Directory.CreateDirectory(folder);
        if(!test)StoreSeed(hash,seed);
        using var data=new MultipartFormDataContent();
        data.Add(new ByteArrayContent(seed),"torrents",hash+".torrent");
        data.Add(new StringContent(folder),"savepath");
        data.Add(new StringContent("false"),"autoTMM");
        data.Add(new StringContent(test?"true":"false"),"stopped");
        data.Add(new StringContent(test?"MikanTest":"Mikan"),"tags");
        using var resp=await api.PostAsync("torrents/add",data);
        resp.EnsureSuccessStatusCode();
        var message=await resp.Content.ReadAsStringAsync();
        if(message.Contains("Fails"))throw new InvalidDataException();
        if(message.TrimStart().StartsWith('{') && JsonSerializer.Deserialize<JsonElement>(message).TryGetProperty("failure_count",out var failures) && failures.GetInt32()>0)throw new InvalidDataException();
        string check="torrents/info?hashes="+Hashes([hash]);
        for(int i=0;i<13;i++){
            await Task.Delay(i==0?60:i==1?140:420);
            var added=await api.GetFromJsonAsync<Transfer[]>(check);
            if(added?.Any(t=>t.hash==hash)==true)return;
        }
        throw new IOException();
    }
    public async Task Play(Transfer t){
        if(t.progress<1)throw new InvalidOperationException();
        var files=await api.GetFromJsonAsync<JsonElement[]>("torrents/files?hash="+t.hash);
        var media=files!.OrderByDescending(x=>x.GetProperty("size").GetInt64()).Select(x=>Path.GetFullPath(Path.Combine(t.save_path,x.GetProperty("name").GetString()!))).First(f=>f.StartsWith(Host.Prefix,StringComparison.OrdinalIgnoreCase)&&File.Exists(f)&&Path.GetExtension(f).ToLowerInvariant() is ".mp4" or ".mkv" or ".webm" or ".ts" or ".m4v");
        Host.Play(media);
    }
}
