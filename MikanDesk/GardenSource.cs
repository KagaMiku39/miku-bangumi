using System.Text.Json;

partial class Desk {
    // Snapshot from the user-supplied DeSireFire/animeTrackerList AT_best.txt
    // (2026-12-18 fetch). Only used for AnimeGarden magnets that contain no
    // tracker at all; private-tracker candidates and wss entries are omitted.
    // Source: https://github.com/DeSireFire/animeTrackerList
    static readonly string[] PublicAnimeTrackers=[
        "http://tracker.gbitt.info/announce","https://tracker.lilithraws.cf/announce",
        "https://tracker1.520.jp/announce","https://tr.burnabyhighstar.com/announce",
        "http://tk.greedland.net/announce","http://trackme.theom.nz:80/announce",
        "https://tracker.foreverpirates.co:443/announce","http://tracker3.ctix.cn:8080/announce",
        "https://tracker.loligirl.cn/announce","https://tr.abir.ga/announce",
        "http://tracker.electro-torrent.pl/announce","http://1337.abcvg.info/announce",
        "https://trackme.theom.nz:443/announce","https://tracker.tamersunion.org:443/announce",
        "https://tr.abiir.top/announce","https://tracker.kuroy.me:443/announce",
        "https://1337.abcvg.info:443/announce","http://torrentsmd.com:8080/announce",
        "https://tracker.gbitt.info/announce","udp://tracker.sylphix.com:6969/announce"
    ];
    internal static string WithPublicTrackers(string magnet){
        if(!magnet.StartsWith("magnet:?",StringComparison.OrdinalIgnoreCase)||
            magnet.Contains("&tr=",StringComparison.OrdinalIgnoreCase))return magnet;
        var extra=new System.Text.StringBuilder(magnet);
        foreach(string tracker in PublicAnimeTrackers){
            if(!Uri.TryCreate(tracker,UriKind.Absolute,out var uri)||
                uri.Scheme is not ("http" or "https" or "udp")||string.IsNullOrEmpty(uri.Host))continue;
            extra.Append("&tr=").Append(Uri.EscapeDataString(tracker));
        }
        return extra.ToString();
    }
    static async Task<List<DirectRelease>> GardenReleases(DirectSubscription sub,CancellationToken token){
        string url="https://api.animes.garden/resources?page=1&pageSize=80&search="+Uri.EscapeDataString(sub.Query);
        byte[] bytes=await DirectHttp.GetByteArrayAsync(url,token).ConfigureAwait(false);
        return ParseGarden(sub.Title,bytes);
    }
    internal static List<DirectRelease> ParseGarden(string name,byte[] bytes){
        using var json=JsonDocument.Parse(bytes);
        List<DirectRelease> matches=[];
        if(json.RootElement.ValueKind!=JsonValueKind.Object||!json.RootElement.TryGetProperty("resources",out var rows)||rows.ValueKind!=JsonValueKind.Array)return matches;
        static string Field(JsonElement row,string key)=>row.TryGetProperty(key,out var s)&&s.ValueKind==JsonValueKind.String?s.GetString()!:"";
        foreach(var row in rows.EnumerateArray().Take(80)){
            if(row.ValueKind!=JsonValueKind.Object||Field(row,"type")!="动画")continue;
            string title=Field(row,"title");
            if(title.Length>512||!RelevantDirect(name,title)||!TryMagnetHash(Field(row,"magnet"),out var hash))continue;
            var a=Feed.Analyze(title);
            if(a.episode<=0||!row.TryGetProperty("size",out var size)||size.ValueKind!=JsonValueKind.Number||!size.TryGetInt64(out long length)||length<=0)continue;
            matches.Add(new("AnimeGarden",title,hash,"","magnet:?xt=urn:btih:"+hash,a.episode,a.score,length));
        }
        return matches;
    }
}
