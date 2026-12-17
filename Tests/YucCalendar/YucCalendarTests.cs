using System.Net;
using System.Text.RegularExpressions;

static class YucCalendarTests {
    static int passed,failed;
    static void Check(bool ok,string name){if(ok){passed++;Console.WriteLine("ok "+name);}else{failed++;Console.WriteLine("FAIL "+name);}}
    static int Main(string[] args){
        const string hash="0123456789abcdef0123456789abcdef";
        string html="<td class=\"date2\">周一 (月)</td>"
            +"<div class=\"div_date\"><p class=\"imgtext4\">20:30~</p><p class=\"imgep\">10/5~</p>"
            +$"<img data-src=\"https://i0.hdslb.com/bfs/new_dyn/{hash}.jpg\"></div>"
            +"<div><td class=\"date_title__\">乱世千金<br>倪亚‧利斯顿</td></div>"
            +"<td class=\"date2\">网络放送 &amp; 其他</td>"
            +"<div class=\"div_date\"><p class=\"imgtext4\">12:00~</p><p class=\"imgep\">10/6~</p>"
            +"<img data-src=\"https://evil.invalid/bfs/new_dyn/x.jpg\"></div>"
            +"<div><td class=\"date_title_\">网络短篇</td></div>";
        var rows=YucCalendar.Parse(html,202610);
        Check(rows.Count==2,"parses weekday and other blocks");
        Check(rows[0].Day==1&&rows[0].Title=="乱世千金 倪亚‧利斯顿"&&rows[0].Updated=="10/5 20:30","parses day, br title, date and time");
        Check(rows[0].Cover==$"https://i0.hdslb.com/bfs/new_dyn/{hash}.jpg","accepts only strict public cover URL");
        Check(rows[1].Day==0&&rows[1].Cover=="","maps non-weekday section to Other and rejects foreign host");
        Check(TitleMatch.Key("为美好的世界献上祝福！ 第三季")==TitleMatch.Key("为美好的世界献上祝福! 3rd Season"),"season forms normalize together");
        Check(TitleMatch.Key("MIX Season 2")==TitleMatch.Key("MIX 第2季"),"season word normalizes");
        Check(TitleMatch.Key("作品 Part.2")==TitleMatch.Key("作品 第二期"),"part normalizes to season");
        var names=new[]{"乱世千金 倪亚·利斯顿","转生成哥布林有什么问题吗","完全不同的作品"};
        Check(TitleMatch.Match("乱世千金 倪亚‧利斯顿",names,out double score)==0&&score==1,"normalization gives exact unique match");
        Check(TitleMatch.Match("完全不同的作品",new[]{"完全不同的作品","完全不同的作品"},out _)==-1,"ambiguous exact duplicates are rejected");
        Check(TitleMatch.Match("MIX 第2季",new[]{"MIX 第3季"},out _)==-1,"different explicit season numbers never match");
        Check(TitleMatch.Match("某个完全不一样的名字",names,out _)==-1,"unrelated title stays unmatched");
        if(args.Length>=2&&File.Exists(args[0])&&File.Exists(args[1])){
            var y=YucCalendar.Parse(File.ReadAllText(args[0]),202610);
            Check(y.Count>=50,"real yuc page parses many entries ("+y.Count+")");
            Check(y.All(x=>x.Title.Length>=2&&x.Title.Length<=300&&x.Day is >=0 and <=7&&x.Cover.StartsWith("https://i0.hdslb.com/")),"real yuc rows have valid title/day/cover");
            string mh=File.ReadAllText(args[1]);
            var groups=Regex.Split(mh,@"data-dayofweek=""([0-9]{1,2})""");
            var titles=new List<string>();
            for(int i=1;i+1<groups.Length;i+=2)
                foreach(Match row in Regex.Matches(groups[i+1],@"<li\b.*?</li>",RegexOptions.Singleline)){
                    var a=Regex.Match(row.Value,@"<a\b[^>]*href=""/Home/Bangumi/[1-9][0-9]{0,8}""[^>]*>([^<]+)</a>");
                    if(a.Success){string t=WebUtility.HtmlDecode(a.Groups[1].Value).Trim();if(t.Length>0)titles.Add(t);}
                }
            int matched=0;var matchedTitles=new List<string>();
            foreach(var yt in y){
                int hit=TitleMatch.Match(yt.Title,titles,out double sc);
                if(hit>=0){matched++;matchedTitles.Add(yt.Title+"  =>  "+titles[hit]);}
            }
            Console.WriteLine($"real match summary: yuc={y.Count}, mikan={titles.Count}, matched={matched}, unmatched={y.Count-matched}");
            Console.WriteLine("matched sample: "+string.Join(" | ",matchedTitles.Take(25)));
            Console.WriteLine("unmatched: "+string.Join(" | ",y.Where(x=>TitleMatch.Match(x.Title,titles,out _)<0).Select(x=>x.Title)));
            Check(matched>0,"real data has confident matches");
        }
        Console.WriteLine($"YucCalendar tests: {passed} passed, {failed} failed");
        return failed==0?0:1;
    }
}
