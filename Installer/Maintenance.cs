using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Microsoft.Win32;

internal static partial class Setup {
    const string Receipt=".miku-owned-v1";
    const string Reg=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\MikuBangumi";
    internal static string Hash(string path){
        using(var f=File.OpenRead(path))
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","");
    }
    static void PlainFile(string path){
        if(Occupied(path))Require((File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))==0);
    }
    static Dictionary<string,string> Owned(string manifest){
        var data=new Dictionary<string,string>();
        PlainFile(manifest);
        if(!File.Exists(manifest))return data;
        Require(new FileInfo(manifest).Length<8192);
        foreach(string line in File.ReadAllLines(manifest,Utf8)){
            Require(line.Length>65&&line[64]==' ');
            var name=line.Substring(65);
            Require(Array.IndexOf(Files,name)>=0||name=="Desktop"||name=="Startup");
            data.Add(name,line.Substring(0,64));
        }
        return data;
    }
    static void Register(){
        using(var key=Registry.CurrentUser.CreateSubKey(Reg)){
            string command="\""+Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe")+
                "\" -NoProfile -ExecutionPolicy Bypass -File \""+Path.Combine(Target,"Uninstall.ps1")+"\"";
            key.SetValue("InstallLocation",Target);
            key.SetValue("DisplayName",Product);
            key.SetValue("DisplayVersion",System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(Target,AppFile)).ProductVersion??"");
            key.SetValue("DisplayIcon",Path.Combine(Target,AppFile));
            key.SetValue("UninstallString",command);
            key.SetValue("NoModify",1);key.SetValue("NoRepair",1);
        }
    }
    private static void Commit(string root,bool desktop,bool startup){
        Directory.CreateDirectory(Target);DirectoryOnly(Target);
        var manifest=Path.Combine(Target,Receipt);
        var owned=Owned(manifest);
        bool upgrade=File.Exists(manifest);
        bool legacy=File.Exists(Path.Combine(Target,AppFile))&&!upgrade;
        if(legacy){
            PlainFile(Path.Combine(Target,AppFile));
            var info=System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(Target,AppFile));
            Require((info.ProductName??"").Contains("MikuBangumi"));
        }
        using(var key=Registry.CurrentUser.OpenSubKey(Reg)){
            if(key!=null&&(!upgrade||!Target.Equals(key.GetValue("InstallLocation"))))throw new IOException("卸载信息与当前目录不匹配。");
        }
        foreach(var part in new[]{"qb",@"qb\translations"}){
            var dir=Path.Combine(Target,part);
            Directory.CreateDirectory(dir);DirectoryOnly(dir);
        }
        bool hasEngine=Occupied(Path.Combine(Target,@"qb\qbittorrent.exe"));
        if(hasEngine){
            PlainFile(Path.Combine(Target,@"qb\qbittorrent.exe"));
            var product=System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(Target,@"qb\qbittorrent.exe")).ProductName;
            if((product??"").IndexOf("qBittorrent",StringComparison.OrdinalIgnoreCase)<0)
                throw new IOException("内置下载器目录已有不明程序，已保留原文件。");
        }
        var undo=new Stack<Action>();
        var backup=Path.Combine(Target,"Backup-"+Guid.NewGuid().ToString("N"));
        bool preserve=false;
        var saved=new List<string>();
        try{
            foreach(var name in Files){
                if(hasEngine&&name.StartsWith("qb/"))continue;
                var src=Path.Combine(root,name);
                var dst=Path.Combine(Target,name);
                PlainFile(dst);
                var digest=Hash(src);
                if(File.Exists(dst)){
                    var old=Hash(dst);
                    if(old==digest)continue;
                    if(name.StartsWith("qb/")||(!legacy&&(!owned.ContainsKey(name)||owned[name]!=old))||
                        (legacy&&name=="Uninstall.ps1"))throw new IOException("已有文件与安装记录不同，已保留 "+name);
                    Directory.CreateDirectory(backup);DirectoryOnly(backup);
                    var prior=Path.Combine(backup,name);
                    File.Replace(src,dst,prior);
                    saved.Add(prior);preserve|=legacy;
                    undo.Push(delegate{File.Replace(prior,dst,null);});
                }else{
                    File.Move(src,dst);
                    undo.Push(delegate{if(File.Exists(dst)&&Hash(dst)==digest)File.Delete(dst);});
                }
                owned[name]=digest;
#if SANDBOX
                if(name==AppFile&&File.Exists(@"C:\force-rollback"))throw new IOException("Test rollback");
#endif
            }
            foreach(var link in new[]{"Desktop","Startup"}){
                bool auto=link=="Startup";
                if(!(auto?startup:desktop))continue;
                var known=auto?Environment.SpecialFolder.Startup:Environment.SpecialFolder.DesktopDirectory;
                var path=Path.Combine(Environment.GetFolderPath(known),Product+".lnk");
                if(Occupied(path))continue;
                if(!Shortcut(known,auto))throw new IOException("无法创建快捷方式。");
                var checksum=Hash(path);
                owned[link]=checksum;
                undo.Push(delegate{if(File.Exists(path)&&Hash(path)==checksum)File.Delete(path);});
            }
            var lines=new List<string>();
            foreach(var item in owned)lines.Add(item.Value+" "+item.Key);
            var fresh=Path.Combine(root,Receipt);
            File.WriteAllLines(fresh,lines.ToArray(),Utf8);
            if(upgrade){
                Directory.CreateDirectory(backup);DirectoryOnly(backup);
                var old=Path.Combine(backup,Receipt);
                File.Replace(fresh,manifest,old);saved.Add(old);
                undo.Push(delegate{File.Replace(old,manifest,null);});
            }else{
                File.Move(fresh,manifest);undo.Push(delegate{File.Delete(manifest);});
            }
            Register();
        }catch{
            bool failed=false;
            while(undo.Count!=0)try{undo.Pop()();}catch{failed=true;}
            if(failed)throw new IOException("回滚未完成，保留的备份位于 "+backup);
            throw;
        }
        if(!preserve)try{
            foreach(string file in saved)File.Delete(file);
            if(Directory.Exists(backup))Directory.Delete(backup,false);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
