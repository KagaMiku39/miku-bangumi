// Compile-time stubs only: the test links Downloader.cs and never touches a
// running qBittorrent, real credentials, real disk cache or real preferences.
static class Host {
    public static bool BackgroundEngine(Func<bool> running)=>throw new InvalidOperationException("Tests must not edit a real profile");
    public static int Port=>18947;
    public static string Prefix=>@"C:\MikuDownloaderTests\Anime\";
    public static void Play(string file)=>throw new InvalidOperationException("Tests must not launch a player");
}
static class Feed {
    public static string Secret(string name)=>throw new InvalidOperationException("Tests must not read real credentials");
}
static class TorrentGuard {
    public static (long Size,string[] Files) Inspect(byte[] data,string hash,bool selective=false)=>(3,["a.mkv","b.mkv","[Fonts].zip"]);
    public static bool FontArchive(string path)=>path.EndsWith("[Fonts].zip",StringComparison.OrdinalIgnoreCase);
    public static void Validate(byte[] data,string hash,bool test=false){}
}
record Profile(int Down,int Up,int Jobs);
