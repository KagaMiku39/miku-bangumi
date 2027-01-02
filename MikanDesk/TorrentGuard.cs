using System.Globalization;
using System.Security.Cryptography;
using System.Text;

// Check metadata before forwarding it to any client. Only the original "info" bytes
// count toward the expected v1 hash. Names may have both legacy and UTF-8 variants.
static class TorrentGuard {
    const int MaxMetadata=6*1024*1024, MaxFiles=1024;
    const long MaxBytes=16L<<30;
    static readonly UTF8Encoding Utf8=new(false,true);
    static readonly HashSet<string> Reserved=new(StringComparer.OrdinalIgnoreCase){
        "CON","PRN","AUX","NUL","CLOCK$","CONIN$","CONOUT$"
    };
    static void Require(bool ok){if(!ok)throw new InvalidDataException("种子结构、大小或文件名不符合要求。");}
    public static void Validate(byte[] data,string hash,bool test=false)=>Inspect(data,hash,test);

    // Binary strings such as "pieces" are kept as slices. There is no reason to
    // allocate text for them. Latin1 is a one-to-one mapping for dictionary keys.
    sealed class Item(char tag,int start){
        public readonly char Tag=tag;
        public readonly int Start=start;
        public int End;
        public ReadOnlyMemory<byte> Bytes;
        public long Number;
        public List<Item>? List;
        public Dictionary<string,Item>? Dict;
        public Item? Find(string key)=>Dict?.GetValueOrDefault(key);
        public Item Get(string key)=>Find(key)??throw new InvalidDataException("种子缺少必要字段。");
        public long Integer(){Require(Tag=='i');return Number;}
        public string Text(Encoding encoding){
            Require(Tag=='s'&&Bytes.Length<=1024);
            return encoding.GetString(Bytes.Span);
        }
    }

    sealed class Reader(byte[] data){
        int pos,items;
        char Peek(){Require(pos<data.Length);return (char)data[pos];}
        ReadOnlyMemory<byte> ReadString(){
            int n=0,start=pos;
            while(char.IsAsciiDigit(Peek())){
                Require(n<=MaxMetadata && (pos==start||data[start]!='0'));
                n=n*10+data[pos++]-'0';
            }
            Require(pos>start&&Peek()==':'&&n<=data.Length-pos-1);
            pos++;
            var bytes=data.AsMemory(pos,n);
            pos+=n;
            return bytes;
        }
        public Item Read(int depth=0){
            Require(depth<24 && ++items<=32000);
            char tag=Peek();
            var result=new Item(char.IsAsciiDigit(tag)?'s':tag,pos);
            if(result.Tag=='s')result.Bytes=ReadString();
            else{
                pos++;
                switch(tag){
                    case 'd':
                        result.Dict=new(StringComparer.Ordinal);
                        while(Peek()!='e'){
                            var raw=ReadString();
                            Require(raw.Length<=1024);
                            string key=Encoding.Latin1.GetString(raw.Span);
                            Require(result.Dict.TryAdd(key,Read(depth+1)));
                        }
                        break;
                    case 'l':
                        result.List=new();
                        while(Peek()!='e')result.List.Add(Read(depth+1));
                        break;
                    case 'i':
                        int start=pos;
                        if(Peek()=='-')pos++;
                        int digits=pos;
                        while(char.IsAsciiDigit(Peek())){Require(pos-start<20);pos++;}
                        Require(pos>digits && (data[digits]!='0'||pos-start==1));
                        Require(long.TryParse(data.AsSpan(start,pos-start),NumberStyles.AllowLeadingSign,
                            CultureInfo.InvariantCulture,out result.Number));
                        break;
                    default:throw new InvalidDataException("无法识别种子元数据。");
                }
                Require(Peek()=='e');pos++;
            }
            result.End=pos;
            return result;
        }
    }

    static string Component(string name){
        Require(name.Length is >0 and <=255 && name[^1] is not ('.' or ' ') && !string.IsNullOrWhiteSpace(name));
        Require(name.IndexOfAny("<>:\"/\\|?*".ToCharArray())<0);
        Require(!name.Any(c=>char.IsControl(c)||c is >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069'));
        string stem=name.Split('.')[0].TrimEnd(' ').Normalize(NormalizationForm.FormKC);
        Require(!Reserved.Contains(stem));
        Require(!(stem.Length==4 && char.IsAsciiDigit(stem[3]) &&
            (stem.StartsWith("COM",StringComparison.OrdinalIgnoreCase)||stem.StartsWith("LPT",StringComparison.OrdinalIgnoreCase))));
        return name;
    }
    static bool Video(string leaf,bool test){
        string ext=Path.GetExtension(leaf).ToLowerInvariant();
        if(ext is ".mp4" or ".mkv" or ".webm" or ".m4v" or ".ts" || (test&&ext==".iso"))return true;
        Require(ext is ".ass" or ".ssa" or ".srt" or ".sub" or ".idx" or ".vtt" or ".sup"
            or ".txt" or ".ttf" or ".otf" or ".ttc" or ".jpg" or ".jpeg" or ".png" or ".webp" or ".nfo"
            or ".flac" or ".mka" or ".aac" or ".m4a" or ".ac3" or ".dts" or ".mp3");
        return false;
    }
    static bool Attributes(Item file){
        string attrs=file.Find("attr")?.Text(Utf8)??"";
        Require(file.Find("symlink path")==null && attrs.All(c=>c is 'p' or 'h'));
        return attrs.Contains('p');
    }
    static Encoding NameEncoding(Item root){
        string? name=root.Find("encoding")?.Text(Utf8).ToLowerInvariant().Trim();
        int page=name switch{
            "gb2312" or "gbk" or "cp936"=>936, "gb18030"=>54936, "big5"=>950,
            "shift_jis" or "shift-jis" or "cp932"=>932, _=>0
        };
        if(page==0)return Utf8;
        return CodePagesEncodingProvider.Instance.GetEncoding(page,EncoderFallback.ExceptionFallback,
            DecoderFallback.ExceptionFallback)??throw new InvalidDataException();
    }
    internal static bool FontArchive(string path)=>path.EndsWith("[Fonts].zip",StringComparison.OrdinalIgnoreCase);
    sealed class Layout(bool selective){
        public readonly Dictionary<string,long> Files=new(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> dirs=new(StringComparer.OrdinalIgnoreCase);
        public bool HasVideo;
        public void Add(string path,long size,bool test){
            Require(path.Length<=1024 && Files.Count<MaxFiles);
            var key=path.Normalize(NormalizationForm.FormC);
            Require(!dirs.Contains(key)&&Files.TryAdd(key,size));
            for(int i=key.IndexOf('/');i>=0;i=key.IndexOf('/',i+1)){
                var dir=key[..i];
                Require(!Files.ContainsKey(dir));
                dirs.Add(dir);
            }
            if(selective&&FontArchive(key)&&size<=32L<<20)return;
            if(Video(key,test)&&size>0)HasVideo=true;
        }
    }

    static (long Size,string[] Files) ReadInfo(Item root,Item info,bool test,bool selective){
        Require(!Attributes(info));
        var normal=NameEncoding(root);
        var name=Component(info.Get("name").Text(normal));
        var preferred=Component(info.Find("name.utf-8")?.Text(Utf8)??name);
        var original=new Layout(selective);
        var chosen=new Layout(selective);
        long sum=0;
        long Length(Item item){
            long n=item.Get("length").Integer();
            Require(n>=0 && n<=MaxBytes-sum);
            sum+=n;
            return n;
        }
        if(info.Find("files") is Item files){
            Require(info.Find("length")==null && files.Tag=='l' && files.List!.Count is >0 and <=MaxFiles);
            foreach(var file in files.List!){
                long size=Length(file);
                bool padding=Attributes(file);
                string[] PathParts(Item path,Encoding encoding){
                    Require(path.Tag=='l' && path.List!.Count is >0 and <=16);
                    return path.List!.Select(x=>Component(x.Text(encoding))).ToArray();
                }
                var parts=PathParts(file.Get("path"),normal);
                var alt=file.Find("path.utf-8") is Item utf ? PathParts(utf,Utf8) : parts;
                Require(parts.Length==alt.Length);
                if(padding){
                    // BEP 47 padding is virtual and may occur multiple times at equal lengths.
                    Require(parts.Length==2 && parts[0]==".pad" && parts[1]==size.ToString(CultureInfo.InvariantCulture)
                        && parts.SequenceEqual(alt));
                    continue;
                }
                Require(parts[0]!=".pad"&&alt[0]!=".pad");
                Require(FontArchive(parts[^1])==FontArchive(alt[^1]));
                original.Add(name+"/"+string.Join('/',parts),size,test);
                chosen.Add(preferred+"/"+string.Join('/',alt),size,test);
            }
        }else{
            long size=Length(info);
            original.Add(name,size,test);chosen.Add(preferred,size,test);
        }
        Require(original.HasVideo&&chosen.HasVideo);
        long pieceLength=info.Get("piece length").Integer();
        var pieces=info.Get("pieces");
        Require(pieceLength>0 && pieceLength<=MaxBytes && pieces.Tag=='s' &&
            pieces.Bytes.Length==((sum-1)/pieceLength+1)*20);
        // Hybrid torrents may supply a second, alternate filename tree to modern clients.
        if(info.Find("file tree")!=null || info.Find("meta version")!=null){
            Require(info.Get("meta version").Integer()==2);
            var layout=new Layout(selective);
            void Walk(Item node,string path,int depth){
                Require(depth<=17 && node.Dict is {Count:>0});
                foreach(var (key,value) in node.Dict!){
                    if(key.Length==0){
                        Require(node.Dict.Count==1 && depth>0 && !Attributes(value));
                        long size=value.Get("length").Integer();
                        Require(chosen.Files.TryGetValue(path.Normalize(),out var expected) && expected==size);
                        layout.Add(path,size,test);
                    }else{
                        string component=Component(Utf8.GetString(Encoding.Latin1.GetBytes(key)));
                        Walk(value,path.Length==0?component:path+"/"+component,depth+1);
                    }
                }
            }
            Walk(info.Get("file tree"),info.Find("files")==null?"":preferred,0);
            Require(layout.Files.Count==chosen.Files.Count);
        }
        return (sum,chosen.Files.Keys.ToArray());
    }
    // Both the validated cache and the qB export may have discovery data from
    // a different source. Rebind only the outer dictionary, preserving info bytes.
    internal static byte[] ManualSeed(byte[] data,string[] trackers){
        Require(data.Length<=MaxMetadata);
        var root=new Reader(data).Read();
        Require(root.End==data.Length);
        var info=root.Get("info");
        using var result=new MemoryStream();
        void Write(string text)=>result.Write(Encoding.ASCII.GetBytes(text));
        Write("d");
        if(trackers.Length>0&&info.Find("private") is null or {Tag:'i',Number:0}){
            Write($"8:announce{trackers[0].Length}:{trackers[0]}13:announce-listl");
            foreach(var tr in trackers)Write($"l{tr.Length}:{tr}e");
            Write("e");
        }
        foreach(var key in new[]{"encoding","info","piece layers"}){
            if(root.Find(key) is not {} item)continue;
            Write($"{key.Length}:{key}");
            result.Write(data,item.Start,item.End-item.Start);
        }
        Write("e");
        Require(result.Length<=MaxMetadata);
        return result.ToArray();
    }
    internal static (string Hash,string[] Files) Local(byte[] data){
        Require(data is {Length:>0 and <=MaxMetadata});
        var info=new Reader(data).Read().Get("info");
        var hash=Convert.ToHexStringLower(SHA1.HashData(data.AsSpan(info.Start,info.End-info.Start)));
        return (hash,Inspect(data,hash).Files);
    }
    public static (long Size,string[] Files) Inspect(byte[] data,string hash,bool test=false,bool selective=false){
        Require(data is { Length:>0 and <=MaxMetadata } && hash is {Length:40});
        try{
            var root=new Reader(data).Read();
            Require(root.Tag=='d' && root.End==data.Length);
            var info=root.Get("info");
            Require(info.Tag=='d');
            string digest=Convert.ToHexStringLower(SHA1.HashData(data.AsSpan(info.Start,info.End-info.Start)));
            if(!digest.Equals(hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("种子哈希与订阅记录不一致。");
            return ReadInfo(root,info,test,selective);
        }catch(ArgumentException ex){
            throw new InvalidDataException("种子名称编码无效。",ex);
        }
    }
}
