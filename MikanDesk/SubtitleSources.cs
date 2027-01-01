using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;

partial class Desk {
    static readonly SubtitleCatalog AutoCatalog=new();
    static readonly SemaphoreSlim SubtitleSearchGate=new(2);
    static readonly ReleaseCache SubtitleFeeds=new(FindSubtitledForeign,()=>Environment.TickCount64);
    static readonly Dictionary<string,(long Until,SubtitleEntry Entry,byte[] Data)> subtitleCache=new();

    // Only compare an explicit first-season alias from the verified animation.
    // Exclude extras, packs and conflicting resolutions, even with an exact subtitle.
    internal static int ForeignEpisode(string title,string[] names){
        if(title.Length>420||Feed.BonusTitle(title.Normalize(NormalizationForm.FormKC))||title.Any(char.IsControl)||!Regex.IsMatch(title,@"(?i)(?<!\d)1080p(?!\d)")||
            Regex.IsMatch(title,@"(?i)2160|1440|4320|\b[48]k\b|合集|全集|简|繁|(?<![a-z])(?:chs|cht|jpsc|jptc|zh|ncop|nced|movie|batch|ova|special|dubbed|trailer|recap)(?![a-z])"))return 0;
        string stem=VideoStem(title);
        if(SubtitleCatalog.Key(stem) is not {Season:1} key)return 0;
        return names.Any(n=>AliasIndex.SameAlias(n,key.Name))?key.Number:0;
    }
    static string VideoStem(string name)=>IsVideo(name)?Path.GetFileNameWithoutExtension(name):name;
    internal static bool ValidAss(byte[] data,SubtitleEntry entry){
        if(data.Length!=entry.Size||data.Length is <64 or >4194304)return false;
        string text=new UTF8Encoding(false,true).GetString(data).TrimStart('\uFEFF');
        return text.StartsWith("[Script Info]",StringComparison.OrdinalIgnoreCase)&&!text.Contains('\0')&&
            text.Contains("[Events]",StringComparison.OrdinalIgnoreCase)&&!Regex.IsMatch(text,@"(?im)^\s*\[(fonts|graphics)\]")&&
            Timing.Onsets(text).Length>=15;
    }
    static async Task<SearchResult> FindSubtitledForeign(AliasIndex index,string query){
        if(index.ForeignSubject is not {} subject)return new([],"");
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(7));
        var token=limit.Token;
        List<DirectRelease> found=[];
        try{
            await SubtitleSearchGate.WaitAsync(token).ConfigureAwait(false);
            try{
                var detail=await ForeignSearch.Detail(subject.Id,token).ConfigureAwait(false);
                var names=ForeignReleaseSearch.ReadNames(subject,detail);
                var term=names.Select(ForeignReleaseSearch.Keyword).FirstOrDefault(k=>k.Length>=5);
                if(term==null)return new([],"");
                string url="https://nyaa.si/?page=rss&q="+Uri.EscapeDataString(term)+"&c=1_0&f=0";
                var feed=await PublicFeeds.Get(url,token,index.Id).ConfigureAwait(false);
                var candidates=ParseNyaa(index.WithForeign(names),feed,names)
                    .Where(r=>r.Seeders>0&&r.Size is >0 and <=2147483648)
                    .OrderByDescending(r=>r.Episode).ThenByDescending(r=>r.Seeders).Take(6);
                foreach(var row in candidates){
                    token.ThrowIfCancellationRequested();
                    try{
                        var stem=VideoStem(row.Title);
                        var match=await AutoCatalog.Find(stem,token).ConfigureAwait(false);
                        if(match==null||match.Suffix!=".chs.ass")continue;
                        var seed=await DirectHttp.GetByteArrayAsync(row.TorrentUrl,token).ConfigureAwait(false);
                        var meta=TorrentGuard.Inspect(seed,row.Hash);
                        if(meta.Files.Length!=1||!IsVideo(meta.Files[0])||meta.Size>2147483648)continue;
                        var file=Path.GetFileName(meta.Files[0]);
                        if(ForeignEpisode(file,names)!=row.Episode||
                            SubtitleCatalog.Key(VideoStem(file))!=SubtitleCatalog.Key(stem)||
                            match.Cross&&!file.EndsWith(".mkv",StringComparison.OrdinalIgnoreCase))continue;
                        var data=await SubtitleCatalog.Fetch(match,token).ConfigureAwait(false);
                        if(!ValidAss(data,match))continue;
                        lock(subtitleCache){
                            if(subtitleCache.Count>=12)subtitleCache.Remove(subtitleCache.MinBy(x=>x.Value.Until).Key);
                            subtitleCache[row.Hash]=(Environment.TickCount64+3600000,match,data);
                        }
                        found.Add(row with{Title=file,Sidecar=true,CrossVersion=match.Cross,Size=meta.Size,Score=match.Bilingual?200:300});
                        if(found.Count>=2)break;
                    }catch(Exception e)when(e is HttpRequestException or InvalidDataException or IOException or ArgumentException or FormatException){}
                }
            }finally{SubtitleSearchGate.Release();}
        }catch(Exception e)when(e is not OutOfMemoryException){return new(found,"外挂候选暂不可用");}
        return new(found,"");
    }
    static async Task<SearchResult> MergeSubtitles(SearchResult primary,Task<SearchResult>? lookup,CancellationToken token){
        if(lookup==null)return primary;
        try{
            // If the latest only has bare magnets or an empty swarm, allow
            // time for an exact subtitle match before committing a weak source.
            int latest=primary.Rows.Select(r=>r.Episode).DefaultIfEmpty().Max();
            bool ready=primary.Rows.Any(r=>r.Episode==latest&&r.Source=="NYAA"&&r.Seeders>=5);
            var extra=await lookup.WaitAsync(TimeSpan.FromMilliseconds(ready?450:3000),token).ConfigureAwait(false);
            if(extra.Rows.Count>0)return new(MergeReleases(primary.Rows.Concat(extra.Rows)),primary.Error);
        }catch(Exception e)when(e is TimeoutException or OperationCanceledException){}
        return primary;
    }
}
