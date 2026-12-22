using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

partial class Desk {
    // Secondary sites are queried once per title, not once per spelling.
    static readonly ReleaseCache Extras=new(ExtraSources,()=>Environment.TickCount64);
    static readonly SemaphoreSlim ExtraSlots=new(2,2);
    static readonly HttpClient ExtraHttp=new(new SiteGate(new SocketsHttpHandler{
        UseCookies=false,AllowAutoRedirect=false,AutomaticDecompression=System.Net.DecompressionMethods.All,
        ConnectTimeout=TimeSpan.FromSeconds(3),PooledConnectionIdleTimeout=TimeSpan.FromMinutes(2)
    })){MaxResponseContentBufferSize=2<<20,DefaultRequestHeaders={{"User-Agent","MikuBangumi/0.4.0"}}};
    internal enum ExtraSite { AcgnX, KissSub, ComiCat, BangumiMoe }
    static string Endpoint(ExtraSite site,string keyword)=>site switch{
        ExtraSite.AcgnX=>"https://share.acgnx.se/rss.xml?keyword="+keyword,
        ExtraSite.KissSub=>"https://www.kisssub.org/rss-"+keyword+".xml",
        ExtraSite.ComiCat=>"https://www.comicat.org/rss-"+keyword+".xml",
        ExtraSite.BangumiMoe=>"https://bangumi.moe/api/v2/torrent/search?limit=50&p=1&query="+keyword,
        _=>throw new ArgumentOutOfRangeException(nameof(site))
    };
    internal static async Task<SearchResult> ExtraSources(AliasIndex index,string query){
        if(string.IsNullOrWhiteSpace(query)||query.Length>100)return new([],"");
        using var budget=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        string keyword=Uri.EscapeDataString(query);
        async Task<List<DirectRelease>?> Read(ExtraSite site){
            using var limit=CancellationTokenSource.CreateLinkedTokenSource(budget.Token);
            if(site==ExtraSite.KissSub)limit.CancelAfter(TimeSpan.FromMilliseconds(2400));
            try{
                var bytes=await ExtraHttp.GetByteArrayAsync(Endpoint(site,keyword),limit.Token).ConfigureAwait(false);
                return ParseExtra(index,site,bytes);
            }catch(Exception ex)when(ex is HttpRequestException or IOException or XmlException or JsonException or
                OperationCanceledException or InvalidDataException or ArgumentException){return null;}
        }
        try{await ExtraSlots.WaitAsync(budget.Token).ConfigureAwait(false);}
        catch(OperationCanceledException){return new([],"补充来源超时");}
        try{return await CollectExtra(Read).ConfigureAwait(false);}
        finally{ExtraSlots.Release();}
    }
    internal static async Task<SearchResult> CollectExtra(Func<ExtraSite,Task<List<DirectRelease>?>> read){
        async Task<List<DirectRelease>?> Mirror(){
            var results=await read(ExtraSite.KissSub).ConfigureAwait(false);
            return results??await read(ExtraSite.ComiCat).ConfigureAwait(false);
        }
        var feeds=await Task.WhenAll(read(ExtraSite.AcgnX),Mirror(),read(ExtraSite.BangumiMoe)).ConfigureAwait(false);
        return new(MergeReleases(feeds.SelectMany(f=>f??[])),feeds.All(f=>f==null)?"补充来源暂不可用":"");
    }
    internal static List<DirectRelease> ParseExtra(AliasIndex index,ExtraSite site,byte[] bytes){
        List<DirectRelease> rows=[];
        void Add(string source,string title,string hash,long size){
            var a=index.Analyze(title);
            if(a.episode<=0||hash.Length!=40||!hash.All(char.IsAsciiHexDigit)||hash.All(c=>c=='0'))return;
            hash=hash.ToLowerInvariant();
            rows.Add(new(source,title,hash,"","magnet:?xt=urn:btih:"+hash,a.episode,a.score,size));
        }
        if(site==ExtraSite.BangumiMoe){
            using var doc=JsonDocument.Parse(bytes);
            static string Field(JsonElement row,string name)=>row.ValueKind==JsonValueKind.Object&&
                row.TryGetProperty(name,out var p)&&p.ValueKind==JsonValueKind.String?p.GetString()!:"";
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty("success",out var ok)||ok.ValueKind!=JsonValueKind.True||
                !root.TryGetProperty("torrents",out var arr)||arr.ValueKind!=JsonValueKind.Array)throw new InvalidDataException();
            foreach(var row in arr.EnumerateArray().Take(50)){
                if(Field(row,"category_tag_id")!="549ef207fe682f7549f1ea90"||
                    !TryMagnetHash(Field(row,"magnet"),out string hash)||!hash.Equals(Field(row,"infoHash"),StringComparison.OrdinalIgnoreCase))continue;
                string size=Field(row,"size");
                Add("Bangumi.moe",Field(row,"title"),hash,size.Length<=32?ParseSize(size):0);
            }
            return rows;
        }
        string host=site switch{ExtraSite.AcgnX=>"share.acgnx.se",ExtraSite.KissSub=>"www.kisssub.org",
            ExtraSite.ComiCat=>"www.comicat.org",_=>throw new ArgumentOutOfRangeException(nameof(site))};
        using var reader=XmlReader.Create(new MemoryStream(bytes),new XmlReaderSettings{
            DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=2<<20});
        var channel=XDocument.Load(reader).Root?.Element("channel")??throw new InvalidDataException();
        foreach(var item in channel.Elements("item").Take(50)){
            if(item.Element("category")?.Value is not ("动画" or "動畫"))continue;
            string link=item.Element("link")?.Value??"";
            var id=Regex.Match(link,@"\Ahttps?://"+Regex.Escape(host)+@"/show-([a-fA-F0-9]{40})\.html\z");
            if(!id.Success)continue;
            string hash=id.Groups[1].Value;
            var file=item.Element("enclosure");
            if(file?.Attribute("type")?.Value!="application/x-bittorrent")continue;
            string url=file.Attribute("url")?.Value??"";
            string title=System.Net.WebUtility.HtmlDecode(item.Element("title")?.Value??"");
            // Neither HTTP links nor arbitrary tracker parameters are ever opened.
            if(site==ExtraSite.AcgnX){
                if(!TryMagnetHash(url,out var enclosed)||!hash.Equals(enclosed,StringComparison.OrdinalIgnoreCase))continue;
                var size=Regex.Match(item.Element("description")?.Value??"",@"\|\s*(\d{1,6}(?:\.\d{1,4})?\s*[KMGT]i?B)\s*\|",RegexOptions.IgnoreCase);
                Add("末日动漫",title,hash,size.Success?ParseSize(size.Groups[1].Value):0);
            }else{
                if(!Regex.IsMatch(url,@"\Ahttps?://v2\.uploadbt\.com/\?r=down&hash="+hash+@"\z",RegexOptions.IgnoreCase))continue;
                Add(site==ExtraSite.KissSub?"爱恋动漫":"漫猫动漫",title,hash,0);
            }
        }
        return rows;
    }
}
