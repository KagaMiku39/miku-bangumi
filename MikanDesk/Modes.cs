using System.Runtime.InteropServices;
using System.Text.Json;

enum Choice { Auto, Quiet, Fast }
record ModeConfig(Choice Choice=Choice.Fast, int IdleMinutes=5, int QuietKiB=1024, int FastJobs=12,
    bool RecentFirst=true,bool IdleBoost=true,bool Adaptive=true) {
    const string FileName="modes.json",Backup=FileName+".bak";
    bool recovered;
    static ModeConfig? LoadFile(string path){
        try{
            if(!File.Exists(path))return null;
            var c=JsonSerializer.Deserialize<ModeConfig>(File.ReadAllBytes(path));
            if(c!=null&&Enum.IsDefined(c.Choice)&&c.IdleMinutes is >=1 and <=60&&c.QuietKiB is >=128 and <=16384&&c.FastJobs is >=1 and <=12)return c;
        }catch{}
        return null;
    }
    static void EnsureBackup(){
        if(File.Exists(Backup)&&LoadFile(Backup)!=null)return;
        try{File.Copy(FileName,Backup,true);}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
    }
    public static ModeConfig Load(){
        if(!File.Exists(FileName)&&!File.Exists(Backup))return new();
        var c=LoadFile(FileName);
        if(c!=null){EnsureBackup();return c;}
        c=LoadFile(Backup);
        if(c!=null){c.recovered=true;return c;}
        Sync.Note("模式配置不可读且没有可用备份，已使用默认模式。");
        return new(){recovered=true};
    }
    public void Save(){
        string tmp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                JsonSerializer.Serialize(stream,this);stream.Flush(true);
            }
            if(File.Exists(FileName)){
                // The settings dialog rebuilds a ModeConfig with `new`, which
                // loses the private recovered flag. Check the file on disk as
                // well so a damaged primary still goes to .corrupt instead of
                // overwriting the last good backup.
                bool preserve=recovered||LoadFile(FileName)==null;
                File.Replace(tmp,FileName,preserve?FileName+".corrupt":Backup);
                if(preserve)EnsureBackup();
            }else{
                File.Copy(tmp,Backup,true);
                File.Move(tmp,FileName);
            }
            recovered=false;
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public bool Fast(double seconds,bool playback)=>Choice==Choice.Fast ||
        Choice==Choice.Auto && seconds>=IdleMinutes*60 && !playback;
    public Profile Get(bool fast)=>fast ? new(0,IdleUpload.Base,FastJobs) : new(QuietKiB*1024,64*1024,Math.Min(2,FastJobs));
}
record Profile(int Down,int Up,int Jobs);

sealed class Activity {
    [StructLayout(LayoutKind.Sequential)] struct Input{public uint Size,Time;}
    [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref Input input);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Devices{
        void Enumerate(int flow,int mask,out IntPtr devices);
        void GetDefaultAudioEndpoint(int flow,int role,out Device device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Device{void Activate(ref Guid id,int context,IntPtr args,[MarshalAs(UnmanagedType.IUnknown)] out object value);}
    [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Volume{void GetPeakValue(out float level);}
    long lastSound=-100000;
    public double IdleSeconds{
        get{
            var info=new Input{Size=(uint)Marshal.SizeOf<Input>()};
            return GetLastInputInfo(ref info)?unchecked((uint)Environment.TickCount-info.Time)/1000d:0;
        }
    }
    internal static bool CanShowUpdate()=>SHQueryUserNotificationState(out int mode)==0&&mode==5;
    // Read only the current render endpoint's volume meter. No samples or input events are collected.
    public bool Playback(){
        if(SHQueryUserNotificationState(out int mode)==0 && mode is 3 or 4)return true;
        Devices? devices=null;Device? device=null;object? value=null;
        try{
            devices=(Devices)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!)!;
            devices.GetDefaultAudioEndpoint(0,1,out device);
            var id=typeof(Volume).GUID;
            device.Activate(ref id,23,IntPtr.Zero,out value);
            ((Volume)value).GetPeakValue(out float level);
            if(level>0.0005f)lastSound=Environment.TickCount64;
        }catch(COMException){}catch(InvalidCastException){}
        finally{
            foreach(var obj in new object?[]{value,device,devices})if(obj!=null&&Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);
        }
        return Environment.TickCount64-lastSound<60000;
    }
}
