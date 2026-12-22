using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

record SubtitleEntry(string Source,string Url,string Suffix,int Size,bool Bilingual=false,bool Cross=false){
    internal string Language=>(Suffix,Bilingual) switch{
        (".chs.ass",true)=>"简日",(".cht.ass",true)=>"繁日",(".chs.ass",_)=>"简中",_=>"繁中"};
}
sealed class SubtitleCatalog {
    internal record Source(string Name,string Repository,string Branch);
    internal static readonly Source Sweet=new("SweetSub","SweetSub/SweetSub","master");
    internal static readonly Source Kitauji=new("北宇治字幕组","Kitauji-Sub/Subtitles","main");
    internal static readonly Source GreenTea=new("绿茶字幕组","Studio-Green-Tea/Studio-GreenTea-Subtitle-Storage","HEAD");
    internal static readonly Source Haruhana=new("Haruhana","HaruhanaSub/Haruhana-Storage","HEAD");
    internal static readonly Source Mir=new("喵萌奶茶屋 MIR","WingRises/Nekomoekissaten-MIR-Subs","HEAD");
    internal static readonly Source Billion=new("Billion Meta Lab","microseventh/BillionMetaLab_AssSubs","HEAD");
    internal static readonly Source Seishou=new("圣翔燃料生产科","EastonYuu/Seishou-Combustifac_Subtitles","HEAD");
    static readonly Source[] Sources=[Sweet,Kitauji,GreenTea,Haruhana,Mir,Billion,Seishou];
    // Map only explicit Chinese language tags. Reject Japanese-only, fonts and archives.
    static readonly Dictionary<string,(string Suffix,bool Dual)> Languages=new(StringComparer.OrdinalIgnoreCase){
        ["chs"]=(".chs.ass",false),["sc"]=(".chs.ass",false),["cht"]=(".cht.ass",false),["tc"]=(".cht.ass",false),
        ["chs&jpn"]=(".chs.ass",true),["cht&jpn"]=(".cht.ass",true),
        ["jpsc"]=(".chs.ass",true),["chs_jpn"]=(".chs.ass",true),["jptc"]=(".cht.ass",true),["cht_jpn"]=(".cht.ass",true)
    };
    static readonly HttpClient http=new(new SiteGate(new SocketsHttpHandler{
        AllowAutoRedirect=false,UseCookies=false,ConnectTimeout=TimeSpan.FromSeconds(5),
        AutomaticDecompression=System.Net.DecompressionMethods.All
    })){Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=4<<20};
    static SubtitleCatalog()=>http.DefaultRequestHeaders.UserAgent.ParseAdd("MikuBangumi/0.4.0");
    readonly Dictionary<Source,(long Until,Dictionary<string,SubtitleEntry> Entries)> cache=new();
    static readonly StringComparer Compare=StringComparer.OrdinalIgnoreCase;

    // Query by provider only. Filenames, paths and the user's library never leave the machine.
    internal static Source? Provider(string stem){
        if(!stem.StartsWith('[')||stem.IndexOf(']') is not (>1 and <90))return null;
        var group=stem[1..stem.IndexOf(']')].Split('&',StringSplitOptions.TrimEntries);
        return group.Contains("SweetSub",Compare)?Sweet:group.Contains("KitaujiSub",Compare)?Kitauji:
            group.Contains("Studio GreenTea",Compare)?GreenTea:group.Contains("Haruhana",Compare)?Haruhana:
            group.Contains("Nekomoe kissaten",Compare)?Mir:group.Contains("Billion Meta Lab",Compare)?Billion:
            group.Contains("Seishou Combustifac",Compare)?Seishou:null;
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
            if(!file.EndsWith(".ass",StringComparison.OrdinalIgnoreCase)||file.Length<10)continue;
            int dot=file.LastIndexOf('.',file.Length-5);
            if(source==Billion&&dot>0&&Regex.IsMatch(file[..dot],@"^\d{1,3}$")&&parts.Length>=2){
                int parent=parts[^2] is "简日双语" or "繁日雙語" or "简体字幕" or "繁體字幕"?3:2;
                if(parts.Length<parent)continue;
                file="[Billion Meta Lab] "+parts[^parent]+" - "+file;
                dot=file.LastIndexOf('.',file.Length-5);
            }
            if(dot<1||!Languages.TryGetValue(file[(dot+1)..^4],out var language)||Provider(file[..dot])!=source)continue;
            // chs/sc and chs_jpn/jpsc normalize to a language, not a different episode.
            string key=file[..dot]+language.Suffix;
            var url=$"https://raw.githubusercontent.com/{source.Repository}/{revision}/"+
                string.Join("/",parts.Select(Uri.EscapeDataString));
            if(!entries.TryAdd(key,new(source.Name,url,language.Suffix,size,language.Dual)))ambiguous.Add(key);
        }
        foreach(string file in ambiguous)entries.Remove(file);
        return entries;
    }
    static readonly Regex Episode=new(@"^\s*(?:\[[^\]]+\]\s*)?(?<name>.+?)(?:\s*(?:Season\s*|S)(?<season>\d{1,2}))?(?:\s*[-–]\s*|\s*\[\s*|\s+|E)(?<ep>\d{1,3})(?:v\d+)?\]?(?:\s*(?:\[[^\]]+\]|\([^)]+\)))*\s*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(150));
    internal static (string Name,int Season,int Number)? Key(string stem){
        // A numeric series name is ambiguous with a range. Only accept the
        // known title when separated by whitespace and a full episode delimiter.
        if(stem.Length>512)return null;
        var eightySix=Regex.Match(stem,@"^\s*(?:\[[^\]]+\]\s*)?86\s+[-–]\s+(?<n>\d{1,2})(?:v\d+)?(?:\s*\[(?:\d{3,4}p|[0-9a-f]{8})\])*\s*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        if(eightySix.Success&&int.TryParse(eightySix.Groups["n"].Value,out int ep)&&ep is >=1 and <=23)return ("86",1,ep);
        if(Regex.IsMatch(stem,@"(?i)\b(?:NCOP|NCED|OVA|OAD|SP|Specials?|PV|OP|ED)\d*\b|\b\d+\s*[-~]\s*\d+"))return null;
        var m=Episode.Match(stem);
        if(!m.Success)return null;
        string title=string.Concat(m.Groups["name"].Value.Normalize().Where(char.IsLetterOrDigit)).ToUpperInvariant();
        if(title.Length<3||!int.TryParse(m.Groups["ep"].Value,out int number)||number<1)return null;
        return (title,int.TryParse(m.Groups["season"].Value,out int season)?season:1,number);
    }
    readonly Dictionary<Source,Task<Dictionary<string,SubtitleEntry>>> pending=new();
    Task<Dictionary<string,SubtitleEntry>> Index(Source source,CancellationToken token){
        token.ThrowIfCancellationRequested();
        lock(cache){
            if(cache.TryGetValue(source,out var hit)&&hit.Until>=Environment.TickCount64)return Task.FromResult(hit.Entries);
            if(!pending.TryGetValue(source,out var task)){
                task=ReadIndex(source);
                if(!task.IsCompleted)pending[source]=task;
            }
            return task.WaitAsync(token);
        }
    }
    async Task<Dictionary<string,SubtitleEntry>> ReadIndex(Source source){
        // Multiple subscriptions share one public tree request. Cancelling a
        // search stops that caller alone. HttpClient bounds the shared request.
        var token=CancellationToken.None;
        try{
            var url=$"https://api.github.com/repos/{source.Repository}/git/trees/{source.Branch}?recursive=1";
            var data=await http.GetByteArrayAsync(url,token).ConfigureAwait(false);
            var entries=await Task.Run(()=>Parse(source,data),token).ConfigureAwait(false);
            lock(cache)cache[source]=(Environment.TickCount64+3600000,entries);
            return entries;
        }catch(Exception e)when(e is HttpRequestException or IOException or InvalidDataException or JsonException or KeyNotFoundException or InvalidOperationException or OperationCanceledException){
            lock(cache)cache[source]=(Environment.TickCount64+60000,new());
            return new();
        }finally{lock(cache)pending.Remove(source);}
    }
    internal static SubtitleEntry? Choose(string stem,IEnumerable<KeyValuePair<string,SubtitleEntry>> rows){
        var key=Key(stem);
        if(key==null)return null;
        return rows.Where(row=>Key(row.Key[..^row.Value.Suffix.Length])==key)
            .OrderBy(row=>row.Value.Suffix!=".chs.ass").ThenBy(row=>row.Key,StringComparer.Ordinal)
            .Select(row=>row.Value with{Cross=true}).FirstOrDefault();
    }
    internal async Task<SubtitleEntry?> Find(string stem,CancellationToken token){
        if(Provider(stem) is {} source){
            var entries=await Index(source,token).ConfigureAwait(false);
            var exact=entries.GetValueOrDefault(stem+".chs.ass")??entries.GetValueOrDefault(stem+".cht.ass");
            if(exact!=null)return exact;
        }
        if(Key(stem)==null)return null;
        var groups=await Task.WhenAll(Sources.Select(x=>Index(x,token))).ConfigureAwait(false);
        return await Task.Run(()=>Choose(stem,groups.SelectMany(x=>x)),token).ConfigureAwait(false);
    }
    static readonly string[] References=[".en.srt",".eng.srt",".ja.srt",".jpn.srt",".en.ass",".eng.ass",".ja.ass",".jpn.ass"];
    internal static bool HasSidecar(string video){
        var stem=Path.GetFileNameWithoutExtension(video);
        return Directory.EnumerateFiles(Path.GetDirectoryName(video)!).Any(path=>{
            var name=Path.GetFileName(path);
            if(!name.StartsWith(stem+".",StringComparison.OrdinalIgnoreCase))return false;
            if(References.Contains(name[stem.Length..],Compare))return false;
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
    internal record Prepared(SubtitleEntry Entry,byte[] Data,Timing.Match? Fit,bool Verified);
    internal static Prepared Align(string video,SubtitleEntry entry,byte[] data,CancellationToken token){
        if(data.Length!=entry.Size)throw new InvalidDataException();
        if(!entry.Cross)return new(entry,data,null,true);
        var input=Timing.Onsets(new UTF8Encoding(false,true).GetString(data));
        var tracks=new List<int[]>();
        foreach(var suffix in References){
            string path=Path.ChangeExtension(video,suffix);
            if(!File.Exists(path)||File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))continue;
            try{tracks.Add(Timing.Read(path));}
            catch(Exception ex)when(ex is IOException or InvalidDataException or ArgumentException or FormatException or OverflowException){}
        }
        if(Path.GetExtension(video).Equals(".mkv",StringComparison.OrdinalIgnoreCase)){
            try{tracks.AddRange(Matroska.Tracks(video,token));}
            catch(Exception ex)when(ex is IOException or InvalidDataException or OverflowException){}
        }
        var matches=tracks.Select(t=>Timing.Compare(input,t)).OfType<Timing.Match>()
            .OrderByDescending(m=>m.Reliable).ThenByDescending(m=>m.Coverage).ToArray();
        var fit=matches.FirstOrDefault();
        if(fit is not {Reliable:true,Scale:1}||matches.Any(m=>m.Reliable&&(m.Scale!=1||Math.Abs(m.ShiftMs-fit.ShiftMs)>250)))
            return new(entry,data,fit,false);
        try{
            if(Math.Abs(fit.ShiftMs)>=50)data=Timing.Shift(data,(int)Math.Round(fit.ShiftMs/10d)*10);
            return new(entry with{Size=data.Length},data,fit,true);
        }catch(InvalidDataException){return new(entry,data,fit,false);}
    }
    internal static Task<byte[]> Fetch(SubtitleEntry entry,CancellationToken token)=>http.GetByteArrayAsync(entry.Url,token);
    internal static Prepared AlignWithSpeech(string video,SubtitleEntry entry,byte[] data,CancellationToken token){
        var track=Align(video,entry,data,token);
        if(!entry.Cross)return track;
        try{
            var speech=Timing.Speech(video,token);
            var voice=Timing.VoiceFit(speech,data,token);
            token.ThrowIfCancellationRequested();
            var prepared=ConfirmSpeech(track,voice);
            Sync.Note($"人声对轴 · {(prepared.Verified?"通过":"待确认")} · 声音 {voice?.ShiftMs} ms · 参考 {track.Fit?.ShiftMs} ms · {voice?.Segments}/6 段");
            return prepared;
        }catch(Exception ex)when(ex is not OperationCanceledException and not OutOfMemoryException){
            Sync.Note("人声检测不可用 · "+ex.GetType().Name);
            return track;
        }
    }
    internal static Prepared ConfirmSpeech(Prepared track,Timing.SpeechFit? voice){
        if(voice==null)return track;
        // Dialogue often leads the voice by a fraction of a second. Never
        // retime a good track only because of that lead or VAD latency.
        if(voice.Score>=.30&&voice.Segments>=5&&voice.Spread>256)return track with{Verified=false};
        if(!voice.Reliable)return track;
        int offset=voice.ShiftMs-160;
        if(track.Verified)return track with{Verified=Math.Abs(track.Fit!.ShiftMs-offset)<=300};
        // Reject conflicting reliable tracks and non-unit frame rates. A poor
        // cross-language split can still be rescued by independent voice evidence.
        if(track.Fit is {Reliable:true}||track.Fit is {Coverage:>=.55} fit&&
            (fit.Scale!=1||Math.Abs(fit.ShiftMs-offset)>300))return track;
        try{
            var bytes=Math.Abs(offset)<150?track.Data:Timing.Shift(track.Data,(int)Math.Round(offset/10d)*10);
            return new(track.Entry with{Size=bytes.Length},bytes,track.Fit,true);
        }catch(InvalidDataException){return track;}
    }
    internal static async Task<Prepared> Prepare(string video,SubtitleEntry entry,CancellationToken token){
        var data=await Fetch(entry,token).ConfigureAwait(false);
        return await Task.Run(()=>AlignWithSpeech(video,entry,data,token),token).ConfigureAwait(false);
    }
}
