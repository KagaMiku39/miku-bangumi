using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

record SubtitleEntry(string Source,string Url,string Suffix,int Size);
sealed class SubtitleCatalog {
    internal record Source(string Name,string Repository,string Branch);
    internal static readonly Source Sweet=new("SweetSub","SweetSub/SweetSub","master");
    internal static readonly Source Kitauji=new("北宇治字幕组","Kitauji-Sub/Subtitles","main");
    static readonly HttpClient http=new(new SocketsHttpHandler{
        AllowAutoRedirect=false,UseCookies=false,ConnectTimeout=TimeSpan.FromSeconds(5),
        AutomaticDecompression=System.Net.DecompressionMethods.All
    }){Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=4<<20};
    static SubtitleCatalog()=>http.DefaultRequestHeaders.UserAgent.ParseAdd("MikuBangumi/0.3.9");
    readonly Dictionary<Source,(long Until,Dictionary<string,SubtitleEntry> Entries)> cache=new();
    static readonly StringComparer Compare=StringComparer.OrdinalIgnoreCase;

    // Query by provider only. Filenames, paths and the user's library never leave the machine.
    internal static Source? Provider(string stem){
        if(!stem.StartsWith('[')||stem.IndexOf(']') is not (>1 and <90))return null;
        var group=stem[1..stem.IndexOf(']')].Split('&',StringSplitOptions.TrimEntries);
        return group.Contains("SweetSub",Compare)?Sweet:group.Contains("KitaujiSub",Compare)?Kitauji:null;
    }
    internal static Dictionary<string,SubtitleEntry> Parse(Source source,byte[] catalog){
        using var doc=JsonDocument.Parse(catalog);
        var root=doc.RootElement;
        if(root.GetProperty("truncated").GetBoolean()||
            root.GetProperty("sha").GetString() is not string revision||revision.Length!=40||!revision.All(char.IsAsciiHexDigit))
            throw new InvalidDataException();
        Dictionary<string,SubtitleEntry> entries=new(Compare);
        HashSet<string> ambiguous=new(Compare);
        foreach(var node in root.GetProperty("tree").EnumerateArray()){
            if(node.GetProperty("type").GetString()!="blob"||node.GetProperty("mode").GetString()!="100644"||
                node.GetProperty("path").GetString() is not string path||path.Length>512||path.Contains('\\')||
                !node.GetProperty("size").TryGetInt32(out int size)||size is <64 or >4*1024*1024)continue;
            string[] parts=path.Split('/');
            if(parts.Any(p=>p is "" or "." or ".."||p.Any(char.IsControl)))continue;
            string file=parts[^1];
            string suffix=file.EndsWith(".chs.ass",StringComparison.OrdinalIgnoreCase)?".chs.ass":
                file.EndsWith(".cht.ass",StringComparison.OrdinalIgnoreCase)?".cht.ass":"";
            if(suffix==""||Provider(file[..^suffix.Length])!=source)continue;
            var url=$"https://raw.githubusercontent.com/{source.Repository}/{revision}/"+
                string.Join("/",parts.Select(Uri.EscapeDataString));
            if(!entries.TryAdd(file,new(source.Name,url,suffix,size)))ambiguous.Add(file);
        }
        foreach(string file in ambiguous)entries.Remove(file);
        return entries;
    }
    internal async Task<SubtitleEntry?> Find(string stem,CancellationToken token){
        var source=Provider(stem);
        if(source==null)return null;
        if(!cache.TryGetValue(source,out var hit)||hit.Until<Environment.TickCount64){
            var url=$"https://api.github.com/repos/{source.Repository}/git/trees/{source.Branch}?recursive=1";
            var data=await http.GetByteArrayAsync(url,token).ConfigureAwait(false);
            var entries=await Task.Run(()=>Parse(source,data),token).ConfigureAwait(false);
            cache[source]=hit=(Environment.TickCount64+3600000,entries);
        }
        return hit.Entries.GetValueOrDefault(stem+".chs.ass")??hit.Entries.GetValueOrDefault(stem+".cht.ass");
    }
    internal static bool HasSidecar(string video){
        var stem=Path.GetFileNameWithoutExtension(video);
        return Directory.EnumerateFiles(Path.GetDirectoryName(video)!).Any(path=>{
            var name=Path.GetFileName(path);
            if(!name.StartsWith(stem+".",StringComparison.OrdinalIgnoreCase))return false;
            return Path.GetExtension(path).ToLowerInvariant() is ".ass" or ".srt" or ".ssa" or ".sub" or ".idx" or ".vtt" or ".sup";
        });
    }
    internal static async Task Save(string video,SubtitleEntry entry,byte[] data,CancellationToken token){
        if(data.Length!=entry.Size||data.Length>4<<20||entry.Suffix is not (".chs.ass" or ".cht.ass"))throw new InvalidDataException();
        string text=new UTF8Encoding(false,true).GetString(data).TrimStart('\uFEFF');
        if(!text.StartsWith("[Script Info]",StringComparison.OrdinalIgnoreCase)||text.Contains('\0')||
            !text.Contains("[Events]",StringComparison.OrdinalIgnoreCase)||!text.Contains("\nDialogue:",StringComparison.OrdinalIgnoreCase)||
            Regex.IsMatch(text,@"(?im)^\s*\[(fonts|graphics)\]"))throw new InvalidDataException();
        var folder=Path.GetDirectoryName(video)!;
        string dest=Path.Combine(folder,Path.GetFileNameWithoutExtension(video)+entry.Suffix);
        if(!File.Exists(video)||HasSidecar(video))throw new IOException();
        string temp=Path.Combine(folder,".miku-"+Guid.NewGuid().ToString("N")+".tmp");
        bool created=false;
        try{
            await using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true)){
                created=true;
                await file.WriteAsync(data,token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            if(!File.Exists(video)||HasSidecar(video))throw new IOException();
            File.Move(temp,dest,false);
            created=false;
        }finally{if(created)File.Delete(temp);}
    }
    internal static async Task Download(string video,SubtitleEntry entry,CancellationToken token){
        var data=await http.GetByteArrayAsync(entry.Url,token).ConfigureAwait(false);
        await Save(video,entry,data,token).ConfigureAwait(false);
    }
}
