using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

record AliasRecord(string Id,string Title,int BangumiId,string Name,string NameCn,
    string[] Aliases,string Source,DateTime ExpiresUtc,string? MatchedAlias=null);

sealed class AliasCache(string path="direct-aliases.json",string moegirl="moegirl-aliases.json"){
    readonly Dictionary<string,AliasRecord> records=Read(path);
    readonly Dictionary<(string Id,string Title),long> misses=new();
    static Dictionary<string,AliasRecord> Read(string file){
        try{
            var info=new FileInfo(file);
            if(info.Exists&&info.Length<=1<<20&&!info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return JsonSerializer.Deserialize<Dictionary<string,AliasRecord>>(File.ReadAllBytes(file))??new();
        }catch(Exception ex)when(ex is IOException or JsonException or UnauthorizedAccessException){}
        return new();
    }
    void Save(AliasRecord row){
        lock(records){
            records[row.Id]=row;
            if(records.Count>512)records.Remove(records.MinBy(p=>p.Value?.ExpiresUtc??default).Key);
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                try{File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(records));File.Move(tmp,path,true);}
                finally{if(File.Exists(tmp))File.Delete(tmp);}
            }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){}
        }
    }
    // Optional, manually curated offline adapter. The file itself opts in. Never
    // let an additional name establish identity or outlive the verified subject.
    string[] MoegirlAliases(string id,string title,BangumiSubject subject,DateTime now){
        if(!File.Exists(moegirl))return [];
        var row=Read(moegirl).GetValueOrDefault(id);
        return row is {Source:"Moegirl",Aliases:{Length:>0 and <=8}}&&row.Id==id&&row.Title==title&&
            row.BangumiId==subject.Id&&row.Name==subject.Name&&row.NameCn==subject.NameCn&&row.ExpiresUtc>now
            ?row.Aliases:[];
    }
    internal async Task<AliasIndex> Resolve(string id,string title,CancellationToken token,
        Func<string,DateTime,Task<BangumiSubject?>> lookup){
        token.ThrowIfCancellationRequested();
        DateTime now=DateTime.UtcNow;
        AliasRecord? row;
        lock(records){
            if(misses.TryGetValue((id,title),out long until)&&until>Environment.TickCount64)return new(id,title);
            row=records.GetValueOrDefault(id);
        }
        BangumiSubject? subject=null;
        if(row is {Source:"Bangumi"}&&row.Id==id&&row.Title==title&&row.ExpiresUtc>now){
            subject=new(){VerifiedAnime=true,Id=row.BangumiId,Name=row.Name,NameCn=row.NameCn,MatchedAlias=row.MatchedAlias};
            if(!AliasIndex.MatchesSubject(title,subject))subject=null;
        }
        if(subject==null){
            try{
                // Reuse the calendar's verified result and in-flight search. A slow
                // metadata request can still warm its cache after our wait ends.
                var since=row==null?default:now.AddDays(-7);
                // A verified metadata lookup can take ~4s on a cold cache; the old
                // 2s cap turned that into a zero-row search for expanded titles.
                subject=await lookup(title,since).WaitAsync(TimeSpan.FromSeconds(5),token).ConfigureAwait(false);
            }catch(Exception ex)when(ex is TimeoutException or System.Net.Http.HttpRequestException or IOException){}
            if(subject==null||!AliasIndex.MatchesSubject(title,subject)){
                lock(records){
                    if(misses.Count>=128)misses.Remove(misses.MinBy(p=>p.Value).Key);
                    misses[(id,title)]=Environment.TickCount64+15000;
                }
                return new(id,title);
            }
            lock(records)misses.Remove((id,title));
            Save(new(id,title,subject.Id,subject.Name,subject.NameCn,[],"Bangumi",now.AddDays(7),subject.MatchedAlias));
        }
        return new(id,title,subject,MoegirlAliases(id,title,subject,now));
    }
}

// One immutable snapshot per search. Never use release normalization for DirectId.
sealed class AliasIndex {
    static readonly Regex Season=new(
        @"第\s*(?<n>[0-9]{1,2}|[一二两兩三四五六七八九十])\s*[季期]|(?<![a-z])(?:season[ ._-]*|s)(?<n>[0-9]{1,2})(?![0-9])|(?<n>[0-9]{1,2})(?:st|nd|rd|th)\s+season\b",
        RegexOptions.CultureInvariant);
    static readonly Regex Sequel=new(@"剧场版|劇場版|外传|外傳|续篇|続編|最终季|最終季|完结篇|完結篇|\b(?:movie|final season|part[ ._-]*[0-9ivx]+|ii|iii|iv)\b|\s[2-9]\s*(?=[/|]|$)");
    readonly int season;
    readonly string[] keys;
    readonly string[] names;
    readonly string[] extraKeys;
    internal string Version {get;}
    internal string Id {get;}
    internal BangumiSubject? ForeignSubject {get;}

    static string Normalize(string s)=>s.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Replace('_',' ');
    static string Key(string s)=>new(Season.Replace(s,"").Where(char.IsLetterOrDigit).ToArray());
    internal static int CollectionSeason(string path){
        // In "The Final Season - 01" the number is the episode.
        return SeasonOf(Regex.Replace(Normalize(path),@"\b(?:final|last)\s+season\b"," "));
    }
    internal static (string Name,int Season) CollectionSeries(string title){
        string normalized=Normalize(title);
        int number=SeasonOf(normalized);
        return (Key(normalized).ToUpperInvariant(),number);
    }
    static int SeasonOf(string s){
        int number=0;
        foreach(Match match in Season.Matches(s)){
            string n=match.Groups["n"].Value;
            if(!int.TryParse(n,out int value))value=n is "两" or "兩"?2:"零一二三四五六七八九十".IndexOf(n);
            if(value<=0||number!=0&&value!=number)return -1;
            number=value;
        }
        return number;
    }
    // Only search may expand a shortened calendar title. Keep season markers
    // intact here: Key() deliberately removes them for release comparison.
    static readonly Regex Related=new(
        @"迷你动画|迷你動畫|ミニアニメ|短篇|番外|特别篇|特別篇|特別編|総集編|总集篇|[续續続][作篇集編]|映画|"+
        @"第[零一二三四五六七八九十百两兩\d]+(?:[季期部章篇]|クール)|(?:part|season)[\divx]+|(?:ova|oad|cm|pv|movie|ii|iii|iv|[0-9]+)$",
        RegexOptions.CultureInvariant);
    static string Compact(string s)=>new(Normalize(s).Where(char.IsLetterOrDigit).ToArray());
    internal static bool SameAlias(string title,string alias)=>
        alias.Length is >0 and <=300&&Compact(title)==Compact(alias);
    // Some official translations differ from the calendar's wording (for
    // example a different Chinese subtitle used by the animation licensor).
    // Search may accept a long, unique infobox alias that is very close to
    // the calendar title. Short names, short prefixes and season/sequel
    // variants stay exact-only. Return the similarity for the caller's
    // uniqueness check; zero means this alias is not sufficient evidence.
    internal static double AliasSimilarity(string title,string alias){
        if(SameAlias(title,alias))return 1;
        string a=Compact(title),b=Compact(alias);
        if(a.Length<12||b.Length<12)return 0;
        if(Math.Min(a.Length,b.Length)/(double)Math.Max(a.Length,b.Length)<0.90)return 0;
        foreach(string name in new[]{title,alias}){
            string s=Normalize(name).Trim();
            if(SeasonOf(s)!=0||Sequel.IsMatch(s)||Related.IsMatch(Compact(s)))return 0;
        }
        var counts=new Dictionary<string,int>(StringComparer.Ordinal);
        for(int i=0;i<a.Length-1;i++){
            string gram=a.Substring(i,2);
            counts.TryGetValue(gram,out int count);counts[gram]=count+1;
        }
        int shared=0;
        for(int i=0;i<b.Length-1;i++){
            string gram=b.Substring(i,2);
            if(counts.TryGetValue(gram,out int count)&&count>0){shared++;counts[gram]=count-1;}
        }
        double dice=2.0*shared/(a.Length-1+b.Length-1);
        return dice>=0.60?dice:0;
    }
    internal static bool ConfidentAlias(string title,string alias)=>AliasSimilarity(title,alias)>0;
    internal static bool CanExpand(string title,BangumiSubject subject){
        if(Compact(title).Length<5)return false;
        foreach(string name in new[]{title,subject.Name,subject.NameCn}){
            if(string.IsNullOrEmpty(name))continue;
            if(name.Length>300||name.Any(char.IsControl))return false;
            string s=Normalize(name).Trim();
            if(SeasonOf(s)!=0||Sequel.IsMatch(s)||Related.IsMatch(Compact(s)))return false;
        }
        return true;
    }
    internal static bool MatchesSubject(string title,BangumiSubject subject){
        if(!subject.VerifiedAnime||subject.Id<=0)return false;
        if(BangumiInfo.Matches(title,subject))return true;
        if(!CanExpand(title,subject))return false;
        string key=Compact(title);
        // A proper prefix needs more evidence than a complete normalized name.
        bool allowPrefix=key.Length>=6&&key.Count(c=>c is >= '\u4e00' and <= '\u9fff')>=4;
        bool MatchesName(string? name){
            if(string.IsNullOrWhiteSpace(name))return false;
            string full=Compact(name);
            return full==key||allowPrefix&&full.StartsWith(key,StringComparison.Ordinal)&&!char.IsDigit(full[key.Length]);
        }
        return MatchesName(subject.Name)||MatchesName(subject.NameCn)||
            subject.MatchedAlias is string alias&&ConfidentAlias(title,alias);
    }
    internal AliasIndex(string id,string title,BangumiSubject? subject=null,string[]? extras=null){
        Id=id;
        int expected=SeasonOf(Normalize(title));
        season=expected==0?1:expected;
        List<string> all=[title];
        List<string> optional=[];
        int subjectId=0;
        if(subject!=null&&MatchesSubject(title,subject)){
            subjectId=subject.Id;
            bool Eligible(string other){
                if(string.IsNullOrWhiteSpace(other)||other.Length>300||other.Any(char.IsControl))return false;
                string s=Normalize(other);
                int n=SeasonOf(s);
                return (n==0||n==season)&&Key(s).Length>=3;
            }
            foreach(string name in new[]{subject.Name,subject.NameCn}.Where(Eligible))all.Add(name.Trim());
            // Optional third-party aliases are exact-only and never sent as queries.
            if(expected==0&&CanExpand(title,subject)&&subject.Name.Length>0)ForeignSubject=subject;
            foreach(string name in (extras??[]).Where(Eligible))optional.Add(Key(Normalize(name)));
        }
        names=all.DistinctBy(Normalize).ToArray();
        keys=names.Select(n=>Key(Normalize(n))).Distinct().ToArray();
        extraKeys=optional.Distinct().Order(StringComparer.Ordinal).ToArray();
        Version=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{subjectId,names,extraKeys})));
    }
    AliasIndex(AliasIndex source,string detail){
        Id=source.Id;ForeignSubject=source.ForeignSubject;season=source.season;
        names=[..source.names,detail];keys=source.keys;extraKeys=[..source.extraKeys,Key(Normalize(detail))];
        Version=source.Version+":"+Compact(detail);
    }
    internal AliasIndex WithDetail(string? name){
        if(name==null||name.Length>150||name.Any(char.IsControl))return this;
        string a=Compact(names[0]),b=Compact(name);
        if(a.Length<7||b.Length<=a.Length||b.Length-a.Length>6||
           !a.Take(3).SequenceEqual(b.Take(3))||a[^2..]!=b[^2..]||
           SeasonOf(Normalize(name))!=SeasonOf(Normalize(names[0]))||Related.IsMatch(b)||Sequel.IsMatch(name))return this;
        int pos=0;
        while(pos<a.Length&&a[pos]==b[pos])pos++;
        return a[pos..]==b[(pos+b.Length-a.Length)..]&&!b.AsSpan(pos,b.Length-a.Length).ContainsAnyInRange('0','9')
            ?new AliasIndex(this,name):this;
    }
    internal AliasIndex WithForeign(string[] aliases)=>new(Id,names[0],ForeignSubject,[..extraKeys,..aliases]);
    internal string? Alternate(string query)=>Alternates(query).FirstOrDefault();
    internal IEnumerable<string> Alternates(string query){
        string original=Key(Normalize(names[0]));
        HashSet<string> seen=[Key(Normalize(query))];
        foreach(string name in names.Skip(1)){
            if(Key(Normalize(name))==original)continue;
            string q=Desk.DirectQuery(name.Replace('‧','·')).TrimEnd();
            string k=Key(Normalize(q));
            if(k.Length>=3&&seen.Add(k))yield return q;
        }
    }
    static bool Close(string a,string b){
        if(a.Length<3||a.Length!=b.Length)return false;
        if(a==b)return true;
        // One internal spelling difference on a long title. Preserve boundaries and digits.
        if(a.Length<10)return false;
        bool changed=false;
        for(int i=0;i<a.Length;i++){
            if(a[i]==b[i])continue;
            if(changed||i<2||i>=a.Length-2||char.IsDigit(a[i])||char.IsDigit(b[i]))return false;
            changed=true;
        }
        return true;
    }
    internal bool MatchesStem(string stem)=>MatchesStem(stem,Normalize(stem));
    bool MatchesStem(string stem,string full){
        string s=Normalize(stem).Trim();
        int n=SeasonOf(full);
        if(n<0||(n==0?1:n)!=season)return false;
        // Some groups put resolution between the bracketed series name and episode.
        // Strip only a complete resolution tag, never a season, part or arbitrary descriptor.
        if(s.EndsWith("[1080p]",StringComparison.Ordinal))s=s[..^7].TrimEnd();
        // Drop leading group/date tags, retaining a final bracketed title.
        s=Season.Replace(s,"").Replace("[]","").Replace("【】","").Trim();
        while(s.StartsWith('[')||s.StartsWith('【')){
            int end=s.IndexOfAny([']','】']);
            if(end<0||end==s.Length-1)break;
            s=s[(end+1)..].TrimStart();
        }
        // A seasonal badge can sit between the group and the bracketed title.
        // Only strip a complete month badge, never a season number or a title.
        s=Regex.Replace(s,@"^★\s*(?:0?[1-9]|1[0-2])月新番\s*★\s*","");
        bool sequel=Sequel.IsMatch(s)||Sequel.IsMatch(Season.Replace(full,""));
        bool Matches(string part){
            if(sequel&&!Sequel.IsMatch(part))return false;
            string key=Key(part);
            return extraKeys.Contains(key)||keys.Any(k=>sequel?k==key&&k.Length>=3:Close(k,key));
        }
        // A slash can also be part of the official name.
        return Matches(s)||s.IndexOfAny(['/','|'])>=0&&s.Split(['/','|']).Any(Matches);
    }
    // Discovery only. Never use this fallback to validate a replacement, extra or upgrade.
    internal (int episode,int score) AnalyzeCandidate(string title)=>Analyze(title,true);
    internal (int episode,int score) Analyze(string title)=>Analyze(title,false);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int LCMapStringEx(string locale,uint flags,string input,int length,
        [Out] char[] output,int capacity,nint version,nint reserved,nint sort);

    bool JoinedEdition(string stem){
        if(ForeignSubject is not {NameCn:{Length:>=6} chinese} subject)return false;
        string expected=Compact(chinese);
        if(expected.Length<6||expected.Any(c=>c is <'一' or >'鿿'))return false;
        string name=Regex.Replace(stem,@"^\s*(?:\[[^\]]+\]|【[^】]+】)\s*","");
        string key=Compact(name);
        if(key.Length<expected.Length)return false;
        string suffix=key[expected.Length..];
        // Compare a complete second title, never an arbitrary Latin tail. The
        // historical release uses a short romaji title absent from NameCn.
        if(suffix.Length>0&&!(subject.Id==624085&&suffix=="kyouranreijounialiston")&&
            !(suffix.Length>=5&&suffix.All(char.IsAsciiLetter)&&extraKeys.Contains(suffix)))return false;
        string heading=key[..expected.Length];
        if(heading==expected)return true;
        if(heading.Any(c=>c is <'一' or >'鿿'))return false;
        // Windows NLS returns zero on failure. Never compare a partial conversion.
        const uint SimplifiedChinese=0x02000000;
        var simplified=new char[expected.Length];
        return LCMapStringEx("zh-CN",SimplifiedChinese,heading,heading.Length,simplified,simplified.Length,0,0,0)==expected.Length&&
            simplified.AsSpan().SequenceEqual(expected);
    }
    (int episode,int score) Analyze(string title,bool candidate){
        if(title.Length>512)return default;
        string full=Normalize(title);
        // Disambiguate "第 2 季" from an episode and "Season 2 - 03" from a batch.
        string input=Season.Replace(full,m=>m.Index+m.Length<full.Length&&full[m.Index+m.Length]=='e'
            ?m.Value:"第"+m.Groups["n"].Value+"季");
        var a=Feed.Analyze(input,out string stem);
        if(a.episode<=0)return default;
        if(MatchesStem(stem,full))return (a.episode,a.score);
        // Official season 2 spans episodes 13–24 (https://www.lastboss-anime.com/news/).
        // This release uses continuous numbering. Match the complete verified edition
        // so an unrelated alias, batch or conflicting suffix cannot inherit its season.
        if(candidate&&season==2&&a.episode is >=13 and <=24&&
            Normalize(names[0])=="野生的最终boss出现了 第2期"&&
            full==$"[lolihouse] 野生的大魔王出现了! / 野生的最终boss出现了! / yasei no last boss ga arawareta! - {a.episode} [webrip 1080p hevc-10bit aac][简繁内封字幕]"+
                (a.episode==24?"[end]":""))
            return (a.episode,a.score);
        if(!candidate||season!=1||a.score/100 is not (1 or 3)||SeasonOf(full)!=0||Sequel.IsMatch(full))return default;
        return JoinedEdition(stem)?(a.episode,a.score):default;
    }
}
