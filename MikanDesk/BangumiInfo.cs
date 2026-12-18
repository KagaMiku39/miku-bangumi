using System.Net.Http;
using System.Text;
using System.Text.Json;

class BangumiSubject {
    public bool VerifiedAnime {get;set;}
    public DateTime VerifiedUtc {get;set;}
    public int Id {get;set;}
    public string Name {get;set;}="";
    public string NameCn {get;set;}="";
    public double Score {get;set;}
    public int Rank {get;set;}
    public int Total {get;set;}
    public string Summary {get;set;}="";
    public List<string> Tags {get;set;}=new();
}
// Public Bangumi metadata for hover enrichment. No account, cookie or token.
static class BangumiInfo {
    const string FileName="bangumi-info.json";
    static readonly HttpClient web=new(new SocketsHttpHandler{UseProxy=true,UseCookies=false,AutomaticDecompression=System.Net.DecompressionMethods.All,ConnectTimeout=TimeSpan.FromSeconds(4)}){Timeout=TimeSpan.FromSeconds(10),MaxResponseContentBufferSize=1<<20};
    static readonly Dictionary<string,BangumiSubject?> cache=Load();
    static readonly Dictionary<string,Task<BangumiSubject?>> pending=new();
    static BangumiInfo()=>web.DefaultRequestHeaders.UserAgent.ParseAdd("MikuBangumi/0.3.9");
    static Dictionary<string,BangumiSubject?> Load(){
        try{if(File.Exists(FileName))return JsonSerializer.Deserialize<Dictionary<string,BangumiSubject?>>(File.ReadAllBytes(FileName))??new();}
        catch(Exception ex)when(ex is IOException or JsonException or UnauthorizedAccessException){}
        return new();
    }
    static string Exact(string? name)=> (name??"").Normalize(NormalizationForm.FormKC).Trim();
    internal static bool Matches(string title,BangumiSubject subject){
        var key=Exact(title);
        return subject.Id>0&&key.Length>0&&(key==Exact(subject.Name)||key==Exact(subject.NameCn));
    }
    internal static Task<BangumiSubject?> Get(string title,DateTime freshSince=default){
        string key=Exact(title);
        lock(cache)if(cache.TryGetValue(key,out var hit)&&hit is {VerifiedAnime:true}&&hit.VerifiedUtc>=freshSince&&Matches(title,hit))return Task.FromResult<BangumiSubject?>(hit);
        lock(pending){
            if(pending.TryGetValue(key,out var running))return running;
            var task=Fetch(title,key);
            if(!task.IsCompleted)pending[key]=task;
            return task;
        }
    }
    static async Task<BangumiSubject?> Fetch(string title,string key){
        try{
            using var body=new StringContent(JsonSerializer.Serialize(new{keyword=title,filter=new{type=new[]{2}}}),Encoding.UTF8,"application/json");
            using var response=await web.PostAsync("https://api.bgm.tv/v0/search/subjects?limit=5&offset=0",body).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var json=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false));
            if(!json.RootElement.TryGetProperty("data",out var data)||data.ValueKind!=JsonValueKind.Array)return null;
            BangumiSubject? best=null;
            foreach(var item in data.EnumerateArray()){
                if(!item.TryGetProperty("id",out var idElement)||!idElement.TryGetInt32(out int id))continue;
                if(!item.TryGetProperty("type",out var typeElement)||!typeElement.TryGetInt32(out int type)||type!=2)continue;
                string name=Field(item,"name"),cn=Field(item,"name_cn");
                var subject=new BangumiSubject{Id=id,Name=name,NameCn=cn,Summary=Field(item,"summary")};
                if(!Matches(title,subject))continue;
                if(best!=null&&best.Id!=id)return null;
                subject.VerifiedAnime=true;
                subject.VerifiedUtc=DateTime.UtcNow;
                if(subject.Summary.Length>500)subject.Summary=subject.Summary[..500];
                if(item.TryGetProperty("rating",out var rating)){
                    if(rating.TryGetProperty("score",out var sc)&&sc.TryGetDouble(out double s))subject.Score=s;
                    if(rating.TryGetProperty("rank",out var rk)&&rk.TryGetInt32(out int r))subject.Rank=r;
                    if(rating.TryGetProperty("total",out var total)&&total.TryGetInt32(out int n))subject.Total=n;
                }
                if(item.TryGetProperty("tags",out var tags)&&tags.ValueKind==JsonValueKind.Array)
                    foreach(var tag in tags.EnumerateArray().Take(5)){string t=Field(tag,"name");if(t.Length>0)subject.Tags.Add(t);}
                best=subject;
            }
            if(best==null)return null;
            lock(cache){cache[key]=best;try{File.WriteAllBytes(FileName+".tmp",JsonSerializer.SerializeToUtf8Bytes(cache));File.Move(FileName+".tmp",FileName,true);}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}}
            return best;
        }catch(Exception ex)when(ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or IOException){return null;}
        finally{lock(pending)pending.Remove(key);}
    }
    static string Field(JsonElement row,string key)=>row.TryGetProperty(key,out var value)&&value.ValueKind==JsonValueKind.String?value.GetString()??"":"";
    internal static string Display(string title,BangumiSubject info){
        var tags=info.Tags.Count==0?"":"  ·  "+string.Join(" / ",info.Tags.Take(3));
        return $"{title}  ·  Bangumi ★{(info.Score>0?info.Score.ToString("0.0"):"—")}  ·  {(info.Rank>0?"排名 "+info.Rank:"暂无排名")}  ·  {info.Total}人评{tags}";
    }
}
