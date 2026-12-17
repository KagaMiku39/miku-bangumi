using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

// Manages only "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\米库追番.lnk".
// No registry values are read or written.
internal static class LoginShortcut
{
    internal const string ShortcutFileName="米库追番.lnk";
    const string TrayArguments="--tray";
    const string ShellProgId="WScript.Shell";

    internal static bool Enabled()=>Enabled(DefaultDirectory(),DefaultTarget());
    internal static void SetEnabled(bool enabled)=>SetEnabled(enabled,DefaultDirectory(),DefaultTarget());

    // Read-only overload used by the isolated tests. Any unreadable, foreign,
    // directory or reparse-point entry is simply "not enabled"; nothing is changed.
    internal static bool Enabled(string startupDirectory,string targetPath){
        string link=LinkPath(startupDirectory);
        FileAttributes? attr=ExistingAttributes(link);
        if(attr==null||IsReparse(attr.Value)||(attr.Value&FileAttributes.Directory)!=0)return false;
        return TryReadShortcut(link,out var linkInfo)&&IsOurs(linkInfo,targetPath);
    }

    internal static void SetEnabled(bool enabled,string startupDirectory,string targetPath){
        if(string.IsNullOrWhiteSpace(targetPath))throw new ArgumentException("快捷方式目标路径不能为空。",nameof(targetPath));
        string directory=Path.GetFullPath(startupDirectory);
        string link=LinkPath(directory);
        string target=Path.GetFullPath(targetPath);
        FileAttributes? attr=ExistingAttributes(link);

        if(!enabled){
            if(attr==null)return;
            ThrowIfProtected(link,attr.Value);
            if(!TryReadShortcut(link,out var info)||!IsOurs(info,target))throw ConflictException(link);
            try{File.Delete(link);}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
                throw new IOException($"无法移除登录快捷方式：{link}。未删除该文件，请检查文件权限。",ex);
            }
            return;
        }

        if(attr!=null){
            ThrowIfProtected(link,attr.Value);
            if(!TryReadShortcut(link,out var info)||!IsOurs(info,target))throw ConflictException(link);
            return; // Already points here with --tray: preserve bytes and timestamps.
        }

        try{Directory.CreateDirectory(directory);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException){
            throw new IOException($"无法创建当前用户的启动文件夹：{directory}。",ex);
        }
        // Save to a private temporary name first, then publish without overwrite.
        // This makes a racing same-name file a conflict instead of clobbering it.
        string temp=Path.Combine(directory,$".{ShortcutFileName}.{Guid.NewGuid():N}.tmp.lnk");
        try{
            WriteShortcut(temp,target);
            try{File.Move(temp,link,false);}
            catch(IOException ex) when(File.Exists(link)||Directory.Exists(link)){
                throw ConflictException(link,ex);
            }
        }
        catch(Exception ex) when(ex is not InvalidOperationException and not IOException){
            throw new InvalidOperationException($"无法创建登录快捷方式：{link}。请检查当前用户的启动文件夹权限。",ex);
        }
        finally{
            try{if(File.Exists(temp))File.Delete(temp);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        }
    }

    static string DefaultDirectory(){
        string dir=Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        if(string.IsNullOrWhiteSpace(dir))throw new InvalidOperationException("无法定位当前用户的启动文件夹。");
        return dir;
    }
    static string DefaultTarget(){
        string? path=Environment.ProcessPath;
        if(string.IsNullOrWhiteSpace(path))try{path=Process.GetCurrentProcess().MainModule?.FileName;}catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception){}
        if(string.IsNullOrWhiteSpace(path))throw new InvalidOperationException("无法确定当前米库追番程序路径。");
        return Path.GetFullPath(path);
    }
    static string LinkPath(string directory){
        if(string.IsNullOrWhiteSpace(directory))throw new ArgumentException("启动文件夹路径不能为空。",nameof(directory));
        return Path.Combine(Path.GetFullPath(directory),ShortcutFileName);
    }
    static FileAttributes? ExistingAttributes(string path){
        try{return File.GetAttributes(path);}
        catch(FileNotFoundException){return null;}
        catch(DirectoryNotFoundException){return null;}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException){
            throw new IOException($"无法检查登录快捷方式位置：{path}。未做任何修改。",ex);
        }
    }
    static bool IsReparse(FileAttributes attr)=>(attr&FileAttributes.ReparsePoint)!=0;
    static void ThrowIfProtected(string link,FileAttributes attr){
        if(IsReparse(attr))throw new InvalidOperationException($"登录自启链接位置是重解析点（符号链接或目录联接），为安全起见拒绝覆盖或删除：{link}");
        if((attr&FileAttributes.Directory)!=0)throw ConflictException(link);
    }
    static InvalidOperationException ConflictException(string link,Exception? inner=null)=>
        new($"登录自启链接位置被占用：{link} 已存在，但不是指向当前米库追番且参数为 --tray 的快捷方式。为避免覆盖或删除非自有文件，已停止。",inner);
    static bool IsOurs(in ShortcutInfo info,string targetPath){
        if(!SamePath(info.TargetPath,targetPath))return false;
        return string.Equals(info.Arguments.Trim(),TrayArguments,StringComparison.Ordinal);
    }
    static bool SamePath(string actual,string expected){
        if(string.IsNullOrWhiteSpace(actual)||string.IsNullOrWhiteSpace(expected))return false;
        string a=actual.Trim().Trim('"'),e=expected.Trim().Trim('"');
        try{a=Path.GetFullPath(a);e=Path.GetFullPath(e);}catch(Exception ex) when(ex is ArgumentException or NotSupportedException or PathTooLongException){}
        return string.Equals(a,e,StringComparison.OrdinalIgnoreCase);
    }

    readonly record struct ShortcutInfo(string TargetPath,string Arguments,string WorkingDirectory);
    static bool TryReadShortcut(string link,out ShortcutInfo info){
        info=default;
        object? shell=null,shortcut=null;
        try{
            shell=NewShell();
            shortcut=CreateShortcutObject(shell,link);
            info=new ShortcutInfo(
                Convert.ToString(GetProperty(shortcut,"TargetPath"),CultureInfo.InvariantCulture)??"",
                Convert.ToString(GetProperty(shortcut,"Arguments"),CultureInfo.InvariantCulture)??"",
                Convert.ToString(GetProperty(shortcut,"WorkingDirectory"),CultureInfo.InvariantCulture)??"");
            return true;
        }catch(Exception ex) when(ex is COMException or TargetInvocationException or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException){
            return false;
        }finally{Release(shortcut);Release(shell);}
    }
    static void WriteShortcut(string path,string target){
        object? shell=null,shortcut=null;
        try{
            shell=NewShell();
            shortcut=CreateShortcutObject(shell,path);
            SetProperty(shortcut,"TargetPath",target);
            SetProperty(shortcut,"Arguments",TrayArguments);
            SetProperty(shortcut,"WorkingDirectory",Path.GetDirectoryName(target)??Path.GetPathRoot(target)??"");
            SetProperty(shortcut,"Description","米库追番（登录后最小化到托盘）");
            shortcut.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,shortcut,null);
        }finally{Release(shortcut);Release(shell);}
    }
    static object NewShell(){
        var type=Type.GetTypeFromProgID(ShellProgId)??throw new InvalidOperationException("当前系统未注册 WScript.Shell，无法管理登录快捷方式。");
        return Activator.CreateInstance(type)??throw new InvalidOperationException("无法启动 WScript.Shell 来管理登录快捷方式。");
    }
    static object CreateShortcutObject(object shell,string path)=>
        shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path})
        ??throw new InvalidOperationException("WScript.Shell 未能返回快捷方式对象。");
    static object? GetProperty(object shortcut,string name)=>
        shortcut.GetType().InvokeMember(name,BindingFlags.GetProperty,null,shortcut,null);
    static void SetProperty(object shortcut,string name,string value)=>
        shortcut.GetType().InvokeMember(name,BindingFlags.SetProperty,null,shortcut,new object[]{value});
    static void Release(object? value){
        if(value==null)return;
        try{if(Marshal.IsComObject(value))Marshal.FinalReleaseComObject(value);}catch(Exception ex) when(ex is InvalidOperationException or ArgumentException){}
    }
}
