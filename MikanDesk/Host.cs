using System.Security.Cryptography;
using System.Text;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.Text.RegularExpressions;

static class Host {
    internal static string Root {get;private set;}=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Videos","Anime");
    public static int Port {get;private set;}=18947;
    public static string Prefix=>Path.TrimEndingDirectorySeparator(Root)+Path.DirectorySeparatorChar;
    internal static string ChooseRoot(){
        var videos=Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        return Path.Combine(string.IsNullOrEmpty(videos)?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Videos"):videos,"Anime");
    }
    public static void Configure(){
        if(File.Exists("library.path"))Root=File.ReadAllText("library.path").Trim();
        else{
            Root=File.Exists("state.json")&&Directory.Exists(@"D:\Anime")?@"D:\Anime":ChooseRoot();
            File.WriteAllText("library.path",Root);
        }
        if(!Path.IsPathFullyQualified(Root)||Root.StartsWith(@"\\")||Path.GetPathRoot(Root)==Root||
           !String.Equals(Path.GetFileName(Root),"Anime",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        Root=Path.GetFullPath(Root);
        if(Directory.CreateDirectory(Root).Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException();
        if(File.Exists("engine.port")){
            Port=int.Parse(File.ReadAllText("engine.port"));
            if(Port is <1024 or >65535)throw new InvalidDataException();
        }
    }
    internal static void SetRoot(string input){
        string p=input.Trim().Trim('"');
        if(p.Length<4||p.Length>170||p[1]!=':'||p[2]!='\\'||p.IndexOf(':',2)>=0||
            p.IndexOfAny(new[]{'/', '*','?','<','>','|','"'})>=0)throw new InvalidDataException("下载目录路径无效。");
        p=p.TrimEnd('\\');
        foreach(string part in p.Substring(3).Split('\\'))if(part.Trim().Length==0||part.EndsWith(".")||part.EndsWith(" "))throw new InvalidDataException("下载目录名称无效。");
        p=Path.GetFullPath(p);
        if(!String.Equals(Path.GetFileName(p),"Anime",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("下载目录末级名称需为 Anime。");
        if(new DriveInfo(Path.GetPathRoot(p)!).DriveType!=DriveType.Fixed)throw new InvalidDataException("请选择本地固定磁盘。");
        // Save the canonical "Anime" spelling the installer also writes.
        p=Path.Combine(Path.GetDirectoryName(p)!,"Anime");
        if(Directory.CreateDirectory(p).Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("下载目录不能是链接。");
        File.WriteAllText("library.path",p);Root=p;
    }
    // Check parents first so a redirected profile cannot lead into another installation.
    static string PortableIni(){
        const string path=@"qb\profile\qBittorrent\config\qBittorrent.ini";
        string part="";
        foreach(string name in path.Split('\\')){
            part=Path.Combine(part,name);
            try{
                if(File.GetAttributes(part).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
            }catch(FileNotFoundException){break;}
            catch(DirectoryNotFoundException){break;}
        }
        return path;
    }
    internal static bool ConfirmService(string folder){
        var enable=new TaskDialogButton("启用下载服务");
        var decline=new TaskDialogButton("暂不启用");
        var page=new TaskDialogPage{
            Caption="欢迎使用米库追番",Heading="要启用本机下载服务吗？",
            Text="视频保存位置\n"+folder+"\n\n下载时也会向他人上传已下载的部分。\n下载完成后停止上传（做种）。\n请只下载和分享已获授权的内容。\n\n暂不启用将退出米库追番，下次启动时会再次询问。",
            Buttons={enable,decline},DefaultButton=decline,AllowCancel=true
        };
        return TaskDialog.ShowDialog(page)==enable;
    }
    public static bool FirstRun(Func<bool> running){
        Configure();
        string path=PortableIni();
        if(File.Exists(path)&&File.Exists("qb.key")){BackgroundEngine(running);return true;}
        if(File.Exists(path)||File.Exists("qb.key")||!File.Exists(@"qb\qbittorrent.exe"))throw new FileNotFoundException();
        if(!ConfirmService(Root))return false;
        if(running())throw new IOException();
        InitializeEngine();
        return true;
    }
    // qB's GUI update prompt is independent of its desktop notification setting.
    static string DisableUpdateCheck(string text){
        const string off=@"Advanced\updateCheck=false";
        string eol=text.Contains("\r\n")?"\r\n":"\n";
        const string section=@"(?ms)^[ \t]*\[Preferences\][ \t]*(?:\r?\n|\z)(?<body>.*?)(?=^[ \t]*\[|\z)";
        const string key=@"(?m)^[ \t]*Advanced\\updateCheck[ \t]*=[^\r\n]*";
        if(!Regex.IsMatch(text,section))
            return text+(text.Length==0||text.EndsWith('\n')?"":eol)+"[Preferences]"+eol+off+eol;
        return Regex.Replace(text,section,m=>{
            string body=m.Groups["body"].Value;
            if(Regex.IsMatch(body,key))return Regex.Replace(m.Value,key,off);
            string header=m.Value[..(m.Length-body.Length)];
            return header+(header.EndsWith('\n')?"":eol)+off+eol+body;
        });
    }
    // Only the embedded portable profile. qB must be closed before editing its INI.
    internal static bool BackgroundEngine(Func<bool> running){
        if(running())return false;
        string path=PortableIni();
        if(!File.Exists(path)||!File.Exists("qb.key"))return false;
        string text=File.ReadAllText(path,new UTF8Encoding(false,true));
        string updated=Regex.Replace(text,
            @"(?m)^StartUpWindowState=(Minimized|Normal)(?=\r?$)","StartUpWindowState=Hidden");
        // The legacy flag makes qB migrate the new enum back to Minimized.
        updated=Regex.Replace(updated,@"(?m)^General\\StartMinimized=(?:true|false)\r?\n","");
        // qB 5.3.1 shares one switch for all desktop alerts. Supply a quiet
        // default only inside our portable GUI section. Keep explicit choices.
        var gui=Regex.Match(updated,@"(?ms)^\[GUI\](\r?\n)(.*?)(?=^\[|\z)");
        if(gui.Success&&!Regex.IsMatch(gui.Groups[2].Value,@"(?m)^[ \t]*Notifications\\Enabled[ \t]*="))
            updated=updated.Insert(gui.Groups[2].Index,@"Notifications\Enabled=false"+gui.Groups[1].Value);
        updated=DisableUpdateCheck(text.Contains("[GUI]")?updated:text);
        if(updated==text)return !running();
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,updated,new UTF8Encoding(false));
            if(running())return false;
            File.Replace(temp,path,null);
            return true;
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static void InitializeEngine(){
        string path=PortableIni();
        if(File.Exists(path)||File.Exists("qb.key"))throw new IOException();
        using(var listener=new TcpListener(IPAddress.Loopback,0)){
            listener.Start();Port=((IPEndPoint)listener.LocalEndpoint).Port;
        }
        File.WriteAllText("engine.port",Port.ToString());
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string key=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var salt=RandomNumberGenerator.GetBytes(16);
        var digest=Rfc2898DeriveBytes.Pbkdf2(key,salt,100000,HashAlgorithmName.SHA512,64);
        var pass=Convert.ToBase64String(salt)+":"+Convert.ToBase64String(digest);
        string ini=$"""
        [LegalNotice]
        Accepted=true
        [GUI]
        StartUpWindowState=Hidden
        Notifications\Enabled=false
        [Preferences]
        Advanced\updateCheck=false
        General\Locale=zh_CN
        [Network]
        PortForwardingEnabled=false
        [BitTorrent]
        Session\DefaultSavePath="{Root.Replace('\\','/')}"
        Session\AddExtensionToIncompleteFiles=true
        Session\GlobalUPSpeedLimit=64
        Session\GlobalDLSpeedLimit=1024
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
        Port={Port}
        Username=mikandesk
        Password_PBKDF2="@ByteArray({pass})"
        LocalHostAuth=true
        ServerDomains="127.0.0.1;localhost"
        UseUPnP=false
        HostHeaderValidation=true
        CSRFProtection=true
        """;
        string temp=path+"."+Guid.NewGuid().ToString("N")+".new";
        try{
            File.WriteAllText(temp,ini+Environment.NewLine,new UTF8Encoding(false));
            File.WriteAllBytes("qb.key",Feed.Lock(key));
            try{File.Move(temp,path);}catch{File.Delete("qb.key");throw;}
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static string? FindVlc(){
        foreach(string folder in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),@"D:\"}){
            foreach(string leaf in new[]{@"VideoLAN\VLC","VLC"}){
                var exe=Path.Combine(folder,leaf,"vlc.exe");
                if(Path.IsPathFullyQualified(exe)&&File.Exists(exe)&&
                    System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).ProductName=="VLC media player")return exe;
            }
        }
        return null;
    }
    public static void Play(string file,string player="PotPlayer")=>Play(file,player,PlaybackPath.DefaultRoot,psi=>Process.Start(psi));
    internal static void Play(string file,string player,string aliasRoot,Action<ProcessStartInfo> launch){
        if(!Path.GetFullPath(file).StartsWith(Prefix,StringComparison.OrdinalIgnoreCase)||!File.Exists(file))throw new IOException();
        string target=PlaybackPath.ForPlayer(file,aliasRoot);
        if(player=="VLC"&&FindVlc() is {} vlc){
            launch(new ProcessStartInfo(vlc){ArgumentList={target},UseShellExecute=false});return;
        }
        if(player=="PotPlayer")foreach(var dir in new[]{@"D:\PotPlayer",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"DAUM","PotPlayer"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"PotPlayer")}){
            string exe=Path.Combine(dir,"PotPlayerMini64.exe");
            if(File.Exists(exe)&&FileVersionInfo.GetVersionInfo(exe).ProductName?.Contains("PotPlayer",StringComparison.OrdinalIgnoreCase)==true){
                launch(new ProcessStartInfo(exe){ArgumentList={target},UseShellExecute=false});return;
            }
        }
        if(player=="PotPlayer"&&FindVlc() is {} fallback){
            launch(new ProcessStartInfo(fallback){ArgumentList={target},UseShellExecute=false});return;
        }
        launch(new ProcessStartInfo(target){UseShellExecute=true});
    }
    // REQ-042: the URL is served by the loopback range server, so it is not a
    // library path and needs no PlaybackPath alias. Sidecar subtitles that
    // already exist are attached with the player's own option; nothing is
    // copied or renamed for streaming.
    internal static string? FindPotPlayer(){
        foreach(string dir in new[]{@"D:\PotPlayer",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"DAUM","PotPlayer"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"PotPlayer")}){
            string exe=Path.Combine(dir,"PotPlayerMini64.exe");
            if(File.Exists(exe)&&FileVersionInfo.GetVersionInfo(exe).ProductName?.Contains("PotPlayer",StringComparison.OrdinalIgnoreCase)==true)return exe;
        }
        return null;
    }
    // Streaming hands a loopback HTTP URL to the player. A shell handler for
    // "http" is normally a browser, so only the media players we know can
    // consume it are accepted; everything else keeps normal download and
    // completed playback.
    public static bool CanStream(string player)=>player switch{
        "VLC"=>FindVlc()!=null,
        "PotPlayer"=>FindPotPlayer()!=null||FindVlc()!=null,
        _=>false};
    public static Process? PlayStream(string url,string player="PotPlayer",string[]? subtitles=null)
        =>PlayStream(url,player,subtitles??[],psi=>Process.Start(psi));
    internal static Process? PlayStream(string url,string player,string[] subtitles,Func<ProcessStartInfo,Process?> launch){
        Process? Start(string exe,string[] extra){
            var psi=new ProcessStartInfo(exe){UseShellExecute=false};
            psi.ArgumentList.Add(url);
            foreach(string arg in extra)psi.ArgumentList.Add(arg);
            return launch(psi);
        }
        if(player=="VLC"&&FindVlc() is {} vlc)
            return Start(vlc,subtitles.Select(s=>"--sub-file="+s).ToArray());
        if(player=="PotPlayer"&&FindPotPlayer() is {} pot)
            return Start(pot,subtitles.Select(s=>"/sub="+s).ToArray());
        if(player=="PotPlayer"&&FindVlc() is {} fallback)
            return Start(fallback,subtitles.Select(s=>"--sub-file="+s).ToArray());
        return launch(new ProcessStartInfo(url){UseShellExecute=true});
    }
}
