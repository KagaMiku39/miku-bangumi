using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Reflection;

internal sealed class Dependency {
    internal readonly string Label;
    private readonly string resource,hash,certificate;
    private readonly string[] names,dirs;
    private Dependency(string title,string embedded,string digest,string signer,string[] files,string[] folders){
        Label=title;resource=embedded;hash=digest;certificate=signer;names=files;dirs=folders;
    }
    internal static readonly Dependency Player=new Dependency("PotPlayer",
        "PlayerSetup",
        "71374CE7F60136B8E8DD1618F736D37CCBEFCC5875FEB33650F9F8DE0BBA87E8","9E591EAA53E5BBAC32DCFE3915B2B9FA2406B112",
        new[]{"PotPlayerMini64.exe","PotPlayerMini.exe"},new[]{@"DAUM\PotPlayer","PotPlayer"});
    internal static readonly Dependency Vlc=new Dependency("VLC","VlcSetup",
        "D711E1E1FE52052748C39080C7DCE63F6B7E4C315EFEDF1774A3F1957B782FF3","CCF8C4F9272D8A25477AF13EC71F97A3027C7319",
        new[]{"vlc.exe"},new[]{@"VideoLAN\VLC","VLC"});
    internal static readonly Dependency Thunder=new Dependency("迅雷",
        "ThunderSetup",
        "37F80340DF2D8F8B44E12A2C3509063174C9BA28FC655D9FE8C53E6D6AAA1313","105BEFE195DC4DAA4F76C2315EDA1496C62A6ED2",
        new[]{"Thunder.exe"},new[]{@"Thunder Network\Thunder\Program",@"Thunder\Program"});
    internal static readonly Dependency Comet=new Dependency("比特彗星",
        "CometSetup",
        "21FFA859F9F60592C82E94E4738BCBB255704678387C7B58C08503B92FA2386A","213D7E025F66E8983AF3F733F9D06681F22E8451",
        new[]{"BitComet_x64.exe","BitComet.exe","BitComet_ARM64.exe"},new[]{"BitComet"});

    private bool Has(string folder){
        if(String.IsNullOrWhiteSpace(folder)||!Path.IsPathRooted(folder)||folder.StartsWith(@"\")||folder.Length<3||folder[1]!=':')return false;
        foreach(string name in names)if(File.Exists(Path.Combine(folder,name)))return true;
        return false;
    }
    internal bool Installed(){
        if(this==Player&&Has(@"D:\PotPlayer"))return true;
        if(this==Vlc&&(Has(@"D:\VLC")||Has(@"D:\VideoLAN\VLC")))return true;
        if(this==Thunder||this==Comet){
            string hint=Path.Combine(Setup.Target,this==Thunder?"thunder.path":"bitcomet.path");
            if(File.Exists(hint)&&new FileInfo(hint).Length<4096&&Has(Path.GetDirectoryName(File.ReadAllText(hint).Trim())))return true;
        }
        foreach(var root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs")})
            foreach(string dir in dirs)if(Has(Path.Combine(root,dir)))return true;
        foreach(var hive in new[]{RegistryHive.LocalMachine,RegistryHive.CurrentUser})
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
        using(var root=RegistryKey.OpenBaseKey(hive,view)){
            const string baseKey=@"SOFTWARE\Microsoft\Windows\CurrentVersion\";
            foreach(var name in names)
                using(var key=root.OpenSubKey(baseKey+@"App Paths\"+name)){
                    if(key!=null&&Has(Path.GetDirectoryName(Convert.ToString(key.GetValue("")).Trim('"'))))return true;
                }
            string[] ids=this==Player?new[]{"PotPlayer-64","PotPlayer","PotPlayer64"}:
                this==Vlc?new[]{"VLC media player","VLC"}:this==Thunder?new[]{"thunder_is1","Thunder"}:new[]{"BitComet"};
            foreach(string id in ids)
            using(var key=root.OpenSubKey(baseKey+@"Uninstall\"+id)){
                if(key==null)continue;
                var dir=Convert.ToString(key.GetValue("InstallLocation")).Trim('"');
                if(Has(dir)||Has(Path.Combine(dir,"Program")))return true;
                var icon=Convert.ToString(key.GetValue("DisplayIcon")).Split(',')[0].Trim('"');
                if(icon.Length>0&&Has(Path.GetDirectoryName(icon)))return true;
            }
        }
        return false;
    }
    Stream Open(){
        var file=Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
        if(file==null)throw new InvalidDataException("安装包缺少 "+Label);
        return file;
    }
    internal static void VerifyAll(){
        foreach(var dep in new[]{Player,Vlc,Thunder,Comet}){
            using(var file=dep.Open())
            using(var sha=SHA256.Create())
                if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")!=dep.hash)
                    throw new InvalidDataException(dep.Label+" 校验失败");
        }
    }
    private void Fetch(string file){
#if SANDBOX
        if(File.Exists(@"C:\test-optional"))throw new IOException("Optional failure fixture");
#endif
        using(var bundled=Open())
        using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write))bundled.CopyTo(output);
    }
    internal void Ensure(){
        if(Installed())return;
        var folder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"miku-dep-"+Guid.NewGuid().ToString("N")));
        var file=Path.Combine(folder.FullName,"Setup.exe");
        try{
            Fetch(file);
            // Both pins were captured from an Authenticode-verified official release.
            using(var locked=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(Setup.Hash(file)!=hash)throw new InvalidDataException(Label+" 文件哈希不匹配，已取消运行，请更新安装程序。");
                using(var cert=new X509Certificate2(X509Certificate.CreateFromSignedFile(file))){
                    if(cert.Thumbprint!=certificate)throw new InvalidDataException(Label+" 签名证书不匹配。");
                }
                if(Installed())return;
                var start=new ProcessStartInfo(file,(this==Player||this==Vlc)?"/S":""){WorkingDirectory=folder.FullName,UseShellExecute=true};
                using(var p=Process.Start(start)){
                    if(p==null||!p.WaitForExit(900000)||p.ExitCode!=0)throw new IOException(Label+" 安装未完成。");
                }
            }
            if(!Installed())throw new IOException("未检测到 "+Label+"，请完成官方安装后重试。");
        }finally{
            try{File.Delete(file);folder.Delete(false);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
