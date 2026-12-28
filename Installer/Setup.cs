using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("米库追番安装程序")]
[assembly: AssemblyProduct("米库追番")]

internal static partial class Setup {
    internal const string Product = "米库追番";
    internal const string AppFile = "MikuBangumi.exe";
    internal static readonly string DefaultTarget = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MikuBangumi");
    internal static readonly string DefaultAnimeTarget = Directory.Exists(@"D:\Anime")?@"D:\Anime":Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"Anime");
    internal static string AnimeTarget=null;
    internal static string Target=DefaultTarget;
    internal static string Registered(){
        using(var k=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Reg))
            return k==null?null:Convert.ToString(k.GetValue("InstallLocation"));
    }
    internal static string CheckPath(string input){
        string p=input.Trim().Trim('"');
        if(p.TrimEnd('\\').Length<4)throw new IOException("请选择磁盘中的文件夹。");
        if(p.Length<4||p.Length>170||p[1]!=':'||p[2]!='\\'||p.IndexOf(':',2)>=0||
            p.IndexOfAny(new[]{'/', '*','?','<','>','|','"'})>=0)
            throw new IOException("请选择本地磁盘上的专用文件夹，路径不超过 170 个字符。");
        p=p.TrimEnd('\\');
        foreach(string part in p.Substring(3).Split('\\'))
            if(part.Trim().Length==0||part.EndsWith(".")||part.EndsWith(" "))throw new IOException("文件夹名称无效。");
        p=Path.GetFullPath(p);
        if(new DriveInfo(Path.GetPathRoot(p)).DriveType!=DriveType.Fixed)throw new IOException("请选择本地固定磁盘。");
        for(var dir=new DirectoryInfo(p);dir!=null;dir=dir.Parent)
            if(Occupied(dir.FullName))DirectoryOnly(dir.FullName);
        string prior=Registered();
        if(prior!=null&&!String.Equals(prior,p,StringComparison.OrdinalIgnoreCase))
            throw new IOException("已有安装记录，请在原位置更新，或先卸载后重新选择位置。");
        if(prior!=null&&!File.Exists(Path.Combine(p,Receipt)))
            throw new IOException("找不到原安装清单，无法核实要更新的文件。");
        if(Directory.Exists(p)&&Directory.GetFileSystemEntries(p).Length>0&&
           !File.Exists(Path.Combine(p,Receipt))&&!File.Exists(Path.Combine(p,AppFile))&&
           !(File.Exists(Path.Combine(p,"library.path"))&&File.Exists(Path.Combine(p,"state.json")))&&
           !String.Equals(p,DefaultTarget,StringComparison.OrdinalIgnoreCase))
            throw new IOException("目标文件夹已有其他内容，请选择空文件夹。");
        return p;
    }
    internal static string CheckAnimePath(string input){
        string p=input.Trim().Trim('"');
        if(p.TrimEnd('\\').Length<4)throw new IOException("请选择磁盘中的番剧保存文件夹。");
        if(p.Length<4||p.Length>170||p[1]!=':'||p[2]!='\\'||p.IndexOf(':',2)>=0||
            p.IndexOfAny(new[]{'/', '*','?','<','>','|','"'})>=0)
            throw new IOException("请选择本地磁盘上的专用番剧文件夹，路径不超过 170 个字符。");
        p=p.TrimEnd('\\');
        foreach(string part in p.Substring(3).Split('\\'))
            if(part.Trim().Length==0||part.EndsWith(".")||part.EndsWith(" "))throw new IOException("文件夹名称无效。");
        p=Path.GetFullPath(p);
        if(!String.Equals(Path.GetFileName(p),"Anime",StringComparison.OrdinalIgnoreCase))throw new IOException("番剧保存文件夹的名称请使用 Anime。");
        if(new DriveInfo(Path.GetPathRoot(p)).DriveType!=DriveType.Fixed)throw new IOException("请选择本地固定磁盘。");
        for(var dir=new DirectoryInfo(p);dir!=null;dir=dir.Parent)
            if(Occupied(dir.FullName))DirectoryOnly(dir.FullName);
        // Normalize to the canonical "Anime" spelling used by the installer and Host.SetRoot.
        return Path.Combine(Path.GetDirectoryName(p),"Anime");
    }
    internal static void CheckSeparate(string target,string anime){
        if(String.Equals(target,anime,StringComparison.OrdinalIgnoreCase)||
           (target+"\\").StartsWith(anime+"\\",StringComparison.OrdinalIgnoreCase)||
           (anime+"\\").StartsWith(target+"\\",StringComparison.OrdinalIgnoreCase))
            throw new IOException("请选择两个独立的目录，避免程序和视频混放。");
    }
    private static readonly string[] Files = {
        AppFile, "使用说明.txt", "miku.jpg", "miku-float.jpg", "miku-ball.jpg", "miku-mini.jpg", "miku-tray.ico", "qb/qbittorrent.exe", "qb/qt.conf",
        "qb/translations/qtbase_zh_CN.qm", "qb/COPYING", "qb/SOURCE.txt","Uninstall.ps1"
    };
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    private const long Limit = 512L * 1024 * 1024;

    [STAThread]
    private static int Main(string[] args) {
#if SANDBOX
        if(Environment.UserName!="WDAGUtilityAccount")return 8;
        if(args.Length==1&&args[0]=="--sandbox"){
            try{
                Unpack(true,null,!Occupied(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Product+".lnk")),
                    !Occupied(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),Product+".lnk")));
                if(File.Exists(@"C:\test-player"))Dependency.Player.Ensure();
                if(File.Exists(@"C:\test-optional")){
                    var skipped=Optional(false,false,true,true);
                    if(skipped.Count!=2)return 12;
                }
                return 0;
            }
            catch(Exception ex){Console.Error.WriteLine(ex);return 9;}
        }
#endif
        // Verification exits before UI, application launch, shortcuts or installation.
        if (args.Length != 0) {
            if (args.Length != 1 || args[0] != "--verify") return 2;
            try { Unpack(false, null); Dependency.VerifyAll(); return 0; }
            catch { return 10; }
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (!Environment.Is64BitOperatingSystem || Environment.OSVersion.Version.Major < 10) {
            MessageBox.Show("请在 64 位 Windows 10 或 11 上运行。", Product);
            return 1;
        }
        Application.Run(new Window());
        return 0;
    }
    internal static List<string> Optional(bool player,bool vlc,bool thunder,bool comet){
        var warnings=new List<string>();
        foreach(var dep in new[]{player?Dependency.Player:null,vlc?Dependency.Vlc:null,thunder?Dependency.Thunder:null,comet?Dependency.Comet:null}){
            if(dep==null)continue;
            try{dep.Ensure();}catch{warnings.Add(dep.Label);}
        }
        return warnings;
    }
    internal static bool Occupied(string path) {
        try { File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }
    private static Stream Resource(string name) {
        Stream file = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (file == null) throw new InvalidDataException("安装资源缺失。");
        return file;
    }
    private static void Require(bool ok) {
        if (!ok) throw new InvalidDataException("安装文件未通过完整性校验，请重新获取安装包。");
    }
    private static void DirectoryOnly(string path) {
        const FileAttributes mask = FileAttributes.Directory | FileAttributes.ReparsePoint;
        Require((File.GetAttributes(path) & mask) == FileAttributes.Directory);
    }
    private static void Extract(string root, IProgress<int> progress) {
        // The output paths come from the compile-time list, never from the zip.
        string qb = Path.Combine(root, "qb");
        string translations = Path.Combine(qb,"translations");
        Directory.CreateDirectory(qb);
        DirectoryOnly(qb);
        Directory.CreateDirectory(translations);
        DirectoryOnly(translations);
        using (Stream payload = Resource("Payload"))
        using (var zip = new ZipArchive(payload, ZipArchiveMode.Read, false, Utf8))
        using (var hashes = new StreamReader(Resource("Digests"), Utf8, false))
        using (var sha = SHA256.Create()) {
            Require(zip.Entries.Count == Files.Length);
            long total = 0, done = 0;
            for (int i=0; i<Files.Length; ++i) {
                var entry = zip.Entries[i];
                Require(entry.FullName == Files[i] && entry.Length > 0 && entry.Length <= Limit);
                total += entry.Length;
            }
            Require(total <= Limit*2);
            long reported = -1;
            byte[] buf = new byte[131072];
            for (int i=0; i<Files.Length; ++i) {
                var entry = zip.Entries[i];
                string dest = Path.Combine(root,Files[i].Replace('/','\\'));
                DirectoryOnly(root);
                if (Files[i].StartsWith("qb/",StringComparison.Ordinal)) DirectoryOnly(qb);
                DirectoryOnly(Path.GetDirectoryName(dest));
                using (var input = entry.Open())
                using (var output = new FileStream(dest,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)) {
                    int count;
                    while ((count = input.Read(buf,0,buf.Length)) > 0) {
                        Require(output.Position + count <= entry.Length);
                        output.Write(buf,0,count);
                        done += count;
                        long percent = done * 99 / total;
                        if (progress != null && percent != reported) {
                            reported = percent;
                            progress.Report((int)percent);
                        }
                    }
                    Require(output.Position == entry.Length);
                    output.Flush(true);
                    output.Position = 0;
                    string digest = BitConverter.ToString(sha.ComputeHash(output)).Replace("-","");
                    Require(hashes.ReadLine() == digest + " " + Files[i]);
                }
            }
            Require(hashes.ReadLine() == null);
        }
    }
    private static void CleanStage(string parent, string root) {
        // No recursive deletion and no following directory junctions.
        if (!Directory.Exists(root)) return;
        Require(String.Equals(Path.GetDirectoryName(root),parent,StringComparison.OrdinalIgnoreCase));
        Require(Path.GetFileName(root).StartsWith(".miku-setup-",StringComparison.Ordinal));
        DirectoryOnly(root);
        string qb = Path.Combine(root,"qb");
        string translations = Path.Combine(qb,"translations");
        if (Directory.Exists(qb)) DirectoryOnly(qb);
        if (Directory.Exists(translations)) DirectoryOnly(translations);
        foreach (string f in Files) {
            string path = Path.Combine(root,f.Replace('/','\\'));
            if (File.Exists(path)) File.Delete(path);
        }
        File.Delete(Path.Combine(root,Receipt));
        File.Delete(Path.Combine(root,"library.path"));
        if (Directory.Exists(translations)) Directory.Delete(translations,false);
        if (Directory.Exists(qb)) Directory.Delete(qb,false);
        Directory.Delete(root,false);
    }
    internal static void Unpack(bool install,IProgress<int> progress,bool desktop=false,bool startup=false){
        if(install)Target=CheckPath(Target);
        string parent=Path.GetFullPath(install?Path.GetDirectoryName(Target):Path.GetTempPath());
        if(parent.Length>3)parent=parent.TrimEnd('\\');
        if(install)Directory.CreateDirectory(parent);
        string root=Path.Combine(parent,".miku-setup-"+Guid.NewGuid().ToString("N"));
        Require(!Occupied(root));Directory.CreateDirectory(root);
        try{
            DirectoryOnly(root);
            Extract(root,progress);
            if(install){
                if(File.Exists(Path.Combine(Target,AppFile))){
                    using(var check=new FileStream(Path.Combine(Target,AppFile),FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}
                }
                Commit(root,desktop?Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory):null,
                    startup?Environment.GetFolderPath(Environment.SpecialFolder.Startup):null,Register);
            }
        }finally{CleanStage(parent,root);}
    }
    internal static bool MatchesShortcut(string link,bool startup) {
        try {
            PlainFile(link);
            if(!File.Exists(link))return false;
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            dynamic shortcut=shell.CreateShortcut(link);
            return String.Equals((string)shortcut.TargetPath,Path.Combine(Target,AppFile),StringComparison.OrdinalIgnoreCase)
                &&String.Equals(((string)shortcut.Arguments??"").Trim(),startup?"--tray":"",StringComparison.Ordinal);
        }catch{return false;}
    }
    private static string Shortcut(string dir,bool startup) {
        if(String.IsNullOrEmpty(dir))throw new IOException("找不到快捷方式目录。");
        string link = Path.Combine(dir,Product + ".lnk");
        string temp = Path.Combine(dir, ".miku-link-" + Guid.NewGuid().ToString("N")+".lnk");
        string app = Path.Combine(Target, AppFile);
        try {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            dynamic shortcut = shell.CreateShortcut(temp);
            shortcut.TargetPath = app;
            shortcut.WorkingDirectory = Target;
            shortcut.Description = Product;
            shortcut.Arguments = startup ? "--tray" : "";
            shortcut.IconLocation = (startup ? app : Path.Combine(Target,"miku-tray.ico")) + ",0";
            shortcut.Save();
            if(!MatchesShortcut(temp,startup))throw new IOException("快捷方式目标或启动参数不正确。");
            var checksum=Hash(temp);
            File.Move(temp,link);
            return checksum;
        } finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
