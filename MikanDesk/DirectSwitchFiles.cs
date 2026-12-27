using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

// The journal is deliberately independent of state.json and its backup.
// Tokens are append-only. Even a crash between reservation and Add burns the attempt.
sealed class DirectSwitchFiles(string journal){
    static string Canon(string path){
        if(!Path.IsPathFullyQualified(path))throw new InvalidDataException("下载路径无效");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }
    internal static bool Same(string left,string right)=>StringComparer.OrdinalIgnoreCase.Equals(Canon(left),Canon(right));
    internal static bool Overlaps(string left,string right){
        if(string.IsNullOrEmpty(right))return false;
        string a=Canon(left)+Path.DirectorySeparatorChar,b=Canon(right)+Path.DirectorySeparatorChar;
        return a.StartsWith(b,StringComparison.OrdinalIgnoreCase)||b.StartsWith(a,StringComparison.OrdinalIgnoreCase);
    }
    static void CheckTree(string path){
        for(DirectoryInfo? dir=new(Canon(path));dir!=null;dir=dir.Parent)
            if(!dir.Exists||dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("目录不存在或含重解析点");
    }
    static string Hash(string hash)=>Downloader.Hashes([hash]).ToLowerInvariant();
    static string Episode(Job job){
        if(!Regex.IsMatch(job.Key,@"\A[0-9]{1,12}-[1-9][0-9]*\z")||!job.Key.EndsWith("-"+job.Episode,StringComparison.Ordinal))
            throw new InvalidDataException("集号无效");
        return job.Key;
    }
    string Token(string name)=>Path.Combine(journal,name);
    static bool Exists(string path){
        try{File.GetAttributes(path);return true;}
        catch(FileNotFoundException){return false;}
        catch(DirectoryNotFoundException){return false;}
    }
    void Create(string name,string value){
        Directory.CreateDirectory(journal);
        CheckTree(journal);
        using var file=new FileStream(Token(name),FileMode.CreateNew,FileAccess.Write,FileShare.None);
        file.Write(System.Text.Encoding.UTF8.GetBytes(value));
        file.Flush(true);
    }
    static string Marker(Job job,int attempt)=>attempt switch{
        1=>Episode(job)+".once",2 or 3=>Episode(job)+"."+attempt+".once",_=>throw new InvalidDataException()
    };
    internal bool Attempted(Job job,int attempt=1)=>Exists(Token(Marker(job,attempt)));
    internal bool Used(string hash)=>Exists(Token(Hash(hash)+".candidate"))||Exists(Token(Hash(hash)+".original"));
    readonly HashSet<string> positive=new(StringComparer.OrdinalIgnoreCase);
    internal bool HadData(string hash)=>positive.Contains(hash)||Exists(Token(Hash(hash)+".data"));
    internal void RememberData(string hash){
        if(!positive.Add(hash))return;
        string name=Hash(hash)+".data";
        if(!Exists(Token(name)))Create(name,"1");
    }
    internal void Reserve(DirectSwitch change){
        Job old=change.OldJob,next=change.NewJob;
        string key=Episode(old);
        Create(Marker(old,change.Attempt),Hash(old.Hash)+" "+Hash(next.Hash));
        Create(Hash(next.Hash)+".candidate",key);
        if(!Exists(Token(Hash(old.Hash)+".original")))Create(Hash(old.Hash)+".original",key);
    }
    internal bool Matches(DirectSwitch change){
        try{
            CheckTree(journal);
            var old=change.OldJob;
            return File.ReadAllText(Token(Marker(old,change.Attempt)))==Hash(old.Hash)+" "+Hash(change.NewJob.Hash);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){return false;}
    }
    internal static string Folder(string root,Job old,string hash){
        CheckTree(root);CheckTree(old.Folder);
        if(!Same(Path.GetDirectoryName(Canon(old.Folder))!,root))throw new IOException("旧任务已移出下载目录");
        string folder=Path.Combine(Canon(root),$"B0-{Episode(old)}-{Hash(hash)}");
        if(Same(folder,old.Folder))throw new IOException("目录冲突");
        return folder;
    }
    // Directory.CreateDirectory silently accepts an existing directory.
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateDirectoryW(string path,IntPtr securityAttributes);
    internal static void CreateExclusive(string path){
        CheckTree(Path.GetDirectoryName(path)!);
        if(!CreateDirectoryW(path,IntPtr.Zero))throw new IOException("换源目录已存在或无法创建");
        CheckTree(path);
        if(Directory.EnumerateFileSystemEntries(path).Any())throw new IOException("换源目录非空");
    }
    internal static bool EmptyTrial(string path){
        try{CheckTree(path);return !Directory.EnumerateFileSystemEntries(path).Any();}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){return false;}
    }
    internal static bool Complete(Job next,Transfer t,(string Name,long Size)? video){
        if(video is not {} v||Path.IsPathRooted(v.Name)||v.Size<=0||v.Size>next.Size)return false;
        string path=Path.GetFullPath(Path.Combine(next.Folder,v.Name));
        if(!Isolated(next,t with{content_path=path})||!Overlaps(t.content_path,path))return false;
        var file=new FileInfo(path);
        return file.Exists&&file.Length==v.Size;
    }
    internal static bool Isolated(Job next,Transfer t){
        CheckTree(next.Folder);
        if(!Same(t.save_path,next.Folder)||string.IsNullOrWhiteSpace(t.content_path))return false;
        string content=Canon(t.content_path);
        if(!content.StartsWith(Canon(next.Folder)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return false;
        for(string? path=content;path!=null&&!Same(path,next.Folder);path=Path.GetDirectoryName(path))
            if(Exists(path)&&File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))return false;
        return true;
    }
}
