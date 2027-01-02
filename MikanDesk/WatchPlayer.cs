using System.Runtime.InteropServices;
using static System.Runtime.InteropServices.CallingConvention;

// Load the installed 64-bit VLC 3 runtime from the same location as Host.FindVlc.
// No network control interface and no commands sent to an existing player.
sealed class WatchPlayer : IDisposable {
    static readonly object gate=new();
    static IntPtr library;
    IntPtr engine,player;
    const string Lib="libvlc";
    [DllImport(Lib,CallingConvention=Cdecl)] static extern IntPtr libvlc_new(int count,[MarshalAs(UnmanagedType.LPArray,ArraySubType=UnmanagedType.LPStr)]string[] args);
    [DllImport(Lib,CallingConvention=Cdecl)] static extern void libvlc_release(IntPtr engine);
    [DllImport(Lib,CallingConvention=Cdecl)] static extern IntPtr libvlc_media_new_path(IntPtr engine,[MarshalAs(UnmanagedType.LPUTF8Str)]string path);
    [DllImport(Lib,CallingConvention=Cdecl)] static extern IntPtr libvlc_media_new_location(IntPtr engine,[MarshalAs(UnmanagedType.LPUTF8Str)]string url);
    [DllImport(Lib,CallingConvention=Cdecl)] static extern void libvlc_media_release(IntPtr media);
    [DllImport(Lib,CallingConvention=Cdecl)] static extern IntPtr libvlc_media_player_new_from_media(IntPtr media);
    [DllImport(Lib,CallingConvention=Cdecl)] static extern void libvlc_media_player_release(IntPtr player);
    [DllImport(Lib,CallingConvention=Cdecl)] static extern void libvlc_media_player_set_hwnd(IntPtr player,IntPtr hwnd);
    [DllImport(Lib,CallingConvention=Cdecl)] static extern int libvlc_media_player_play(IntPtr player);
    [DllImport(Lib,CallingConvention=Cdecl)] static extern void libvlc_media_player_set_pause(IntPtr player,int pause);
    [DllImport(Lib,CallingConvention=Cdecl)] static extern void libvlc_media_player_set_time(IntPtr player,long ms);
    [DllImport(Lib,CallingConvention=Cdecl)] static extern long libvlc_media_player_get_time(IntPtr player);
    [DllImport(Lib,CallingConvention=Cdecl)] static extern long libvlc_media_player_get_length(IntPtr player);
    [DllImport(Lib,CallingConvention=Cdecl)] static extern int libvlc_media_player_get_state(IntPtr player);

    internal WatchPlayer(string exe,string source,IntPtr window){
        lock(gate){
            if(library==0){
                string dll=Path.Combine(Path.GetDirectoryName(exe)!,"libvlc.dll");
                if(System.Diagnostics.FileVersionInfo.GetVersionInfo(dll).FileMajorPart!=3)
                    throw new NotSupportedException("同步播放需要 VLC 3");
                library=NativeLibrary.Load(dll,typeof(WatchPlayer).Assembly,DllImportSearchPath.UseDllDirectoryForDependencies|DllImportSearchPath.System32);
                NativeLibrary.SetDllImportResolver(typeof(WatchPlayer).Assembly,(name,_,_)=>name==Lib?library:0);
            }
        }
        string[] args=["--ignore-config","--no-media-library","--no-video-title-show","--no-keyboard-events","--no-mouse-events","--quiet"];
        if(window==0)args=[..args,"--vout=dummy","--no-audio"];
        try{
            engine=libvlc_new(args.Length,args);
            if(engine==0)throw new InvalidOperationException("VLC 初始化失败");
            IntPtr media=Path.IsPathFullyQualified(source)?libvlc_media_new_path(engine,source):
                source.StartsWith("http://127.0.0.1:",StringComparison.Ordinal)?libvlc_media_new_location(engine,source):0;
            if(media==0)throw new IOException("媒体不可用");
            try{player=libvlc_media_player_new_from_media(media);}
            finally{libvlc_media_release(media);}
            if(player==0)throw new IOException("无法创建播放器");
            if(window!=0)libvlc_media_player_set_hwnd(player,window);
            if(libvlc_media_player_play(player)!=0)throw new IOException("无法播放");
        }catch{Dispose();throw;}
    }
    internal long Position=>libvlc_media_player_get_time(player);
    internal long Length=>libvlc_media_player_get_length(player);
    internal int State=>libvlc_media_player_get_state(player);
    internal void Seek(long ms)=>libvlc_media_player_set_time(player,ms);
    internal void Pause(bool pause)=>libvlc_media_player_set_pause(player,pause?1:0);
    internal void Follow(WatchState sample){
        if(State is not (3 or 4)||sample.Closed||!sample.Connected)return;
        if(Math.Abs(Position-sample.PositionMs)>(sample.Playing?700:175))Seek(sample.PositionMs);
        if((State==3)!=sample.Playing)Pause(!sample.Playing);
    }
    public void Dispose(){
        if(player!=0){libvlc_media_player_release(player);player=0;}
        if(engine!=0){libvlc_release(engine);engine=0;}
    }
}
