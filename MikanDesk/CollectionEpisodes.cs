using System.Text.RegularExpressions;

partial class Desk {
    // A season number is not the beginning of an episode range.
    const string FourDigitNumber=@"1[0-8]\d{2}";
    const string BareRangeNumber=@"(?:\d{1,3}|"+FourDigitNumber+@")";
    const string NumberWithUnit=@"\d{1,4}(?:v\d)?\s*[話话集回]";
    const string LabeledEpisode=@"(?:(?:\b|(?<=_))(?:ep?|episode)|第)\s*\d{1,4}";
    const string ExplicitEpisode=@"(?:"+LabeledEpisode+@"(?:v\d)?(?:\s*[話话集回])?|(?<!\d)"+NumberWithUnit+@")";
    const string RangeStart=@"(?:"+ExplicitEpisode+@"|(?<!\d)(?!1080(?:\s+[-–]|[-–]\s+))"+BareRangeNumber+@"(?:v\d)?)";
    const string ListEpisode=@"(?:"+ExplicitEpisode+@"|(?<!\d)(?!1080)1[0-8]\d{2}(?:v\d)?)";
    const string EpisodeEnd=@"(?!\d|[pi]|\.\d|[kmg]b|[\s._-]*(?:fps|bit|[km]?hz|(?-i:ch)(?![st])|[kmg]bps|[kpi]\b))";
    static readonly Regex BatchMarker=new(@"(?i)(?<![a-z])(?:batch|complete)(?![a-z])|合[集輯]|全集|(?:全|共|合[计計]|[总總][计計]?)\s*\d+\s*[話话集回]|"+
        @"(?<!\d)\d{1,3}\s*[-~～–至]\s*\d{1,3}(?!\d|[pi])|"+
        ListEpisode+@"(?:\s*[,，+、&]\s*|\s+)"+ListEpisode+EpisodeEnd+"|"+
        RangeStart+
        @"\s*[-~～–至]\s*(?:(?:ep?|episode|第)\s*\d{1,4}(?!\d|[pi])|"+NumberWithUnit+@")|"+
        // A spaced dash can introduce a resolution or year. Keep compact ranges like 1079-1080.
        // The old short ranges are handled above. Do not turn 1225 - 10GB into a descending range.
        RangeStart+@"(?:[-–]|\s*[~～至]\s*|\s*[-–]\s*(?!\s*(?:1080|18\d{2})))"+FourDigitNumber+EpisodeEnd);
    static readonly Regex SeasonMarker=new(@"(?i)(?<![a-z])(?<!final )(?<!last )(?:season[ ._-]?|s)\d{1,2}(?!\d)|(?<!\d)\d{1,2}(?:st|nd|rd|th)\s+season\b|(?<![a-z])(?:the\s+)?(?:final|last)\s+season\b|(?<![a-z])part\s*\d{1,2}(?!\d)|第\s*[一二三四五六七八九十兩两\d]+\s*[季期]");
    // Season tokens removed from a file title before the series name is compared; Parts stay in the name.
    static readonly Regex NameSeason=new(@"(?i)(?<![a-z])(?<!final )(?<!last )(?:season[ ._-]?|s)\d{1,2}(?!\d)|(?<!\d)\d{1,2}(?:st|nd|rd|th)\s+season\b|第\s*[一二三四五六七八九十兩两\d]+\s*[季期]");
    static readonly Regex MetaGroup=new(@"(?i)[\[\(【][^\]\)】]*(?:(?:480|540|576|720|900|1080|1440|2160|4320)[pi]?|[48]k|hevc|avc|x26[45]|h\.?26[45]|10bit|8bit|web[-. ]?dl|webrip|bluray|bdrip|hdtv|dvdrip|remux|hdr|aac|flac|ac3|dts|dual[- ]?audio|multi[- ]?sub)[^\]\)】]*[\]\)】]");
    static string ChineseSeason(string s){
        s=Regex.Replace(s,@"(?i)(?<![a-z])(?<!final )(?<!last )(?:season[ ._-]?|s)(?<n>\d{1,2})(?!\d)",m=>$" 第{m.Groups["n"].Value}季 ");
        return Regex.Replace(s,@"(?<!\d)(?<n>\d{1,2})(?:st|nd|rd|th)\s+season\b",m=>$" 第{m.Groups["n"].Value}季 ",RegexOptions.IgnoreCase);
    }
    static bool IsBatch(string title){
        var rest=SeasonMarker.Replace(title," ");
        rest=Regex.Replace(rest,@"(?<![\da-zA-Z])\d{3,4}\s*[xX×]\s*(?!26[456](?!\d))\d{3,4}(?!\d)"," ");
        if(BatchMarker.IsMatch(rest))return true;
        if(!SeasonMarker.IsMatch(title))return false;
        // A resolution followed by a spaced year is not an episode. Keep explicit units.
        rest=Regex.Replace(rest,@"(?<!\w)1080(?:\s+[-–]\s*|[-–]\s+)18\d{2}(?!\w|\s*[話话集回])"," ");
        // Explicit episode labels disambiguate E1080. Bare four-digit numbers can be years or resolution tags.
        return !Regex.IsMatch(rest,@"(?i)(?<![\p{L}\p{N}])"+NumberWithUnit+@"|(?:"+LabeledEpisode+@"|[-–\[【\s]\d{1,3}|[-–\[【\s(（_.](?!1080)1[0-8]\d{2})(?:v\d)?(?!\d|[pi])|(?<![a-z])(?:OVA|OAD|SP|NCOP|NCED)\d*(?![a-z])");
    }
    internal static bool BatchMatches(AliasIndex index,byte[] rss)=>Collections(rss).Any(row=>{
        var stem=MetaGroup.Replace(row.Title," ");
        stem=BatchMarker.Replace(ChineseSeason(stem)," ");
        return index.MatchesStem(Regex.Replace(stem,@"\s+"," ").Trim());
    });

    internal record CollectionFile(string Name,string Episode,string Status,bool Missing){
        internal string Label=>$"[{Status} · {Episode}]  {Name}";
    }
    readonly record struct BatchEpisode(string Name,int Season,int Episode);
    // Release metadata after the episode number (".1080p", " 720p x265") is not part of the title.
    static readonly Regex ReleaseTail=new(@"(?i)(?:[.\s]+(?:480p|720p|1080p|1440p|2160p|4k|8k|web[-. ]?dl|webrip|bluray|bdrip|hdtv|dvdrip|x264|x265|h\.?264|h\.?265|hevc|avc|av1|10bit|8bit|aac|flac|ac3|dts|dual[- ]?audio|multi[- ]?sub|chs|cht|gb|big5))+\s*$");
    static BatchEpisode? FileEpisode(string path){
        string stem=Path.GetFileNameWithoutExtension(path);
        int season=AliasIndex.CollectionSeason(path);
        string clean=ReleaseTail.Replace(stem,"");
        // A half episode (02.5) is opt-in; release metadata after the episode number (E01.1080p, E01.10bit) is not.
        if(season<0||Regex.IsMatch(clean,@"[.．]5(?!\d)|\d\s*[~～–至]\s*\d"))return null;
        // For bare episode files only a named root folder can supply the series.
        var bare=Regex.Match(clean,@"(?i)^(?:S\d{1,2})?(?:EP?|第)?(?<ep>[0-9]{1,3})(?:集|話|话)?$");
        if(bare.Success&&path.Contains('/')){
            var root=AliasIndex.CollectionSeries(path.Split('/')[0]);
            if(root.Name.Length<3||root.Name is "合集下载" or "下载合集" or "BATCH" or "COMPLETE")return null;
            int number=int.Parse(bare.Groups["ep"].Value);
            return number==0?null:new(root.Name,season,number);
        }
        var parsed=SubtitleCatalog.Key(NameSeason.Replace(clean," "));
        if(parsed is not {} ep||season>0&&ep.Season>1&&season!=ep.Season)return null;
        return new(ep.Name,season,ep.Number);
    }
    static string? HalfNumber(string path){
        var name=Path.GetFileNameWithoutExtension(path);
        var half=Regex.Match(name,@"(?i)(?:第|(?:^|[\s\[【_(（-]|S\d{1,2})(?:EP?)?)(?<n>[0-9]{1,3})[.．]5(?:v\d)?(?:话|話|集|回)?(?=$|[\s\]】)）_[(【])");
        return half.Success?int.Parse(half.Groups["n"].Value)+".5":null;
    }
    internal static CollectionFile[] CollectionFiles(string[] paths,IEnumerable<Job> jobs){
        var known=jobs.Where(j=>j.Episode>0&&j.ExtraLabel==null&&j.Origin is not (JobOrigin.ManualMagnet or JobOrigin.Supplement))
            .Select(j=>{
                var series=AliasIndex.CollectionSeries(j.Name);
                return new BatchEpisode(series.Name,series.Season,j.Episode);
            }).ToHashSet();
        var rows=new List<(string Text,string Tag,bool Existing,BatchEpisode? Key)>();
        foreach(string path in paths){
            string text=path[(path.IndexOf('/')+1)..];
            if(Regex.IsMatch(path,@"(?i)(?<![a-z])(?:OVA|OAD|SP|specials?|extras?|PV|NCOP|NCED|OP|ED|bonus|trailer)(?![a-z])|特典|番外|剧场版|劇場版|特别篇|特別篇|特别编|特別編|特别版|特別版|总集篇|總集篇|总集编|總集編")){
                rows.Add((text,"特典",false,null));continue;
            }
            if(FileEpisode(path) is not {} key){
                rows.Add((text,"手选",false,null));continue;
            }
            string season=key.Season==0?"季未知":$"第{key.Season}季";
            rows.Add((text,$"{season} · {key.Episode:00}",known.Contains(key),key));
        }
        var counts=rows.Where(r=>r.Key.HasValue).GroupBy(r=>r.Key!.Value).ToDictionary(g=>g.Key,g=>g.Count());
        // Unknown seasons can overlap any explicit season of the same series and number.
        var uncertain=counts.Keys.Concat(known).GroupBy(k=>(k.Name,k.Episode))
            .Where(g=>g.Any(k=>k.Season==0)&&g.Any(k=>k.Season!=0)).Select(g=>g.Key).ToHashSet();
        return rows.Select(r=>{
            if(r.Key is {} candidate&&uncertain.Contains((candidate.Name,candidate.Episode))&&
                (candidate.Season==0||!r.Existing))
                return new CollectionFile(r.Text,r.Tag,"手选",false);
            if(r.Tag=="手选"&&HalfNumber(r.Text) is {} half)return new CollectionFile(r.Text,half,"手选",false);
            if(r.Tag=="特典"){
                var kind=Regex.Match(Path.GetFileName(r.Text),@"(?i)(?<![a-z])(?:OVA|OAD|NCOP|NCED|SP)(?![a-z])");
                if(kind.Success)return new CollectionFile(r.Text,kind.Value.ToUpperInvariant(),"特典",false);
            }
            bool duplicate=r.Key is {} key&&counts[key]>1;
            string status=r.Existing?"已有":duplicate?"多版":r.Key.HasValue?"缺集":r.Tag;
            return new CollectionFile(r.Text,r.Key.HasValue?r.Tag:"—",status,r.Key.HasValue&&!r.Existing&&!duplicate);
        }).ToArray();
    }
}
