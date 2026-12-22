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
    static readonly ReleaseCache ExactFeeds=new(async (index,q)=>{
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(6));
        try{
            await DirectGate!.WaitAsync(timeout.Token).ConfigureAwait(false);
            try{return new(await NyaaReleases(index,q,timeout.Token).ConfigureAwait(false),"");}
            finally{DirectGate.Release();}
        }catch(Exception e)when(e is HttpRequestException or IOException or OperationCanceledException or System.Xml.XmlException){
            return new([],"备选检索失败");
        }
    },()=>Environment.TickCount64);
    static string SearchName(AliasIndex index,string query)=>index.Alternates(query)
        .FirstOrDefault(x=>Regex.IsMatch(x,@"[\u3040-\u30ff]"))??index.Alternate(query)??query;
    static Task<SearchResult> SeasonSeeds(AliasIndex index,string query,CancellationToken token)=>
        ExactFeeds.Get(index,SearchName(index,query)+" 1080p",token);
    // The RSS feed is capped and ignores page numbers. A subtitle-specific
    // query reaches earlier episodes without relaxing any title or season checks.
    static async Task<SearchResult> SeasonCatalog(AliasIndex index,string query,bool backfill){
        var recent=SeasonSeeds(index,query,CancellationToken.None);
        if(!backfill)return await recent.ConfigureAwait(false);
        var chinese=ExactFeeds.Get(index,SearchName(index,query)+" 1080p CHS",CancellationToken.None);
        var rows=await Task.WhenAll(recent,chinese).ConfigureAwait(false);
        return new(MergeReleases(rows.SelectMany(x=>x.Rows)),rows.All(x=>x.Rows.Count==0)?rows[0].Error:"");
    }
    internal static async Task<SearchResult> RecoveryCandidates(AliasIndex index,string query,Job job,CancellationToken token,Func<string,bool>? used=null){
        var primary=await SeasonSeeds(index,query,token);
        bool Has(SearchResult r)=>r.Rows.Any(row=>row.Episode==job.Episode&&row.Hash!=job.Hash&&row.Seeders>0&&row.Source=="NYAA"&&row.Score>=100&&used?.Invoke(row.Hash)!=true);
        if(Has(primary))return primary;
        var chinese=await ExactFeeds.Get(index,SearchName(index,query)+" 1080p CHS",token);
        if(Has(chinese))return chinese;
        var specific=await ExactFeeds.Get(index,$"{SearchName(index,query)} {job.Episode:00}",token);
        if(Has(specific))return specific;
        var fallback=await Releases.Find(index,query,job.Episode-1,token);
        return new(MergeReleases(primary.Rows.Concat(chinese.Rows).Concat(specific.Rows).Concat(fallback.Rows)),
            string.Join("，",new[]{primary.Error,specific.Error,fallback.Error}.Where(t=>t.Length>0).Distinct()));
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
