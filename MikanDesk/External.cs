using System.Diagnostics;
using System.Security;
using System.Text.RegularExpressions;
using Microsoft.Win32;

enum ExternalKind { Thunder, BitComet }
record ExternalResult(bool Launched, bool NeedsConfirmation, string Message);

// Managed transfers require validated metadata. ClientHandoff handles manual copies separately.
static class External {
    public static string Name(ExternalKind kind)=>kind switch{
        ExternalKind.Thunder=>"迅雷",ExternalKind.BitComet=>"比特彗星",
        _=>throw new ArgumentOutOfRangeException(nameof(kind))};
    static string[] Executables(ExternalKind kind)=>kind switch{
        ExternalKind.Thunder=>["Thunder.exe"],
        ExternalKind.BitComet=>["BitComet_x64.exe","BitComet.exe","BitComet_ARM64.exe"],
        _=>throw new ArgumentOutOfRangeException(nameof(kind))};
    static string Config(ExternalKind kind)=>kind switch{
        ExternalKind.Thunder=>"thunder.path",ExternalKind.BitComet=>"bitcomet.path",
        _=>throw new ArgumentOutOfRangeException(nameof(kind))};
    static bool Local(string path)=>Path.IsPathFullyQualified(path) && path.Length>=3 &&
        char.IsAsciiLetter(path[0]) && path[1]==':' && path[2]=='\\' &&
        !path[2..].Contains(':') && !path.Any(char.IsControl) &&
        new DriveInfo(path[..3]).DriveType==DriveType.Fixed;
    internal static bool Client(ExternalKind kind,string path){
        try{
            if(!Local(path)||!Executables(kind).Contains(Path.GetFileName(path),StringComparer.OrdinalIgnoreCase)||
               !File.Exists(path)||File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))return false;
            var info=FileVersionInfo.GetVersionInfo(path);
            string label=info.ProductName+" "+info.FileDescription;
            return kind==ExternalKind.Thunder
                ?label.Contains("迅雷")||label.Contains("Thunder",StringComparison.OrdinalIgnoreCase)
                :label.Contains("比特彗星")||label.Contains("BitComet",StringComparison.OrdinalIgnoreCase);
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception){return false;}
    }
    public static void SetPath(ExternalKind kind,string? exe){
        string path=Config(kind);
        if(string.IsNullOrWhiteSpace(exe)){File.Delete(path);return;}
        if(!Client(kind,exe))throw new ArgumentException($"请选择本地已安装的 {string.Join(" 或 ",Executables(kind))}。");
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))
            using(var writer=new StreamWriter(file))writer.Write(Path.GetFullPath(exe));
            File.Move(temp,path,true);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static string? Machine(RegistryView view,string key,string value){
        try{
            using var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view);
            using var sub=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\"+key);
            return (sub?.GetValue(value) as string)?.Trim('"');
        }catch(Exception e) when(e is IOException or SecurityException or UnauthorizedAccessException){return null;}
    }
    static IEnumerable<string> Candidates(ExternalKind kind){
        if(kind==ExternalKind.BitComet)
            foreach(var exe in Executables(kind))yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","BitComet",exe);
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}){
            foreach(string exe in Executables(kind)){
                if(Machine(view,@"App Paths\"+exe,"") is string path) yield return path;
                string uninstall=kind==ExternalKind.Thunder?"thunder_is1":"BitComet";
                if(Machine(view,@"Uninstall\"+uninstall,"InstallLocation") is string dir){
                    yield return Path.Combine(dir,exe);
                    if(kind==ExternalKind.Thunder)yield return Path.Combine(dir,"Program",exe);
                }
            }
        }
        foreach(var folder in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86}){
            string dir=Environment.GetFolderPath(folder);
            foreach(string exe in Executables(kind)){
                if(kind==ExternalKind.Thunder){
                    yield return Path.Combine(dir,@"Thunder Network\Thunder\Program",exe);
                    yield return Path.Combine(dir,@"Thunder\Program",exe);
                }else yield return Path.Combine(dir,"BitComet",exe);
            }
        }
    }
    public static string? Find(ExternalKind kind){
        try{
            string file=Config(kind);
            if(File.Exists(file)){
                if(new FileInfo(file).Length>8192)return null;
                string path=File.ReadAllText(file);
                return Client(kind,path)?path:null; // A stale user override must not select a different installation.
            }
            return Candidates(kind).FirstOrDefault(path=>Client(kind,path));
        }catch(Exception e) when(e is IOException or SecurityException or UnauthorizedAccessException or ArgumentException){return null;}
    }
    public static bool Installed(ExternalKind kind)=>Find(kind)!=null;
    public static string Prompt(ExternalKind kind,Job job)=>kind==ExternalKind.Thunder
        ? $"迅雷会打开种子，请在新建任务窗口核对目录并确认下载。\n原目录为 {job.Folder}\n如有同名文件，请勿覆盖。"
        : $"将请求比特彗星直接下载到 {job.Folder}。\n请先确认该目录没有同名成品，进度请在比特彗星查看。";

    // Build arguments separately so integration tests can check them without creating real downloads.
    internal static string[] Arguments(ExternalKind kind,Job job){
        if(!Regex.IsMatch(job.Hash??"",@"\A[a-fA-F0-9]{40}\z"))throw new InvalidDataException();
        string hash=job.Hash!.ToLowerInvariant(), seed=Downloader.Cache(hash);
        string folder=Path.TrimEndingDirectorySeparator(Path.GetFullPath(job.Folder));
        if(!Local(job.Folder)||!folder.StartsWith(Host.Prefix,StringComparison.OrdinalIgnoreCase)||
           !Directory.Exists(folder))throw new DirectoryNotFoundException();
        for(var dir=new DirectoryInfo(folder);dir.Parent!=null;dir=dir.Parent)
            if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new DirectoryNotFoundException();
        var file=new FileInfo(seed);
        if(!file.Exists||file.Length is <1 or >6*1024*1024||
           file.Attributes.HasFlag(FileAttributes.ReparsePoint)||file.Directory!.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException();
        Downloader.Validate(File.ReadAllBytes(seed),hash);
        // Thunder's registered torrent handler; BitComet command-line documentation:
        // https://wiki.bitcomet.com/bitcomet-command-line/
        return kind switch{
            ExternalKind.Thunder=>[seed,"-StartType:torrent"],
            // --silent skips the add dialog; --tray keeps a newly launched client out of the way.
            ExternalKind.BitComet=>[seed,"--output",folder,"--silent","--tray"],
            _=>throw new ArgumentOutOfRangeException(nameof(kind))};
    }
    public static ExternalResult Send(ExternalKind kind,Job job){
        string? exe=Find(kind);
        if(exe==null)return new(false,false,$"未找到{ Name(kind) }，请检查安装目录或手动选择程序。");
        try{
            var args=Arguments(kind,job);
            var request=new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)!};
            foreach(string arg in args)request.ArgumentList.Add(arg);
            using var process=Process.Start(request);
            if(process==null)return new(false,false,$"{Name(kind)}未启动。");
            return kind==ExternalKind.Thunder
                ? new(true,true,$"已向迅雷发送种子，请确认下载目录和任务。原目录为 {job.Folder}")
                : new(true,false,"已向比特彗星发送静默下载请求，请在客户端核对任务。");
        }catch(DirectoryNotFoundException){return new(false,false,"原目录不存在或含重定向，请检查下载目录。");}
        catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException){
            return new(false,false,$"无法启动{Name(kind)}，请检查程序路径和权限。");
        }catch(Exception){return new(false,false,"种子或路径校验失败，未启动外部下载。");}
    }
}
