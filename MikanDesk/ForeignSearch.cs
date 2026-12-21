using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;

// Manual backfill only. A foreign title is a search key, never proof of subtitles.
sealed class ForeignReleaseSearch(Func<int,CancellationToken,Task<byte[]>> metadata,ReleaseCache releases){
    readonly Dictionary<int,(long Until,byte[] Json)> details=new();
    static readonly Regex Latin=new(@"\A[A-Za-z0-9][A-Za-z0-9 !?,.'’:\-]{4,119}\z",RegexOptions.CultureInvariant);
    static readonly Regex Related=new(@"\b(?:ova|oad|ona|specials?|shorts?|recap|movie|film|trailer|pv|spin[ -]?off|part|season|cour|s\d+|ii|iii|iv)\b| \d+$",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static string[] ReadNames(BangumiSubject subject,byte[] bytes){
        using var doc=JsonDocument.Parse(bytes);
        var root=doc.RootElement;
        static bool Number(JsonElement v,string key,int n)=>v.TryGetProperty(key,out var val)&&
            val.ValueKind==JsonValueKind.Number&&val.TryGetInt32(out int value)&&value==n;
        static string Text(JsonElement v,string key)=>v.ValueKind==JsonValueKind.Object&&v.TryGetProperty(key,out var t)&&
            t.ValueKind==JsonValueKind.String?t.GetString()!:"";
        if(!subject.VerifiedAnime||subject.Id<=0||root.ValueKind!=JsonValueKind.Object||
            !Number(root,"type",2)||!Number(root,"id",subject.Id)||Text(root,"name")!=subject.Name||
            Text(root,"name_cn")!=subject.NameCn||Text(root,"platform") is not ("TV" or "WEB")||
            !root.TryGetProperty("infobox",out var box)||box.ValueKind!=JsonValueKind.Array)return [];
        List<string> names=[];
        foreach(var field in box.EnumerateArray()){
            if(Text(field,"key")!="别名"||!field.TryGetProperty("value",out var values)||values.ValueKind!=JsonValueKind.Array)continue;
            foreach(var item in values.EnumerateArray()){
                var name=Text(item,"v").Trim();
                if(!Latin.IsMatch(name)||Related.IsMatch(name)||name.Count(char.IsAsciiLetter)<5||
                    name.Contains("--")||names.Any(n=>AliasIndex.SameAlias(n,name)))continue;
                names.Add(name);
                if(names.Count==6)return names.ToArray();
            }
        }
        return names.ToArray();
    }
    // Keep the alias intact for strict comparison, shorten only the query, at word boundaries.
    internal static string Keyword(string name){
        var words=Regex.Matches(name.Split(':')[0],@"[a-zA-Z0-9]+").Select(m=>m.Value).Take(6);
        return string.Join(' ',words);
    }
    internal async Task<byte[]> Detail(int id,CancellationToken token){
        lock(details)if(details.TryGetValue(id,out var item)&&item.Until>Environment.TickCount64)return item.Json;
        var bytes=await metadata(id,token).ConfigureAwait(false);
        if(bytes.Length>256*1024)throw new InvalidDataException();
        lock(details){
            if(details.Count>=32)details.Remove(details.MinBy(e=>e.Value.Until).Key);
            details[id]=(Environment.TickCount64+3600000,bytes);
        }
        return bytes;
    }
    internal async Task<SearchResult> Supplement(AliasIndex index,string query,SearchResult primary,CancellationToken token){
        if(index.ForeignSubject is not {} subject||token.IsCancellationRequested)return primary;
        try{
            var names=ReadNames(subject,await Detail(subject.Id,token).ConfigureAwait(false));
            var existing=index.Alternates(query).Prepend(query).ToArray();
            var keys=names.Select(Keyword).Where(k=>k.Length>=5&&!existing.Any(q=>AliasIndex.SameAlias(k,q)))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(k=>k.Contains(' ')).Take(2);
            var expanded=index.WithForeign(names);
            foreach(string key in keys){
                var extra=await releases.Get(expanded,key,token).ConfigureAwait(false);
                if(extra.Rows.Count>0)return new(Desk.MergeReleases(primary.Rows.Concat(extra.Rows)),primary.Error);
            }
            return primary;
        }catch(Exception ex)when(ex is OperationCanceledException or HttpRequestException or IOException or
            InvalidDataException or JsonException or XmlException or ArgumentException or InvalidOperationException){
            return primary;
        }
    }
}

partial class Desk {
    static readonly ForeignReleaseSearch ForeignSearch=new(
        (id,token)=>DirectHttp.GetByteArrayAsync($"https://api.bgm.tv/v0/subjects/{id}",token),
        new ReleaseCache(SearchForeign,()=>Environment.TickCount64));
    static async Task<SearchResult> SearchForeign(AliasIndex index,string query){
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await DirectGate.WaitAsync(timeout.Token).ConfigureAwait(false);
        try{return new(await NyaaReleases(index,query,timeout.Token).ConfigureAwait(false),"");}
        finally{DirectGate.Release();}
    }
}
