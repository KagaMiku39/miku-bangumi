using System.Text.Json;

partial class Desk {
    static async Task<List<DirectRelease>> GardenReleases(AliasIndex index,string query,CancellationToken token){
        string url="https://api.animes.garden/resources?page=1&pageSize=80&search="+Uri.EscapeDataString(query);
        byte[] bytes=await DirectHttp.GetByteArrayAsync(url,token).ConfigureAwait(false);
        return ParseGarden(index,bytes);
    }
    internal static List<DirectRelease> ParseGarden(string name,byte[] bytes)=>ParseGarden(new AliasIndex("",name),bytes);
    internal static List<DirectRelease> ParseGarden(AliasIndex index,byte[] bytes){
        using var json=JsonDocument.Parse(bytes);
        List<DirectRelease> matches=[];
        if(json.RootElement.ValueKind!=JsonValueKind.Object||!json.RootElement.TryGetProperty("resources",out var rows)||rows.ValueKind!=JsonValueKind.Array)return matches;
        static string Field(JsonElement row,string key)=>row.TryGetProperty(key,out var s)&&s.ValueKind==JsonValueKind.String?s.GetString()!:"";
        foreach(var row in rows.EnumerateArray().Take(80)){
            if(row.ValueKind!=JsonValueKind.Object||Field(row,"type")!="动画")continue;
            string title=Field(row,"title");
            if(!TryMagnetHash(Field(row,"magnet"),out var hash))continue;
            var a=index.AnalyzeCandidate(title);
            if(a.episode<=0||!row.TryGetProperty("size",out var size)||size.ValueKind!=JsonValueKind.Number||!size.TryGetInt64(out long length)||length<=0)continue;
            matches.Add(new("AnimeGarden",title,hash,"","magnet:?xt=urn:btih:"+hash,a.episode,a.score,length));
        }
        return matches;
    }
}
