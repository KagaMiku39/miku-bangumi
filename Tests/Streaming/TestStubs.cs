// Compile-time stubs only: the streaming tests link Downloader.cs and
// Streaming.cs and never touch a real qB profile, credentials or players.
static class Host {
    public static bool BackgroundEngine(Func<bool> running)=>throw new InvalidOperationException("Tests must not edit a real profile");
    public static int Port=>18947;
    public static string Prefix=>@"C:\MikuStreamingTests\Anime\";
    public static void Play(string file)=>throw new InvalidOperationException("Tests must not launch a player");
}
static class Feed {
    public static string Secret(string name)=>throw new InvalidOperationException("Tests must not read real credentials");
}
static class TorrentGuard {
    public static (long Size,string[] Files) Inspect(byte[] data,string hash,bool selective=false)=>(3,["a.mkv"]);
    public static bool FontArchive(string path)=>path.EndsWith("[Fonts].zip",StringComparison.OrdinalIgnoreCase);
    public static void Validate(byte[] data,string hash,bool test=false){}
}
record Profile(int Down,int Up,int Jobs);
