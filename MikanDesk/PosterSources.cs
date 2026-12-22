using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

// Public calendar metadata only. No searches, account identifiers or feed URLs.
static class PosterSources {
    internal record Source(string Host,string Path);
    static readonly ConcurrentDictionary<string,Source> yuc=new(),bgm=new();
    static readonly ConcurrentDictionary<int,Lazy<Task>> sessions=new();
    static readonly HttpClient web=new(new SiteGate(new HttpClientHandler{
        // Public poster/index metadata follows the system proxy; BT peers do not.
        UseCookies=false,AllowAutoRedirect=false,UseProxy=true,AutomaticDecompression=DecompressionMethods.All
    })){Timeout=TimeSpan.FromSeconds(5),MaxResponseContentBufferSize=2<<20};
    static PosterSources()=>web.DefaultRequestHeaders.UserAgent.ParseAdd("MikuBangumi/0.4.0");
    internal static string Key(string name){
        var s=name.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        s=Regex.Replace(s,@"第\s*([0-9一二三四五六七八九十]+)\s*期","第$1季");
        s=Regex.Replace(s,@"第\s*([一二三四五六七八九十])\s*季",m=>"第"+("一二三四五六七八九十".IndexOf(m.Groups[1].Value)+1)+"季");
        s=Regex.Replace(s,@"(?:\bseason\s*|\bs)([0-9]{1,2})\b","第$1季");
        return string.Concat(s.Where(char.IsLetterOrDigit));
    }
    static Dictionary<string,Source> Unique(IEnumerable<(string Name,Source Pic)> pairs){
        var result=new Dictionary<string,Source>();
        foreach(var g in pairs.GroupBy(x=>Key(x.Name))){
            if(g.Key.Length<2||g.Key.Length>200)continue;
            var options=g.Select(x=>x.Pic).Distinct().Take(2).ToArray();
            if(options.Length==1)result[g.Key]=options[0];
        }
        return result;
    }
    internal static Dictionary<string,Source> Wiki(string html){
        var pairs=new List<(string,Source)>();
        foreach(var block in html.Split("class=\"div_date\"").Skip(1)){
            var part=block[..Math.Min(block.Length,1100)];
            var pic=Regex.Match(part,"data-src=\"https://i0\\.hdslb\\.com(/bfs/new_dyn/[0-9a-f]{32,56}\\.jpg)\"");
            var title=Regex.Match(part.Replace("<br>"," ").Replace("<br/>"," "),"class=\"date_title_*\">([^<]{2,300})</td>");
            if(pic.Success&&title.Success)pairs.Add((WebUtility.HtmlDecode(title.Groups[1].Value),new("i0.hdslb.com",pic.Groups[1].Value)));
        }
        return Unique(pairs);
    }
    internal static Dictionary<string,Source> Bangumi(byte[] json){
        using var doc=JsonDocument.Parse(json);
        var pairs=new List<(string,Source)>();
        foreach(var day in doc.RootElement.EnumerateArray())
            foreach(var item in day.GetProperty("items").EnumerateArray()){
                if(!item.TryGetProperty("images",out var images)||images.ValueKind!=JsonValueKind.Object||
                   !images.TryGetProperty("common",out var image)||!item.TryGetProperty("name_cn",out var cn))continue;
                var m=Regex.Match(image.GetString()??"",@"\Ahttps?://lain\.bgm\.tv(/pic/cover/c/[a-f0-9]{2}/[a-f0-9]{2}/[0-9]+(?:_[a-zA-Z0-9]+)?\.jpg)\z");
                if(m.Success)pairs.Add((cn.GetString()??"",new("lain.bgm.tv",m.Groups[1].Value)));
            }
        return Unique(pairs);
    }
    internal static IEnumerable<Source> For(string id){
        if(yuc.TryGetValue(id,out var a))yield return a;
        if(bgm.TryGetValue(id,out var b))yield return b;
    }
    internal static void Prime(int season,IEnumerable<Airing> rows){
        var entries=rows.ToArray();
        if(entries.Length==0||season<201201||season>209910||season%100 is not (1 or 4 or 7 or 10))return;
        if(sessions.ContainsKey(season))return;
        _=sessions.GetOrAdd(season,_=>new Lazy<Task>(()=>Task.Run(async()=>{
            var missing=entries.Where(a=>!File.Exists(Path.Combine("covers",a.Id+".jpg"))).ToArray();
            if(missing.Length==0)return;
            var titles=entries.GroupBy(x=>Key(x.Name)).Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.First().Id);
            async Task Read(bool wiki){
                try{
                    var data=await web.GetByteArrayAsync(wiki?$"https://yuc.wiki/{season}/":"https://api.bgm.tv/calendar");
                    var index=wiki?Wiki(Encoding.UTF8.GetString(data)):Bangumi(data);
                    foreach(var (title,id) in titles)
                        if(index.TryGetValue(title,out var src))(wiki?yuc:bgm).TryAdd(id,src);
                }catch(Exception){/* optional metadata must never block Mikan */}
            }
            var today=DateTime.Today;
            bool current=season==today.Year*100+(today.Month-1)/3*3+1;
            await Task.WhenAll(Read(true),current?Read(false):Task.CompletedTask);
            if(!current)return;
            // Only warm the first two rows. Leave capacity for visible requests.
            await Parallel.ForEachAsync(entries.OrderBy(a=>a.Day==0?8:a.Day).Take(12),
                new ParallelOptions{MaxDegreeOfParallelism=2},async (a,ct)=>{
                    if(a.Cover!=""&&For(a.Id).Any()){using var img=await Covers.Load(a.Id,a.Cover,ct);}
                });
        }))).Value;
    }
}
