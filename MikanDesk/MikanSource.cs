using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

partial class Desk {
    internal static string PublicMikanSearch(string query)=>"https://mikanani.me/RSS/Search?searchstr="+Uri.EscapeDataString(query);
    static async Task<List<DirectRelease>> MikanReleases(AliasIndex index,string query,CancellationToken token){
        string url=PublicMikanSearch(query);
        byte[] data=await DirectHttp.GetByteArrayAsync(url,token).ConfigureAwait(false);
        return ParseMikan(index,data);
    }
    internal static List<DirectRelease> ParseMikan(AliasIndex index,byte[] data){
        using var stream=new MemoryStream(data);
        using var reader=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4*1024*1024});
        var doc=XDocument.Load(reader);
        var root=doc.Root??throw new InvalidDataException();
        if(root.Name.LocalName!="rss"||root.Name.NamespaceName.Length>0)throw new InvalidDataException();
        var channel=root.Element("channel")??throw new InvalidDataException();
        var rows=new List<DirectRelease>();
        foreach(var item in channel.Elements("item").Take(100)){
            string title=item.Element("title")?.Value??"";
            var enclosure=item.Element("enclosure");
            if(enclosure?.Attribute("type")?.Value!="application/x-bittorrent")continue;
            string link=item.Element("link")?.Value??"";
            string download=enclosure.Attribute("url")?.Value??"";
            // The RSS exposes no magnet/hash element. Accept only an episode
            // page and enclosure that independently name the same 40-hex hash.
            var page=Regex.Match(link,@"\Ahttps://mikanani\.me/Home/Episode/([0-9a-fA-F]{40})\z");
            var file=Regex.Match(download,@"\Ahttps://mikanani\.me/Download/[0-9]{8}/([0-9a-fA-F]{40})\.torrent\z");
            if(!page.Success||!file.Success||!page.Groups[1].Value.Equals(file.Groups[1].Value,StringComparison.OrdinalIgnoreCase))continue;
            string hash=page.Groups[1].Value.ToLowerInvariant();
            if(hash.All(c=>c=='0'))continue;
            long size=0;
            string length=item.Descendants().FirstOrDefault(e=>e.Name.LocalName=="contentLength")?.Value??"";
            if(!long.TryParse(length,NumberStyles.None,CultureInfo.InvariantCulture,out size)||size<=0)
                long.TryParse(enclosure.Attribute("length")?.Value,NumberStyles.None,CultureInfo.InvariantCulture,out size);
            var a=index.AnalyzeCandidate(title);
            if(a.episode<=0)continue;
            rows.Add(new("蜜柑计划",title,hash,"","magnet:?xt=urn:btih:"+hash,a.episode,a.score,size));
        }
        return rows;
    }
}
