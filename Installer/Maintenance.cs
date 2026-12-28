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
    static void Register(Stack<Action> undo){
        // Restore only values written by this installer, including their original types.
        using(var prior=Registry.CurrentUser.OpenSubKey(Reg)){
            if(prior!=null&&!String.Equals(Target,prior.GetValue("InstallLocation") as string,StringComparison.OrdinalIgnoreCase))
                throw new IOException("卸载信息与当前目录不匹配。");
            if(prior==null)undo.Push(delegate{
                using(var k=Registry.CurrentUser.OpenSubKey(Reg))
                    if(k==null||k.ValueCount!=0||k.SubKeyCount!=0)return;
                Registry.CurrentUser.DeleteSubKey(Reg,false);
            });
        }
        using(var key=Registry.CurrentUser.CreateSubKey(Reg)){
            foreach(var field in new[]{"InstallLocation","DisplayName","DisplayVersion","DisplayIcon","UninstallString","NoModify","NoRepair"}){
                string name=field;
                var old=key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                var kind=old==null?RegistryValueKind.Unknown:key.GetValueKind(name);
                undo.Push(delegate{
                    using(var k=Registry.CurrentUser.OpenSubKey(Reg,true)){
                        if(old==null)k.DeleteValue(name,false);
                        else k.SetValue(name,old,kind);
                    }
                });
            }
            string command="\""+Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe")+
                "\" -NoProfile -ExecutionPolicy Bypass -File \""+Path.Combine(Target,"Uninstall.ps1")+"\"";
            key.SetValue("InstallLocation",Target);
            key.SetValue("DisplayName",Product);
            key.SetValue("DisplayVersion",System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(Target,AppFile)).ProductVersion??"");
            key.SetValue("DisplayIcon",Path.Combine(Target,AppFile));
            key.SetValue("UninstallString",command);
            key.SetValue("NoModify",1);key.SetValue("NoRepair",1);
#if SANDBOX
            if(File.Exists(@"C:\force-registration-rollback"))throw new IOException("Test registration rollback");
#endif
        }
    }
    static void PublishMetadata(string root,string name,string backup,List<string> saved,Stack<Action> undo){
        var fresh=Path.Combine(root,name);
        var path=Path.Combine(Target,name);
        PlainFile(path);
        if(File.Exists(path)){
            Directory.CreateDirectory(backup);DirectoryOnly(backup);
            var old=Path.Combine(backup,name);
            File.Replace(fresh,path,old);saved.Add(old);
            undo.Push(delegate{File.Replace(old,path,null);});
        }else{
            var digest=Hash(fresh);
            File.Move(fresh,path);
            undo.Push(delegate{if(File.Exists(path)&&Hash(path)==digest)File.Delete(path);});
        }
    }
    private static void Commit(string root,string desktop,string startup,Action<Stack<Action>> register){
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
        bool changeLibrary=false;
        if(!String.IsNullOrEmpty(AnimeTarget)){
            var anime=CheckAnimePath(AnimeTarget);
            CheckSeparate(Target,anime);
            var pointer=Path.Combine(Target,"library.path");
            PlainFile(pointer);
            changeLibrary=!File.Exists(pointer)||File.ReadAllText(pointer).Trim()!=anime;
            Directory.CreateDirectory(anime);DirectoryOnly(anime);
            if(changeLibrary)File.WriteAllText(Path.Combine(root,"library.path"),anime,Utf8);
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
                    // A byte-identical shipped file is still ours: record it so
                    // a later version may replace it and uninstall may remove it.
                    if(old==digest){owned[name]=digest;continue;}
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
                var dir=auto?startup:desktop;
                if(dir==null)continue;
                var path=Path.Combine(dir,Product+".lnk");
                if(Occupied(path)){
                    if(!MatchesShortcut(path,auto))throw new IOException("快捷方式已被占用，未覆盖原文件。");
                    owned[link]=Hash(path);
                    continue;
                }
                var checksum=Shortcut(dir,auto);
                owned[link]=checksum;
                undo.Push(delegate{if(File.Exists(path)&&Hash(path)==checksum)File.Delete(path);});
            }
            var lines=new List<string>();
            foreach(var item in owned)lines.Add(item.Value+" "+item.Key);
            var fresh=Path.Combine(root,Receipt);
            File.WriteAllLines(fresh,lines.ToArray(),Utf8);
            if(changeLibrary)PublishMetadata(root,"library.path",backup,saved,undo);
            PublishMetadata(root,Receipt,backup,saved,undo);
            register(undo);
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
