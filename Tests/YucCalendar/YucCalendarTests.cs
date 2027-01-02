using System.Net;
using System.Text.RegularExpressions;

static class YucCalendarTests {
    static int passed,failed;
    static void Check(bool ok,string name){if(ok){passed++;Console.WriteLine("ok "+name);}else{failed++;Console.WriteLine("FAIL "+name);}}
    static int Main(string[] args){
        const string hash="0123456789abcdef0123456789abcdef";
        string legacy=$"""
            <img width="180px"src="https://i0.hdslb.com/bfs/album/{hash}.jpg">
            <td class="title_main"><p class="title_cn__">东京24区</p></td>
            <p class="broadcast">1/5周三深夜</p><p class="broadcast_ex"><!--(ex)--></p>
            <td class="title_main_br"><p class="title_cn">网络<br>短篇</p></td>
            <p class="broadcast">1/28网络配信</p>
            <td class="title_main"><p class="title_cn">未知日期</p></td><p class="broadcast"><!--date--></p>
            <img data-src="https://evil.invalid/bfs/album/{hash}.jpg">
            <td class="title_main"><p class="title_cn">未定作品</p></td><p class="broadcast">未定</p>
            """;
        var old=YucCalendar.Parse(legacy,202201);
        Check(old.Count==4&&old[0].Day==3&&old[0].Updated=="1/5周三深夜"&&old[0].Cover.EndsWith(hash+".jpg"),"January 2022 compact src and title variant");
        Check(old.Count==4&&old[1].Title=="网络 短篇"&&old[1].Day==0&&old[1].Cover==""&&old[2].Updated=="日期未知"&&old[3].Cover=="","legacy boundaries, unknown date and host filter");
        string html="<td class=\"date2\">周一 (月)</td>"
            +"<div class=\"div_date\"><p class=\"imgtext4\">20:30~</p><p class=\"imgep\">10/5~</p>"
            +$"<img data-src=\"https://i0.hdslb.com/bfs/new_dyn/{hash}.jpg\"></div>"
            +"<div><td class=\"date_title__\">乱世千金<br>倪亚‧利斯顿</td></div>"
            +"<td class=\"date2\">网络放送 &amp; 其他</td>"
            +"<div class=\"div_date\"><p class=\"imgtext4\">12:00~</p><p class=\"imgep\">10/6~</p>"
            +"<img data-src=\"https://evil.invalid/bfs/new_dyn/x.jpg\"></div>"
            +"<div><td class=\"date_title_\">网络短篇</td></div>";
        string july=$"""
            <td class="date">周一</td><div class="div_date"><img data-src="https://i0.hdslb.com/bfs/album/{hash}.jpg"></div>
            <td class="date_title">另一个作品</td>
            <div class="div_date"><img data-src="https://i0.hdslb.com/bfs/album/{hash}.jpg"></div><td class="date_title">网络短篇</td>
            {legacy}
            """;
        var hybrid=YucCalendar.Parse(july,202207);
        Check(hybrid.Count==5&&hybrid.Any(e=>e.Title=="另一个作品")&&hybrid.Any(e=>e.Title=="东京24区")&&
            hybrid.Any(e=>e.Title=="网络 短篇"&&e.Cover!=""&&e.Updated=="1/28网络配信"),"mixed: shared artwork, richer broadcast and missing poster");
        string shared=$"""<img data-src="https://i0.hdslb.com/bfs/album/{hash}.jpg"><td class="title_main"><p class="title_cn">同图甲</p></td>""";
        Check(YucCalendar.Parse(shared+shared.Replace("同图甲","同图乙"),202107).Count==2,"legacy-only shared artwork keeps distinct titles");
        string schedule="""<td class="date">周三</td><div class="div_date"><p class="imgtext4">21:30</p><td class="date_title">同图甲</td>""";
        Check(YucCalendar.Parse(schedule+shared,202207) is [{Day:3,Updated:"21:30"}],"daily schedule fills missing legacy broadcast");
        var rows=YucCalendar.Parse(html,202610);
        Check(rows.Count==2,"parses weekday and other blocks");
        Check(rows[0].Day==1&&rows[0].Title=="乱世千金 倪亚‧利斯顿"&&rows[0].Updated=="10/5 20:30","parses day, br title, date and time");
        Check(rows[0].Cover==$"https://i0.hdslb.com/bfs/new_dyn/{hash}.jpg","accepts only strict public cover URL");
        Check(rows[1].Day==0&&rows[1].Cover=="","maps non-weekday section to Other and rejects foreign host");
        string oldOther="<td class=\"date2\">网络放送 &amp; 其他</td>"
            +$"<div class=\"div_date_\"><img data-src=\"https://i0.hdslb.com/bfs/new_dyn/{hash}.jpg\"></div>"
            +"<div><table width=\"120px\"><tr><td class=\"date_title__\">JOJO奇妙冒险<br>飙马野郎</td></tr>"
            +"<tr><td><p class=\"pmfs2\">9/25网络放送</p><p class=\"pmex\">(全11话)</p></td></tr></table></div>";
        var otherRows=YucCalendar.Parse(oldOther,202610);
        Check(otherRows.Count==1&&otherRows[0].Day==0&&otherRows[0].Title=="JOJO奇妙冒险 飙马野郎"&&otherRows[0].Updated=="9/25网络放送"&&otherRows[0].Cover.EndsWith(hash+".jpg"),"parses old Other cards with div_date_ and pmfs2");
        var otherPmfs=YucCalendar.Parse("<td class=\"date2\">网络放送 &amp; 其他</td><div class=\"div_date_\"><img data-src=\"https://i0.hdslb.com/bfs/new_dyn/"+hash+".jpg\"></div><div><table><tr><td class=\"date_title_\">四月泡面番</td></tr><tr><td><p class=\"pmfs\">4月放送</p></td></tr></table></div>",202604);
        Check(otherPmfs.Count==1&&otherPmfs[0].Day==0&&otherPmfs[0].Updated=="4月放送","parses Other cards using pmfs");
        const string hash2="fedcba9876543210fedcba9876543210";
        string detailed="<!--#A01--><div style=\"float:left\"><img width=\"180px\" data-src=\"https://i0.hdslb.com/bfs/new_dyn/"+hash+".jpg\"></div>"
            +"<div><table width=\"500px\"><tr><td class=\"title_main_r\" colspan=\"2\" rowspan=\"2\"><p class=\"title_cn_r2\">新番甲<br>第二行</p><p class=\"title_jp_r1\">テスト</p></td><td class=\"type_a_r\">原创动画</td></tr>"
            +"<tr><td class=\"link_a_r\"><a href=\"#\">官网</a><p class=\"broadcast_r\">1/8周五深夜</p><p class=\"broadcast_ex_r\">(全12话)</p></td></tr></table></div><div style=\"clear:both\"></div>"
            +"<!--#C02--><div style=\"float:left\"><img width=\"180px\" data-src=\"http://i0.hdslb.com/bfs/new_dyn/"+hash2+".jpg\"></div>"
            +"<div><table width=\"500px\"><tr><td class=\"title_main_r\"><p class=\"title_cn_r\">网络新番</p><p class=\"title_jp_r\">ネット</p></td></tr>"
            +"<tr><td class=\"link_a_r\"><p class=\"broadcast_r\">2/4网络放送</p></td></tr></table></div><div style=\"clear:both\"></div>"
            +"<p class=\"future_intro_\"><b>*本季度动态漫</b></p><div class=\"future_div\"><img data-src=\"https://i0.hdslb.com/bfs/new_dyn/"+hash+".jpg\"></div><table class=\"future_table\"><tr class=\"future_tr\"><td class=\"future_title_\">动态漫</td></tr></table>";
        var detailedRows=YucCalendar.Parse(detailed,202701);
        Check(detailedRows.Count==2&&detailedRows[0].Day==5&&detailedRows[0].Title=="新番甲 第二行"&&detailedRows[0].Updated=="1/8周五深夜"&&detailedRows[0].Cover.EndsWith(hash+".jpg"),"parses detailed title, cover, weekday and broadcast");
        Check(detailedRows[1].Day==0&&detailedRows[1].Title=="网络新番"&&detailedRows[1].Updated=="2/4网络放送"&&detailedRows[1].Cover=="https://i0.hdslb.com/bfs/new_dyn/"+hash2+".jpg","detailed network broadcast maps to Other and http cover is normalized");
        var mixed=YucCalendar.Parse("<td class=\"date2\">周一</td><div class=\"div_date\"><p class=\"imgtext4\">20:30~</p><p class=\"imgep\">10/5~</p></div><div><td class=\"date_title_\">旧版一行</td></div>"+detailed,202610);
        Check(mixed.Count==3&&mixed[0].Title=="旧版一行"&&mixed[1].Title=="新番甲 第二行"&&mixed[2].Title=="网络新番","mixed layouts keep unique detailed cards after legacy rows");
        var dupKey=YucCalendar.Parse("<td class=\"date2\">周一</td><div class=\"div_date\"><p class=\"imgtext4\">20:30~</p><p class=\"imgep\">10/5~</p></div><div><td class=\"date_title_\">新番甲 第二行</td></div>"+detailed,202610);
        Check(dupKey.Count==2&&dupKey[0].Updated=="10/5 20:30"&&dupKey[1].Title=="网络新番","mixed layouts drop titles already present in legacy rows");
        var dupCover=YucCalendar.Parse("<td class=\"date2\">周一</td><div class=\"div_date\"><img data-src=\"https://i0.hdslb.com/bfs/new_dyn/"+hash+".jpg\"><p class=\"imgtext4\">20:30~</p><p class=\"imgep\">10/5~</p></div><div><td class=\"date_title_\">旧版简称</td></div>"+detailed,202610);
        Check(dupCover.Count==2&&dupCover[0].Title=="旧版简称"&&dupCover[1].Title=="网络新番","mixed layouts drop covers already present in legacy rows");
        string partial="<!--#A01--><div style=\"float:left\"><img data-src=\"https://i0.hdslb.com/bfs/new_dyn/"+hash+".jpg\"></div>"
            +"<div><table><tr><td class=\"title_main_r extra\"><p class=\"title_cn_r1\">有标记条目</p></td></tr><tr><td><p class=\"broadcast_r\">1/8周五深夜</p></td></tr></table></div>"
            +"<div style=\"float:left\"></div><div><table><tr><td class=\"title_main_r extra\"><p class=\"title_cn_r1\">无标记条目</p></td></tr></table></div>";
        var partialRows=YucCalendar.Parse(partial,202701);
        Check(partialRows.Count==2&&partialRows[0].Title=="有标记条目"&&partialRows[0].Cover.EndsWith(hash+".jpg")&&partialRows[0].Day==5&&partialRows[1].Title=="无标记条目"&&partialRows[1].Cover==""&&partialRows[1].Updated==""&&partialRows[1].Day==0,"unmarked card without cover or broadcast keeps its own data");
        var futureRows=YucCalendar.Parse("<p class=\"future_intro_\">说明</p>"+detailed,202701);
        Check(futureRows.Count==2&&futureRows[0].Title=="新番甲 第二行","future_intro text before cards does not truncate the detailed list");
        string dupCards="<!--#A01--><div style=\"float:left\"><img data-src=\"https://i0.hdslb.com/bfs/new_dyn/"+hash+".jpg\"></div><table><tr><td class=\"title_main_r\"><p class=\"title_cn_r\">重复标题</p></td></tr><tr><td><p class=\"broadcast_r\">1/8周五深夜</p></td></tr></table>"
            +"<!--#A02--><div style=\"float:left\"><img data-src=\"https://i0.hdslb.com/bfs/new_dyn/"+hash2+".jpg\"></div><table><tr><td class=\"title_main_r\"><p class=\"title_cn_r\">重复标题</p></td></tr></table>"
            +"<!--#A03--><div style=\"float:left\"><img data-src=\"https://i0.hdslb.com/bfs/new_dyn/"+hash+".jpg\"></div><table><tr><td class=\"title_main_r\"><p class=\"title_cn_r\">同封面不同名</p></td></tr></table>";
        var dupRows=YucCalendar.Parse(dupCards,202701);
        Check(dupRows.Count==1&&dupRows[0].Title=="重复标题"&&dupRows[0].Cover.EndsWith(hash+".jpg"),"detailed-only duplicate title or cover keeps the first card");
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
