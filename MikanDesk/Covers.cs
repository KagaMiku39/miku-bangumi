using System.Drawing.Imaging;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;

// Public poster pages only. No subscription tokens, cookies or arbitrary remote URLs.
static class Covers {
    const int MaxBytes=5*1024*1024;
    const long DiskBudget=300L<<20;
    static long nextSweep;
    static readonly SemaphoreSlim slots=new(5),disk=new(4);
    // Keep a small decoded working set. Each caller owns its own disposable clone.
    static readonly Dictionary<string,(Image Image,long Tick)> warm=new();
    static Image? Cached(string id){
        lock(warm){
            if(!warm.TryGetValue(id,out var hit))return null;
            warm[id]=(hit.Image,Environment.TickCount64);
            return (Image)hit.Image.Clone();
        }
    }
    static Image Remember(string id,Image image){
        lock(warm){
            if(warm.Remove(id,out var old))old.Image.Dispose();
            if(warm.Count>=36){
                var victim=warm.MinBy(x=>x.Value.Tick);
                warm.Remove(victim.Key);victim.Value.Image.Dispose();
            }
            warm[id]=((Image)image.Clone(),Environment.TickCount64);
        }
        return image;
    }
    static HttpClient PublicClient(bool proxy){
        var client=new HttpClient(new HttpClientHandler {
            AllowAutoRedirect=false,UseCookies=false,UseProxy=proxy,AutomaticDecompression=DecompressionMethods.All
        }){Timeout=TimeSpan.FromSeconds(16),MaxResponseContentBufferSize=MaxBytes};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MikanDesk/1.1");
        return client;
    }
    static readonly HttpClient direct=PublicClient(false),system=PublicClient(true);
    // Reuse a working public route for this batch of covers. Private feeds use separate clients.
    sealed record Route(HttpClient Client,string Host,bool Mirror,long Until);
    static volatile Route? recent;
    internal static void RouteWorked(HttpClient client,string host){
        if(host=="mikanime.tv"&&!Feed.PreferMirror)return;
        recent=new(client,host,Feed.PreferMirror,Environment.TickCount64+300000);
    }
    internal static IEnumerable<(HttpClient Client,string Host)> PublicRoutes(){
        var last=recent;
        var routes=Routes().ToArray();
        if(last!=null&&last.Mirror==Feed.PreferMirror&&last.Until>Environment.TickCount64)
            return routes.OrderByDescending(r=>r.Client==last.Client&&r.Host==last.Host);
        return routes;
    }
    static IEnumerable<(HttpClient Client,string Host)> Routes(){
        if(Feed.PreferMirror)yield return (direct,"mikanime.tv");
        yield return (direct,"mikanani.me");
        if(Feed.PreferMirror)yield return (system,"mikanime.tv");
        yield return (system,"mikanani.me");
    }
    internal static bool ValidCover(string path)=>Regex.IsMatch(path,@"\A/images/Bangumi/[0-9]{6}/[a-zA-Z0-9_-]{1,96}\.(?:jpe?g|png)\z");
    static readonly Dictionary<string,TaskCompletionSource> loading=new();
    public static async Task<Image?> Load(string id,string? poster=null,CancellationToken token=default){
        if(id==null||!Regex.IsMatch(id,@"\A[1-9][0-9]{0,8}\z"))return null;
        if(poster!=null&&!ValidCover(poster))return null;
        // The library and calendar may request the same poster at startup.
        // Waiters own independent clones and can cancel without stopping the producer.
        TaskCompletionSource flight;
        while(true){
            Task wait;
            lock(loading){
                if(Cached(id) is {} hit)return hit;
                if(!loading.TryGetValue(id,out var other)){
                    flight=new(TaskCreationOptions.RunContinuationsAsynchronously);
                    loading[id]=flight;break;
                }
                wait=other.Task;
            }
            await wait.WaitAsync(token).ConfigureAwait(false);
        }
        try{
            return await Task.Run(()=>Fetch(id,poster,token),token).ConfigureAwait(false);
        }catch{return null;}
        finally{lock(loading)loading.Remove(id);flight.TrySetResult();}
    }
    static async Task<Image?> Fetch(string id,string? poster,CancellationToken token){
        var dir=Directory.CreateDirectory("covers");
        if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint))return null;
        string path=Path.Combine(dir.FullName,id+".jpg");
        var file=new FileInfo(path);
        if(file.Exists && file.Attributes.HasFlag(FileAttributes.ReparsePoint))return null;
        if(file.Exists && file.Length is >0 and <=MaxBytes){
            await disk.WaitAsync(token);
            try{
                var picture=Remember(id,Decode(await File.ReadAllBytesAsync(path,token)));
                if(file.LastWriteTimeUtc<DateTime.UtcNow.AddHours(-1)&&SingleLink(path))
                    try{File.SetLastWriteTimeUtc(path,DateTime.UtcNow);}catch(IOException){}catch(UnauthorizedAccessException){}
                return picture;
            }
            catch(Exception e) when(e is IOException or ArgumentException or InvalidDataException or OutOfMemoryException){}
            finally{disk.Release();}
        }
        await slots.WaitAsync(token);
        try{return Cached(id)??await Download(id,poster,path,token);}
        finally{slots.Release();}
    }
    static async Task<Image?> Download(string id,string? poster,string path,CancellationToken token){
        var routes=PosterSources.For(id).Select(s=>(web:direct,host:s.Host,alt:(string?)s.Path))
            .Concat(PublicRoutes().Select(s=>(web:s.Client,host:s.Host,alt:(string?)null)));
        foreach(var (web,host,alt) in routes){
            token.ThrowIfCancellationRequested();
            try{
                using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(alt==null?6500:2200);
                string relative=alt??poster??await FindPoster(web,host,id,deadline.Token);
                var data=await ImageBytes(web,host,relative,deadline.Token);
                using var picture=Decode(data);
                if(alt==null)RouteWorked(web,host);
                // Cache a thumbnail, keeping in-memory and disk storage bounded even for large source files.
                string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{
                    using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write))
                        picture.Save(output,ImageFormat.Jpeg);
                    File.Move(tmp,path,true);
                    TrimDisk(new DirectoryInfo(Path.GetDirectoryName(path)!),path);
                }finally{if(File.Exists(tmp))File.Delete(tmp);}
                return Remember(id,(Image)picture.Clone());
            }catch(Exception e) when(e is HttpRequestException or OperationCanceledException or InvalidDataException or ArgumentException or IOException or OutOfMemoryException){}
        }
        return null;
    }
    static void TrimDisk(DirectoryInfo dir,string keep){
        long now=Environment.TickCount64;
        if(now<Interlocked.Read(ref nextSweep))return;
        Interlocked.Exchange(ref nextSweep,now+60000);
        Sweep(dir,keep,DiskBudget);
    }
    [StructLayout(LayoutKind.Explicit,Size=52)]
    struct HandleInfo { [FieldOffset(40)] public uint Links; }
    [DllImport("kernel32.dll")]
    static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file,out HandleInfo info);
    static bool SingleLink(string path){
        try{
            using var handle=File.OpenHandle(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            return GetFileInformationByHandle(handle,out var info)&&info.Links==1;
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    internal static void Sweep(DirectoryInfo dir,string keep,long budget){
        try{
            if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint))return;
            var files=dir.EnumerateFiles("*.jpg").Where(f=>Regex.IsMatch(f.Name,@"\A[1-9][0-9]{0,8}\.jpg\z")
                &&!f.Attributes.HasFlag(FileAttributes.ReparsePoint)).OrderByDescending(f=>f.LastWriteTimeUtc).ToList();
            long total=files.Sum(f=>f.Length);
            for(int i=files.Count-1;i>=0&&total>budget;i--){
                var file=files[i];
                if(StringComparer.OrdinalIgnoreCase.Equals(file.FullName,keep)||!SingleLink(file.FullName))continue;
                try{var length=file.Length;file.Delete();total-=length;}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static async Task<string> FindPoster(HttpClient web,string host,string id,CancellationToken cancel){
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var token=timeout.Token;
        using var result=await web.GetAsync($"https://{host}/Home/Bangumi/{id}",HttpCompletionOption.ResponseHeadersRead,token);
        result.EnsureSuccessStatusCode();
        using var stream=await result.Content.ReadAsStreamAsync(token);
        var buffer=new byte[128*1024];int bytes=0;
        // Read just the page header and hero image, not the complete release list.
        while(bytes<buffer.Length){
            int length=await stream.ReadAsync(buffer.AsMemory(bytes,Math.Min(8192,buffer.Length-bytes)),token);
            if(length==0)break;
            bytes+=length;
            var m=Regex.Match(Encoding.UTF8.GetString(buffer,0,bytes),@"(?i)/images/Bangumi/\d{6}/[0-9a-z_-]{1,96}\.(?:jpe?g|png)(?=[?'"")\s])");
            if(m.Success)return m.Value;
        }
        throw new InvalidDataException();
    }
    static async Task<byte[]> ImageBytes(HttpClient web,string host,string relative,CancellationToken cancel){
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var token=timeout.Token;
        using var result=await web.GetAsync("https://"+host+relative,HttpCompletionOption.ResponseHeadersRead,token);
        result.EnsureSuccessStatusCode();
        if(result.Content.Headers.ContentLength>MaxBytes)throw new InvalidDataException();
        using var stream=await result.Content.ReadAsStreamAsync(token);
        using var bytes=new MemoryStream();var buffer=new byte[32768];
        while(true){
            int n=await stream.ReadAsync(buffer,token);
            if(n==0)return bytes.ToArray();
            if(bytes.Length+n>MaxBytes)throw new InvalidDataException();
            bytes.Write(buffer,0,n);
        }
    }
    internal static Bitmap Decode(byte[] bytes){
        if(bytes.Length<12 || !(bytes[0]==255&&bytes[1]==216 || bytes[0]==137&&bytes[1]==80&&bytes[2]==78&&bytes[3]==71))
            throw new InvalidDataException();
        using var stream=new MemoryStream(bytes,false);
        using var source=Image.FromStream(stream,false,false);
        if(source.Width<40 || source.Height<40 || (long)source.Width*source.Height>24000000L)throw new InvalidDataException();
        double scale=Math.Min(1.0,Math.Min(360d/source.Width,520d/source.Height));
        return new Bitmap(source,new Size((int)Math.Round(source.Width*scale),(int)Math.Round(source.Height*scale)));
    }
}
