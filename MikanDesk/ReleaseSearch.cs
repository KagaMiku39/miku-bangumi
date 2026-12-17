using System.Net.Http;
using System.Text.Json;
using System.Xml;

partial class Desk {
    // Limit concurrent titles. Each index gets one independent request per title.
    static readonly SemaphoreSlim DirectGate=new(2,2);
    static readonly Dictionary<(string Title,string Query),(long Until,List<DirectRelease> Rows)> recentFeeds=new();
    internal static List<DirectRelease> MergeReleases(IEnumerable<DirectRelease> all)=>
        all.GroupBy(r=>r.Hash,StringComparer.OrdinalIgnoreCase)
           .Select(g=>g.OrderByDescending(x=>x.Seeders).ThenByDescending(x=>x.Source=="NYAA")
               .ThenByDescending(x=>x.Source=="动漫花园").First()).ToList();

    static async Task<(List<DirectRelease> Releases,string Error)> FetchDirect(DirectSubscription sub,CancellationToken token,bool reuse=false){
        await DirectGate.WaitAsync(token);
        try{
            var key=(sub.Title,sub.Query);
            lock(recentFeeds){
                if(reuse&&recentFeeds.TryGetValue(key,out var hit)&&hit.Until>Environment.TickCount64)return (hit.Rows,"");
                recentFeeds.Remove(key);
            }
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(7));
            async Task<(List<DirectRelease> Rows,string Error)> Query(string name,Func<DirectSubscription,CancellationToken,Task<List<DirectRelease>>> fetch){
                try{return (await fetch(sub,timeout.Token).ConfigureAwait(false),"");}
                catch(Exception ex)when(ex is HttpRequestException or XmlException or InvalidDataException or OperationCanceledException or JsonException or ArgumentException){
                    return ([],name+" 暂时不可用");
                }
            }
            var results=await Task.WhenAll(Query("NYAA",NyaaReleases),Query("动漫花园",DmhyReleases),Query("AnimeGarden",GardenReleases));
            token.ThrowIfCancellationRequested();
            var rows=MergeReleases(results.SelectMany(x=>x.Rows));
            string error=string.Join("，",results.Select(x=>x.Error).Where(e=>e.Length>0));
            if(rows.Count>0&&error.Length==0)lock(recentFeeds){
                if(recentFeeds.Count>=32)recentFeeds.Remove(recentFeeds.MinBy(x=>x.Value.Until).Key);
                recentFeeds[key]=(Environment.TickCount64+60000,rows);
            }
            return (rows,error);
        }finally{DirectGate.Release();}
    }
}