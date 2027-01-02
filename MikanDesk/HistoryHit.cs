using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

record HistoryPage(List<HistoryHit> Rows,string Notice="");
record HistoryHit(string Id,string Source,string Title,string When,string Note){
    // Verified book 184525 -> animation 475354. Never infer a parent from a release.
    internal static bool Chapter(string query)=>Key(query)=="抚物语";
    internal static string Key(string s)=>new(s.ToLowerInvariant().Replace('語','语').Replace('撫','抚').Replace('業','业')
        .Where(char.IsLetterOrDigit).ToArray());
    internal static IEnumerable<HistoryHit> Subjects(JsonElement data,string query,DateOnly today){
        static string Text(JsonElement e,string key)=>e.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()!.Trim():"";
        var key=Key(query);
        foreach(var item in data.EnumerateArray()){
            if(!item.TryGetProperty("type",out var type)||type.GetInt32()!=2||
                !item.TryGetProperty("id",out var value)||!value.TryGetInt32(out int id)||id<=0)continue;
            string raw=Text(item,"date");
            bool known=DateOnly.TryParseExact(raw,"yyyy-MM-dd",out var date);
            if(known&&date>today||query==""&&(!known||date<today.AddDays(-6)))continue;
            string name=Text(item,"name_cn"),original=Text(item,"name");
            if(name=="")name=original;
            if(name.Length is 0 or >300||name.Any(char.IsControl))continue;
            string note=$"条目 {id}";
            if(Chapter(query)){
                if(id!=475354)continue;
                note="篇章：抚物语 · 关联书籍 184525 → 动画 475354";
            }else if(query!=""&&(key==""||!Key(name).Contains(key)&&!Key(original).Contains(key))){
                if((key,id) is not (("bakemonogatari",1671) or ("offmonsterseason",475354)))continue;
                note+=" · 别名 "+query;
            }
            yield return new($"bgm-{id}","Bangumi 条目",name,known?raw+" 播出":"未定档",note);
        }
    }
    internal static HistoryPage Releases(byte[] bytes){
        using var reader=XmlReader.Create(new MemoryStream(bytes),new XmlReaderSettings{
            DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4<<20});
        var root=XDocument.Load(reader).Root;
        if(root?.Name!="rss"||root.Element("channel") is not {} channel)throw new InvalidDataException();
        var items=channel.Elements("item").Take(100).ToArray();
        List<HistoryHit> rows=[];
        foreach(var item in items){
            string title=item.Element("title")?.Value.Trim()??"";
            if(title.Length is 0 or >1024||title.Any(char.IsControl))continue;
            string stamp=item.Descendants().FirstOrDefault(e=>e.Name.LocalName=="pubDate")?.Value??"";
            string when=DateTimeOffset.TryParse(stamp,out var time)?time.ToLocalTime().ToString("yyyy-MM-dd HH:mm"):"时间未知";
            string link=item.Element("link")?.Value.Trim()??"";
            string id=link.StartsWith("https://mikanani.me/Home/Episode/",StringComparison.Ordinal)?link:title+when;
            string subgroup=item.Descendants().FirstOrDefault(e=>e.Name.LocalName=="subgroup")?.Value.Trim()??"";
            string group=subgroup.Length is >0 and <65?"字幕组 "+subgroup:title.StartsWith('[')&&title.IndexOf(']') is >1 and <65?"标题标签 "+title[1..title.IndexOf(']')]:"字幕组未知";
            rows.Add(new(id,"蜜柑发布",title,when,group+" · 非番剧条目"));
        }
        return new(rows.DistinctBy(x=>x.Id).ToList(),items.Length==100?"已达 100 条，结果不完整":"");
    }
    internal static HistoryPage Local(Airing[] current,int season,string query,CancellationToken token){
        var now=current.Where(x=>x.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||Chapter(query)&&Key(x.Name).Contains("抚物语"))
            .Select(x=>x with{Updated=$"{season/100}/{season%100:00}"});
        return new(now.Concat(BangumiInfo.CachedSeasons(query,token))
            .DistinctBy(x=>(x.Updated,Key(x.Name)))
            .Select(x=>new HistoryHit(x.Id,x.Id.StartsWith("yuc-")?"Yuc 排期":"当前排期",x.Name,x.Updated+" 季度",
                x.Day is >=1 and <=7?CalendarGrid.Week[x.Day]:"星期未定")).ToList());
    }
}
