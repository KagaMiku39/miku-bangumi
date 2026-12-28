using System.Net;
using System.Text;
using System.Text.RegularExpressions;

// yuc.wiki is a public seasonal schedule with richer translated titles than the
// Mikan calendar page. This file is intentionally independent from UI/network
// code so parsing and matching can be checked without touching any account.
record YucEntry(string Title,string Cover,int Day,string Updated);

static class YucCalendar {
    static readonly RegexOptions Opt=RegexOptions.Singleline|RegexOptions.CultureInvariant;
    static string Clean(string s)=>Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(s,@"<br\s*/?>"," ",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)),@"\s+"," ").Trim();
    static int DayOf(string heading){
        var m=Regex.Match(heading,@"周([一二三四五六日])");
        if(!m.Success)return 0;
        return m.Groups[1].Value switch{"一"=>1,"二"=>2,"三"=>3,"四"=>4,"五"=>5,"六"=>6,_=>7};
    }
    static string Text(string block,string cls){
        var m=Regex.Match(block,$@"<(?:p|td)[^>]*class=[""']{cls}[""'][^>]*>(.*?)</(?:p|td)>",Opt,TimeSpan.FromMilliseconds(200));
        return m.Success?Clean(m.Groups[1].Value):"";
    }
    // The schedule sometimes abbreviates the title. Match the detailed card
    // by its unique cover; never borrow the next card's name.
    internal static string? DetailedName(string html,string cover){
        if(cover.Length<24||!cover.StartsWith("https://i0.hdslb.com/bfs/new_dyn/",StringComparison.Ordinal))return null;
        string? found=null;
        // Newer pages may emit the same public cover over http; the parser
        // normalizes covers to https for the image loader.
        foreach(string picture in new[]{cover,"http://"+cover["https://".Length..]}){
            string marker="data-src=\""+picture+"\"";
            int pos=0;
            while((pos=html.IndexOf(marker,pos,StringComparison.Ordinal))>=0){
                pos+=marker.Length;
                string block=html.Substring(pos,Math.Min(1300,html.Length-pos));
                int end=block.IndexOf("data-src=",StringComparison.Ordinal);
                if(end>=0)block=block[..end];
                var m=Regex.Match(block,@"<p\b[^>]*class=[""']title_cn[\w-]*[""'][^>]*>(.{2,420}?)</p>",Opt,TimeSpan.FromMilliseconds(50));
                if(!m.Success)continue;
                string name=Clean(Regex.Replace(m.Groups[1].Value,@"<[^>]+>",""));
                if(name.Length is <3 or >150||found!=null&&found!=name)return null;
                found=name;
            }
        }
        return found;
    }
    internal static List<YucEntry> Parse(string html,int season=0){
        var daily=ParseDaily(html);
        return daily.Count>0?daily:ParseDetailed(html);
    }
    static List<YucEntry> ParseDaily(string html){
        var result=new List<YucEntry>();
        var headings=Regex.Matches(html,@"<td[^>]*class=[""'][^""']*\bdate2\b[^""']*[""'][^>]*>(.*?)</td>",Opt,TimeSpan.FromSeconds(1));
        for(int h=0;h<headings.Count;h++){
            int day=DayOf(Clean(headings[h].Groups[1].Value));
            int start=headings[h].Index+headings[h].Length;
            int end=h+1<headings.Count?headings[h+1].Index:html.Length;
            if(end<=start)continue;
            string section=html.Substring(start,end-start);
            // The non-weekday "Other" cards use div_date_ and pmfs2 instead of
            // the weekday layout's div_date, imgtext4 and imgep.
            var blocks=Regex.Matches(section,@"class=[""']div_date_?[""']",Opt,TimeSpan.FromMilliseconds(500));
            for(int b=0;b<blocks.Count;b++){
                int a=blocks[b].Index+blocks[b].Length;
                int z=b+1<blocks.Count?blocks[b+1].Index:section.Length;
                string block=section.Substring(a,z-a);
                string time=Text(block,"imgtext4"),date=Text(block,"imgep");
                if(time.Length==0&&date.Length==0){time=Text(block,"pmfs2");if(time.Length==0)time=Text(block,"pmfs");}
                string title=Text(block,"date_title_*");
                if(title.Length is <2 or >300)continue;
                var cover=Regex.Match(block,@"data-src=[""'](https?://i0\.hdslb\.com/bfs/new_dyn/[0-9a-f]{32,64}\.(?:jpg|png))[""']",Opt,TimeSpan.FromMilliseconds(200));
                string picture=cover.Success?cover.Groups[1].Value.Replace("http://","https://"):"";
                string updated=string.Join(' ',new[]{date.TrimEnd('~'),time.TrimEnd('~')}.Where(x=>x.Length>0));
                result.Add(new(title,picture,day,updated));
            }
        }
        return result;
    }
    // Newer season pages put the detailed cards first (title_main_r) and no
    // longer ship the date2 weekday tables. Read those cards when the daily
    // layout produced nothing; older pages still use their daily rows so the
    // same series is never listed twice.
    static List<YucEntry> ParseDetailed(string html){
        var result=new List<YucEntry>();
        var titles=Regex.Matches(html,@"<td[^>]*class=[""']title_main_r[""'][^>]*>(.*?)</td>",Opt,TimeSpan.FromSeconds(1));
        for(int i=0;i<titles.Count;i++){
            int start=Math.Max(0,titles[i].Index-2000);
            int marker=html.LastIndexOf("<!--#",titles[i].Index,StringComparison.Ordinal);
            if(marker>=0&&marker>=titles[i].Index-2000)start=marker;
            int next=titles.Count>i+1?titles[i+1].Index:html.Length;
            int stop=next;
            int future=html.IndexOf("future_intro_",titles[i].Index,StringComparison.Ordinal);
            if(future>=0&&future<stop)stop=future;
            if(stop<=titles[i].Index)stop=Math.Min(html.Length,titles[i].Index+1);
            string before=html.Substring(start,titles[i].Index-start);
            var cover=Regex.Matches(before,@"data-src=[""'](https?://i0\.hdslb\.com/bfs/new_dyn/[0-9a-f]{32,64}\.(?:jpg|png))[""']",Opt,TimeSpan.FromMilliseconds(200));
            string picture=cover.Count>0?cover[^1].Groups[1].Value.Replace("http://","https://"):"";
            string title=DetailText(titles[i].Groups[1].Value,"title_cn_r[^\"']*");
            if(title.Length is <2 or >300)title=DetailText(titles[i].Groups[1].Value,"title_jp_r[^\"']*");
            if(title.Length is <2 or >300)continue;
            string after=html.Substring(titles[i].Index,Math.Min(stop-titles[i].Index,12000));
            var air=Regex.Match(after,@"<p[^>]*class=[""']broadcast_r[""'][^>]*>(.*?)</p>",Opt,TimeSpan.FromMilliseconds(300));
            string updated=air.Success?Clean(Regex.Replace(air.Groups[1].Value,@"<[^>]+>"," ")):"";
            result.Add(new(title,picture,DayOf(updated),updated));
        }
        return result;
    }
    static string DetailText(string block,string cls){
        var m=Regex.Match(block,$@"<p[^>]*class=[""']{cls}[""'][^>]*>(.*?)</p>",Opt,TimeSpan.FromMilliseconds(200));
        return m.Success?Clean(Regex.Replace(m.Groups[1].Value,@"<[^>]+>"," ")):"";
    }
}

static class TitleMatch {
    static readonly RegexOptions Opt=RegexOptions.CultureInvariant;
    static int Number(string value){
        if(int.TryParse(value,out int n))return n;
        int total=0,current=0;
        foreach(char c in value){
            int d="零一二三四五六七八九".IndexOf(c);
            if(d<0){if(c=='两'||c=='兩')d=2;else continue;}
            if(c=='十'){total+=(current==0?1:current)*10;current=0;}
            else if(c=='百'){total+=(current==0?1:current)*100;current=0;}
            else{current=d;total+=0;}
        }
        return total+current;
    }
    internal static string Key(string title){
        string s=title.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Trim();
        s=Regex.Replace(s,@"第\s*([0-9零一二三四五六七八九十百两]+)\s*[期季]",m=>"第"+Number(m.Groups[1].Value)+"季",Opt);
        s=Regex.Replace(s,@"(?:\bseason\s*|\bs)([0-9]{1,2})\b",m=>"第"+Number(m.Groups[1].Value)+"季",Opt);
        s=Regex.Replace(s,@"\b([0-9]{1,2})(?:st|nd|rd|th)\s+season\b",m=>"第"+Number(m.Groups[1].Value)+"季",Opt);
        s=Regex.Replace(s,@"\bpart\s*\.?\s*([0-9]{1,2})\b",m=>"第"+Number(m.Groups[1].Value)+"季",Opt);
        s=Regex.Replace(s,@"第\s*[0-9零一二三四五六七八九十百两]+\s*(?:赛段|章|幕|篇|部分)","",Opt);
        var b=new StringBuilder(s.Length);
        foreach(char c in s)if(char.IsLetterOrDigit(c))b.Append(c);
        s=b.ToString();
        // A trailing "第1季" is usually optional in one catalogue but absent in the other.
        s=Regex.Replace(s,@"第1季$","",Opt);
        return s;
    }
    static Dictionary<string,int> Bigrams(string s){
        var d=new Dictionary<string,int>(StringComparer.Ordinal);
        for(int i=0;i+1<s.Length;i++){string k=s.Substring(i,2);d.TryGetValue(k,out int n);d[k]=n+1;}
        return d;
    }
    static double Dice(string a,string b,out int common){
        common=0;if(a.Length<2||b.Length<2)return 0;
        var x=Bigrams(a);var y=Bigrams(b);int n=0;
        foreach(var (k,v) in x)if(y.TryGetValue(k,out int w))n+=Math.Min(v,w);
        common=n;return 2.0*n/(a.Length-1+b.Length-1);
    }
    // 0 = no confident match. Exact canonical titles win. Fuzzy matches must be
    // close in length, have many shared bigrams, and beat the runner-up clearly.
    // Ambiguous names are deliberately left unmatched instead of jumping wrong.
    internal static int Match(string yucTitle,IReadOnlyList<string> mikanTitles,out double score){
        score=0;if(mikanTitles.Count==0)return -1;
        string q=Key(yucTitle);if(q.Length<2)return -1;
        var keys=new string[mikanTitles.Count];int exact=-1;
        for(int i=0;i<keys.Length;i++){keys[i]=Key(mikanTitles[i]);if(keys[i]==q){if(exact>=0&&exact!=i)return -1;exact=i;}}
        if(exact>=0){score=1;return exact;}
        double best=0,second=0;int at=-1;
        for(int i=0;i<keys.Length;i++){
            string k=keys[i];if(k.Length<3)continue;
            double dice=Dice(q,k,out int common);
            double ratio=Math.Min(q.Length,k.Length)/(double)Math.Max(q.Length,k.Length);
            double contain=(q.Contains(k, StringComparison.Ordinal)||k.Contains(q,StringComparison.Ordinal))&&ratio>=0.6?ratio*0.96:0;
            double candidate=Math.Min(dice,1)*ratio*0.7+Math.Max(dice,contain)*0.3;
            candidate=Math.Max(candidate,contain);
            // Different explicit season/part numbers are never the same entry.
            var sq=Regex.Match(q,@"第[0-9]{1,2}季$");var sk=Regex.Match(k,@"第[0-9]{1,2}季$");
            if(sq.Success&&sk.Success&&sq.Value!=sk.Value){candidate=0;}
            if(candidate>best){second=best;best=candidate;at=i;}else if(candidate>second)second=candidate;
        }
        bool confident=at>=0&&best>=0.76&&(second==0||best-second>=0.06);
        if(!confident)return -1;
        score=best;return at;
    }
}
