using System.Text.RegularExpressions;
using System.Net.Http;

partial class Desk {
    internal static DirectRelease? SeedFallback(DirectRelease failed,IEnumerable<DirectRelease> rows,Func<string,bool> used)=>
        rows.Where(r=>r.Source=="NYAA"&&r.Episode==failed.Episode&&r.Episode>0&&r.Seeders>0&&r.Score>=100&&
                !r.Sidecar&&!r.CrossVersion&&!r.Hash.Equals(failed.Hash,StringComparison.OrdinalIgnoreCase)&&
                r.TorrentUrl.Length>0&&!used(r.Hash))
            .OrderByDescending(InitialUtility).FirstOrDefault();
    // A complete list of bare magnets can still be missing all healthy releases.
    // Cache the season query across episodes and restrict fallback to one episode.
    static readonly ReleaseCache ExactFeeds=CreateExactFeeds(NyaaReleases);
    static ReleaseCache CreateExactFeeds(Func<AliasIndex,string,CancellationToken,Task<List<DirectRelease>>> read)=>new(async (index,q)=>{
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(6));
        try{
            await DirectGate!.WaitAsync(timeout.Token).ConfigureAwait(false);
            try{return new(await read(index,q,timeout.Token).ConfigureAwait(false),"");}
            finally{DirectGate.Release();}
        }catch(Exception e)when(e is HttpRequestException or IOException or InvalidDataException or OperationCanceledException or System.Xml.XmlException){
            return new([],"备选检索失败");
        }
    },()=>Environment.TickCount64);
    static string SearchName(AliasIndex index,string query)=>index.Alternates(query)
        .FirstOrDefault(x=>Regex.IsMatch(x,@"[\u3040-\u30ff]"))??index.Alternate(query)??query;
    // On translated calendar titles a 12-character search can contain the
    // very word that differs across translations. Reuse one season-wide RSS
    // query; the returned titles still go through the full AliasIndex.
    internal static string? TranslatedKeyword(AliasIndex index){
        if(index.ForeignSubject is not {MatchedAlias:not null,NameCn:{Length:>=12} cn})return null;
        return cn[..8].All(c=>c is >= '一' and <= '鿿')?cn[..8]:null;
    }
    static async Task<SearchResult> SeasonSeeds(AliasIndex index,string query,CancellationToken token,ReleaseCache feeds){
        var primary=feeds.Get(index,SearchName(index,query)+" 1080p",token);
        if(TranslatedKeyword(index) is not {} keyword||keyword==query)return await primary.ConfigureAwait(false);
        var translated=feeds.Get(index,keyword,token);
        return CombineSearch(await Task.WhenAll(primary,translated).ConfigureAwait(false));
    }
    static SearchResult CombineSearch(params SearchResult[] feeds)=>new(
        MergeReleases(feeds.SelectMany(x=>x.Rows)),
        string.Join("，",feeds.Select(x=>x.Error).Where(x=>x.Length>0).Distinct()));
    // The RSS feed is capped and ignores page numbers. A subtitle-specific
    // query reaches earlier episodes without relaxing any title or season checks.
    static async Task<SearchResult> SeasonCatalog(AliasIndex index,string query,bool backfill){
        var recent=SeasonSeeds(index,query,CancellationToken.None,ExactFeeds);
        if(!backfill)return await recent.ConfigureAwait(false);
        var chinese=ExactFeeds.Get(index,SearchName(index,query)+" 1080p CHS",CancellationToken.None);
        var rows=await Task.WhenAll(recent,chinese).ConfigureAwait(false);
        return CombineSearch(rows);
    }
    internal static async Task<SearchResult> RecoveryCandidates(AliasIndex index,string query,Job job,CancellationToken token,Func<string,bool>? used=null){
        var primary=await SeasonSeeds(index,query,token,ExactFeeds);
        bool Has(SearchResult r)=>r.Rows.Any(row=>row.Episode==job.Episode&&row.Hash!=job.Hash&&row.Seeders>0&&row.Source=="NYAA"&&row.Score>=100&&used?.Invoke(row.Hash)!=true);
        if(Has(primary))return primary;
        var chinese=await ExactFeeds.Get(index,SearchName(index,query)+" 1080p CHS",token);
        if(Has(chinese))return CombineSearch(primary,chinese);
        var specific=await ExactFeeds.Get(index,$"{SearchName(index,query)} {job.Episode:00}",token);
        if(Has(specific))return CombineSearch(primary,chinese,specific);
        var fallback=await Releases.Find(index,query,job.Episode-1,token);
        return CombineSearch(primary,chinese,specific,fallback);
    }

    // A single episode plus creditless opening/ending extras, never a range.
    static readonly Regex WithCredits=new(@"\[(?<ep>\d{1,3})/NCOPED_\d{1,2}\]",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex CreditSuffix=new(@"\+\[NCOP_ED_\d{1,2}\]\s*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static bool HasCredits(string title)=>WithCredits.IsMatch(title)||CreditSuffix.IsMatch(title);
    internal static string EpisodeTitle(string title)=>WithCredits.Replace(CreditSuffix.Replace(title,""),m=>"["+m.Groups["ep"].Value+"]");
    internal static string[]? EpisodeFiles(DirectRelease release,string[] paths){
        var credit=WithCredits.Match(release.Title);
        if(!credit.Success&&!CreditSuffix.IsMatch(release.Title)){
            if(!paths.Any(TorrentGuard.FontArchive))return null;
            if(release.Episode<=0||paths.Count(IsVideo)!=1)throw new InvalidDataException();
            return paths.Where(p=>!TorrentGuard.FontArchive(p)).ToArray();
        }
        int n=release.Episode;
        if(n<=0||credit.Success&&(!int.TryParse(credit.Groups["ep"].Value,out var tagged)||tagged!=n))throw new InvalidDataException();
        var videos=paths.Where(IsVideo).ToArray();
        var main=videos.Where(file=>Regex.IsMatch(Path.GetFileName(file),@"\[0*"+n+@"\]")&&
            Regex.IsMatch(Path.GetFileName(file),@"(?i)(?<!\d)1080p")).ToArray();
        if(main.Length!=1||videos.Except(main).Any(file=>!Regex.IsMatch(Path.GetFileName(file),@"(?i)\[NCOP_ED_\d+\]")))
            throw new InvalidDataException("无法确认正片");
        var stem=Path.ChangeExtension(main[0],null)+".";
        return paths.Where(file=>file==main[0]||file.StartsWith(stem,StringComparison.OrdinalIgnoreCase)&&
            Path.GetExtension(file).ToLowerInvariant() is ".ass" or ".srt" or ".ssa").ToArray();
    }
}
