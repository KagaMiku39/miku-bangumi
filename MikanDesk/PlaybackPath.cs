using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

// PotPlayer (and some shell handlers) still pass paths through the legacy
// 260-character Win32 limit. When a downloaded file is deeper than that,
// expose its directory through a short junction that lives under our own
// local data folder and hand the shorter path to the player. The original
// files, names and folders stay untouched.
static class PlaybackPath {
    internal const int LegacyMaxPath=260;
    const uint GenericWrite=0x40000000,OpenExisting=3,BackupSemantics=0x02000000,OpenReparsePoint=0x00200000;
    const uint SetReparsePoint=0x000900A4,MountPointTag=0xA0000003;
    static readonly IntPtr InvalidHandle=new(-1);
    static readonly object Gate=new();
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateFileW(string name,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool DeviceIoControl(IntPtr handle,uint code,byte[] input,int inputSize,IntPtr output,int outputSize,out int returned,IntPtr overlapped);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool CloseHandle(IntPtr handle);
    internal static string DefaultRoot=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MikuBangumi",".play");
    internal static string ForPlayer(string file)=>ForPlayer(file,DefaultRoot);
    internal static string ForPlayer(string file,string aliasRoot){
        string full=Path.GetFullPath(file);
        if(full.Length<LegacyMaxPath||!File.Exists(full))return full;
        string dir=Path.GetDirectoryName(full)!;
        string alias=Path.Combine(Path.GetFullPath(aliasRoot),AliasName(dir));
        string mapped=Path.Combine(alias,Path.GetFileName(full));
        if(mapped.Length>=LegacyMaxPath)return full;
        try{
            lock(Gate){
                Directory.CreateDirectory(aliasRoot);
                if(!UseAlias(alias,dir))return full;
                return File.Exists(mapped)?mapped:full;
            }
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException){
            return full;
        }
    }
    internal static string AliasName(string dir){
        byte[] hash=SHA256.HashData(Encoding.UTF8.GetBytes(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)).ToUpperInvariant()));
        return Convert.ToHexString(hash.AsSpan(0,8)).ToLowerInvariant();
    }
    // A junction we can reuse is one that is still a reparse point and resolves
    // to the requested directory. Never replace a real directory: it may hold
    // unrelated data, so the caller falls back to the original path instead.
    static bool UseAlias(string alias,string target){
        if(Exists(alias)){
            if(!IsReparse(alias))return false;
            string? existing=null;
            try{existing=new DirectoryInfo(alias).ResolveLinkTarget(false)?.FullName;}catch(IOException){}
            if(existing!=null&&Same(existing,target))return true;
            Directory.Delete(alias);
        }
        Directory.CreateDirectory(alias);
        try{
            if(CreateJunction(alias,target))return true;
        }catch(IOException){}
        try{Directory.Delete(alias);}catch(IOException){}
        return false;
    }
    static bool Exists(string path){
        try{return (File.GetAttributes(path)&FileAttributes.Directory)!=0;}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException){return false;}
    }
    static bool IsReparse(string path){
        try{return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException){return false;}
    }
    static bool Same(string left,string right)=>string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),StringComparison.OrdinalIgnoreCase);
    internal static bool CreateJunction(string link,string target){
        string substitute=@"\??\"+target;
        byte[] sub=Encoding.Unicode.GetBytes(substitute),print=Encoding.Unicode.GetBytes(target);
        int data=8+sub.Length+2+print.Length+2;
        if(data>ushort.MaxValue)return false;
        byte[] buffer=new byte[8+data];
        BitConverter.GetBytes(MountPointTag).CopyTo(buffer,0);
        BitConverter.GetBytes((ushort)data).CopyTo(buffer,4);
        BitConverter.GetBytes((ushort)0).CopyTo(buffer,8);
        BitConverter.GetBytes((ushort)sub.Length).CopyTo(buffer,10);
        BitConverter.GetBytes((ushort)(sub.Length+2)).CopyTo(buffer,12);
        BitConverter.GetBytes((ushort)print.Length).CopyTo(buffer,14);
        sub.CopyTo(buffer,16);
        print.CopyTo(buffer,16+sub.Length+2);
        IntPtr handle=CreateFileW(link,GenericWrite,0,IntPtr.Zero,OpenExisting,BackupSemantics|OpenReparsePoint,IntPtr.Zero);
        if(handle==InvalidHandle)return false;
        try{return DeviceIoControl(handle,SetReparsePoint,buffer,buffer.Length,IntPtr.Zero,0,out _,IntPtr.Zero);}
        finally{CloseHandle(handle);}
    }
}
