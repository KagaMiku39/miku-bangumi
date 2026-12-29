using System.Text;
using System.Text.Json;
using System.Xml;
using Site=Desk.ExtraSite;

static partial class DesktopTests {
    static async Task SourceCases(){
        var index=new AliasIndex("test","月光旅人");
        var hash=new string('b',40);
        string title="[组] 月光旅人 [02][1080p][简中]";
        string mag="magnet:?xt=urn:btih:"+hash;
        string FeedRow(string host,string link)=>$"<rss><channel><item><title>{title}</title><category>动画</category>"+
            $"<link>https://{host}/show-{hash}.html</link><enclosure type='application/x-bittorrent' url='{link}'/></item></channel></rss>";
        string xml=FeedRow("share.acgnx.se",mag+"&amp;tr=ignored");
        List<DirectRelease> Parse(Site site,string data)=>Desk.ParseExtra(index,site,Encoding.UTF8.GetBytes(data));
        var found=Parse(Site.AcgnX,xml);
        Check(found.Count==1&&found[0].Magnet==mag&&found[0].Episode==2,"extra RSS rebuilds only the verified magnet");
        foreach(var bad in new[]{xml.Replace("acgnx.se","acgnx.se.example"),xml.Replace(mag,mag.Replace('b','c')),
            xml.Replace("动画","漫画"),xml.Replace("简中","JPN"),xml.Replace("1080p","2160p"),xml.Replace("月光旅人","月光旅人 第二季")})
            Check(Parse(Site.AcgnX,bad).Count==0,"reject mismatched extra RSS item");
        try{Parse(Site.AcgnX,"<!DOCTYPE rss>"+xml);Check(false,"DTD rejected");}catch(XmlException){Check(true,"extra RSS rejects DTD");}
        string mirror="http://v2.uploadbt.com/?r=down&amp;hash="+hash;
        foreach(var (site,host) in new[]{(Site.KissSub,"www.kisssub.org"),(Site.ComiCat,"www.comicat.org")}){
            var data=FeedRow(host,mirror);
            Check(Parse(site,data).Single().Magnet==mag&&Parse(site,data.Replace("v2.uploadbt.com","other.invalid")).Count==0,
                "mirror URL never forwarded "+host);
        }
        var item=new{title,category_tag_id="549ef207fe682f7549f1ea90",magnet=mag,infoHash=hash,size="390.5 MB"};
        string json=JsonSerializer.Serialize(new{success=true,torrents=new[]{item,item with{infoHash="bad"},item with{category_tag_id="other"}}});
        Check(Parse(Site.BangumiMoe,json).Single().Size==(long)(390.5*1048576),"moe verifies hash, size and animation type");
        string mikanHash=new string('d',40),mikanMagnet="magnet:?xt=urn:btih:"+mikanHash;
        string MikanItem(string linkHash,string downloadHash,string type="application/x-bittorrent")=>$"<item><title>{title}</title>"+
            $"<link>https://mikanani.me/Home/Episode/{linkHash}</link>"+
            $"<torrent xmlns='https://mikanani.me/0.1/'><contentLength>409600000</contentLength></torrent>"+
            $"<enclosure type='{type}' length='409600000' url='https://mikanani.me/Download/20261222/{downloadHash}.torrent'/></item>";
        string MikanXml(string body)=>$"<rss version='2.0'><channel>{body}</channel></rss>";
        var mikan=Desk.ParseMikan(index,Encoding.UTF8.GetBytes(MikanXml(MikanItem(mikanHash,mikanHash))));
        using(var transport=Desk.DirectTransport())
            Check(!transport.AllowAutoRedirect&&!transport.UseCookies,"public search cannot follow a redirect or send cookies");
        Check(Desk.PublicMikanSearch("Show &x=2#A")=="https://mikanani.me/RSS/Search?searchstr=Show%20%26x%3D2%23A",
            "public Mikan search uses a single encoded keyword without a personal feed");
        var sources=await Task.WhenAll(
            Desk.QuerySource("NYAA",()=>throw new IOException("private details")),
            Desk.QuerySource("动漫花园",()=>Task.FromException<List<DirectRelease>>(new TimeoutException())),
            Desk.QuerySource("AnimeGarden",()=>Task.FromException<List<DirectRelease>>(new HttpRequestException("redirect"))),
            Desk.QuerySource("蜜柑计划",()=>Task.FromResult(mikan)));
        Check(Desk.MergeReleases(sources.SelectMany(s=>s.Rows)).Single().Hash==mikanHash&&
            sources.Take(3).All(s=>s.Error.EndsWith("暂时不可用")&&!s.Error.Contains("private"))&&sources[3].Error=="",
            "one working source survives transport, timeout and redirect failures");
        Check(mikan.Single() is {Source:"蜜柑计划",Episode:2,Size:409600000}&&mikan[0].Magnet==mikanMagnet,
            "mikan RSS validates linked hash, size and builds bare magnet");
        string mikanTracked=Desk.CatalogMagnet(mikan[0]);
        Check(mikanTracked.Split("&tr=").Length==4&&!mikanTracked.Contains("localhost"),
            "mikan public index receives only the fixed public trackers");
        foreach(var bad in new[]{
            MikanXml(MikanItem(mikanHash,new string('e',40))),
            MikanXml(MikanItem(mikanHash,mikanHash,"application/zip")),
            MikanXml(MikanItem(mikanHash,mikanHash).Replace("https://mikanani.me/","https://mikanani.me.example/")),
            MikanXml(MikanItem(mikanHash,mikanHash).Replace(title,"[组] 月光旅人 第二季 [02][1080p][简中]")),
            MikanXml(MikanItem(mikanHash,mikanHash).Replace("1080p","2160p")),
            MikanXml(MikanItem(mikanHash,mikanHash).Replace("简中","JPN"))})
            Check(Desk.ParseMikan(index,Encoding.UTF8.GetBytes(bad)).Count==0,"reject mismatched mikan RSS item");
        try{Desk.ParseMikan(index,Encoding.UTF8.GetBytes("<!DOCTYPE rss>"+MikanXml(MikanItem(mikanHash,mikanHash))));Check(false,"mikan DTD rejected");}
        catch(XmlException){Check(true,"mikan RSS rejects DTD");}
        string anibtHash=new string('f',40),anibtMagnet="magnet:?xt=urn:btih:"+anibtHash;
        string AniBTItem(string episodeKey,string infohash,string type="anime",string size="409600000",string? titleText=null)=>
            $"<item><title>{titleText??title}</title><torrent xmlns='https://anibt.moe/xmlns/0.1/'><infohash>{infohash}</infohash></torrent>"+
            $"<anibt:type>{type}</anibt:type><anibt:episodeKey>{episodeKey}</anibt:episodeKey>"+
            $"<anibt:fileSize>{size}</anibt:fileSize></item>";
        string AniBTXml(string body)=>$"<rss version='2.0' xmlns:anibt='https://anibt.net/xmlns/rss/1.0/'><channel>{body}</channel></rss>";
        var anibt=Desk.ParseExtra(index,Site.AniBT,Encoding.UTF8.GetBytes(AniBTXml(AniBTItem("2",anibtHash))));
        Check(anibt.Single() is {Source:"AniBT",Episode:2,Size:409600000}&&anibt[0].Magnet==anibtMagnet,
            "anibt RSS accepts numeric single episode with explicit infohash");
        Check(Desk.CatalogMagnet(anibt[0]).Split("&tr=").Length==4,
            "anibt public index receives only the fixed public trackers");
        foreach(var bad in new[]{
            AniBTItem("1-2",anibtHash),
            AniBTItem("3",anibtHash),
            AniBTItem("2",new string('0',40)),
            AniBTItem("2",new string('f',39)),
            AniBTItem("2",anibtHash,"other"),
            AniBTItem("2",anibtHash,titleText:title.Replace("月光旅人","月光旅人 第二季")),
            AniBTItem("2",anibtHash,titleText:title.Replace("1080p","2160p")),
            AniBTItem("2",anibtHash,titleText:title.Replace("简中","JPN"))})
            Check(Desk.ParseExtra(index,Site.AniBT,Encoding.UTF8.GetBytes(AniBTXml(bad))).Count==0,"reject mismatched anibt RSS item");
        try{Desk.ParseExtra(index,Site.AniBT,Encoding.UTF8.GetBytes("<!DOCTYPE rss>"+AniBTXml(AniBTItem("2",anibtHash))));Check(false,"anibt DTD rejected");}
        catch(XmlException){Check(true,"anibt RSS rejects DTD");}
        var visited=new List<Site>();
        var a=await Desk.CollectExtra(site=>{visited.Add(site);return Task.FromResult<List<DirectRelease>?>(site==Site.KissSub?null:found);});
        Check(a.Rows.Count==1&&visited.Contains(Site.ComiCat),"mirror after error, duplicates merged");
        visited.Clear();
        var fallback=await Desk.CollectAllExtra(site=>{visited.Add(site);return Task.FromResult<List<DirectRelease>?>(site==Site.AniBT?found:[]);});
        Check(fallback.Rows.Count==1&&visited.Contains(Site.AniBT),"anibt is queried only as an empty-result fallback");
        visited.Clear();
        var existing=await Desk.CollectAllExtra(site=>{visited.Add(site);return Task.FromResult<List<DirectRelease>?>(site==Site.KissSub?found:[]);});
        Check(existing.Rows.Count==1&&!visited.Contains(Site.AniBT),"anibt fallback is skipped when existing extras answer");
        visited.Clear();
        await Desk.CollectExtra(site=>{visited.Add(site);return Task.FromResult<List<DirectRelease>?>([]);});
        Check(!visited.Contains(Site.ComiCat),"valid empty result does not query mirror");
        var primary=new ReleaseCache((_,_)=>Task.FromResult(new SearchResult(found,"")),()=>0);
        var never=new TaskCompletionSource<SearchResult>();
        var fast=primary.Find(index,"月光旅人",1,default,supplement:never.Task);
        Check(fast.IsCompletedSuccessfully&&fast.Result.Rows.Count==1,"primary result doesn't wait on optional sites");
        never.SetResult(new([found[0] with{Hash=new string('c',40),Episode=1}],""));
        var full=await primary.Find(index,"月光旅人",0,default,true,never.Task);
        Check(full.Rows.Count==2&&found.Count==1,"extra episodes merge without mutating primary cache");
    }
}
