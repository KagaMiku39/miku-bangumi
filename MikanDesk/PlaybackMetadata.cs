using System.Text.RegularExpressions;

partial class Desk {
    internal static (string Main,string Detail) PlaybackInfo(Episode ep,string? downloadedName=null){
        string title=ep.Title;
        string filename=Path.GetFileName(ep.Job?.FileName??"");
        string info=title+" "+downloadedName+" "+filename;
        bool Has(string pattern)=>Regex.IsMatch(info,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        var tags=new List<string>{ep.Job?.ExtraLabel??$"第 {ep.Number:00} 集"};
        var resolution=Regex.Match(info,@"(?i)(?<!\d)(4320|2160|1440|1080|720|480)([pi]|\b)");
        if(resolution.Success)tags.Add(resolution.Groups[1].Value+(resolution.Groups[2].Value.Equals("i",StringComparison.OrdinalIgnoreCase)?"i":"p"));
        else if(Has(@"\b4K\b"))tags.Add("4K");
        string medium=Has(@"BD[- .]?Rip|Blu[- ]?Ray|\[BD\]")?"蓝光":Has(@"WEB[- .]?DL")?"WEB-DL":Has("WEB[- .]?Rip")?"WEBRip":Has("HDTV")?"HDTV":"";
        if(medium!="")tags.Add(medium);
        if(Has("HEVC|[xh][. ]?265"))tags.Add("HEVC");
        else if(Has("AVC|[xh][. ]?264"))tags.Add("H.264");
        else if(Has(@"\bAV1\b"))tags.Add("AV1");
        if(Has(@"10[- ]?bits?|Hi10P"))tags.Add("10 bit");
        string group=Regex.Match(new[]{title,downloadedName,filename}.FirstOrDefault(x=>x?.TrimStart().StartsWith('[')==true||x?.TrimStart().StartsWith('【')==true)??"",@"^\s*[\[【]([^\]】\r\n]{1,72})[\]】]").Groups[1].Value.Trim();
        var detail=new List<string>();
        if(group.Length>0&&!Regex.IsMatch(group,@"(?i)^(?:\d+|\d{3,4}[pi]|(?:BD|WEB)[^\]]*|简繁|简中|繁中|CHS|CHT|HEVC|AVC|\d{4}年.*|TV版.*)$"))
            detail.Add((group.Contains("字幕组")?"字幕组 ":"发布 ")+group);
        if(ep.Job is {SubtitleGroup:{Length:>0} source,SubtitleLanguage:{} language})
            detail.Add($"外挂 {language} · {source}");
        else{
            bool simple=Has(@"简[体中日繁双]|簡[體中日繁雙]|[\[【 /]简[ /\]】]|CHS|JPSC|\bSC\b"),trad=Has(@"繁[体體中日]|[ /【\[]繁[ /\]】]|简繁|簡繁|CHT|JPTC|\bTC\b");
            string lang=Has(@"(?:简|簡)[ /+&]*繁[ /+&]*日|CHS[ /+&_.-]*CHT[ /+&_.-]*JP")?"简繁日":
                SimplifiedDual(info)?"简日双语":Has("繁日|繁[体體中]日")?"繁日双语":simple&&trad?"简繁":simple?"简中":trad?"繁中":"";
            if(lang!="")detail.Add(lang);
            if(Has("内嵌|內嵌|HardSub"))detail.Add("内嵌");
            else if(Has("内封|內封|SoftSub|(?:ASS|SRT)x[1-9]"))detail.Add("内封");
            else if(Has("外挂|外掛"))detail.Add("外挂");
        }
        if(Has(@"\bASS(?:x\d+)?\b"))detail.Add("ASS");
        else if(Has(@"\bSRT(?:x\d+)?\b"))detail.Add("SRT");
        if(detail.Count==0)detail.Add(ep.Job?.Local==true?"本地视频":"发布信息未标注");
        return (string.Join("  ·  ",tags),string.Join("  ·  ",detail));
    }
}
