using System.Text.Json;
using System.Text.RegularExpressions;

// One sample per transfer, only during unrestricted downloads. No URLs or titles on disk.
sealed class DirectSpeeds {
    internal record Sample(string Group,double Rate,DateTime At,int Tier=0,double? Mean30=null,DateTime? Measured=null);
    // Transfer.downloaded is cumulative. Interpolate the left edge between
    // polls instead of folding qB's instantaneous, already-smoothed rate into it.
    sealed class Rolling(int tier){
        internal readonly int Tier=tier;
        readonly List<(long Time,long Bytes)> points=[];
        internal double? Rate {get;private set;}
        internal long Last {get;private set;}
        internal long Saved {get;set;}=-30000;
        internal void Add(long time,long bytes){
            if(points.Count>0&&(time<Last||time-Last>10000||bytes<points[^1].Bytes)){
                points.Clear();Rate=null;Saved=-30000;
            }
            if(points.Count>0&&time==Last)return;
            Last=time;
            points.Add((time,bytes));
            long start=time-30000;
            while(points.Count>1&&points[1].Time<=start)points.RemoveAt(0);
            if(points[0].Time>start)return;
            var a=points[0];var b=points[1];
            double before=a.Bytes+(b.Bytes-a.Bytes)*((double)(start-a.Time)/(b.Time-a.Time));
            Rate=(bytes-before)/(30*1048576d);
        }
    }
    readonly Dictionary<string,Rolling> rolling=new(StringComparer.OrdinalIgnoreCase);
    internal void Interrupt(){rolling.Clear();window.Clear();}
    internal double? Live(string hash,long? now=null)=>rolling.TryGetValue(hash,out var r)&&
        (now??Environment.TickCount64)-r.Last is >=0 and <=10000?r.Rate:null;
    internal bool SlowSimplified(string hash,int floor)=>rolling.TryGetValue(hash,out var r)&&r.Tier==3&&Live(hash) is double rate&&rate<floor;
    internal static bool Beats(double baseline,double? alternative,int tier,int floor)=>
        baseline>=0&&baseline<floor&&alternative is double rate&&double.IsFinite(rate)&&tier is 1 or 2&&
        rate>=baseline+1&&rate>=baseline*(tier==2?1.5:2);
    internal double? Estimate(DirectRelease row){
        if(Live(row.Hash) is double live)return live;
        var now=DateTime.UtcNow;
        bool Fresh(Sample s)=>s.Measured is DateTime when&&when<=now&&when>=now.AddDays(-7)&&s.Mean30 is >=0;
        if(history.TryGetValue(row.Hash,out var exact)&&Fresh(exact))return exact.Mean30;
        string group=Group(row.Title);
        if(group.Length==0)return null;
        var rates=history.Values.Where(s=>s.Tier==row.Score/100&&s.Group==group&&Fresh(s))
            .OrderByDescending(s=>s.Measured).Take(9).Select(s=>s.Mean30!.Value).Order().ToArray();
        int mid=rates.Length/2;
        return rates.Length<3?null:(rates[mid]+rates[(rates.Length-1)/2])/2;
    }
    internal DirectRelease Pick(IEnumerable<DirectRelease> rows,int floor){
        // Subtitle compatibility precedes speed. Cross-cut timing can only
        // be confirmed after download, so reserve those for a missing edition.
        var all=rows.ToArray();
        if(all.Any(r=>!r.CrossVersion&&(r.Source!="NYAA"||r.Seeders>0)))
            all=all.Where(r=>!r.CrossVersion).ToArray();
        // A verified active alternative beats a known empty swarm, even if
        // the empty swarm has a historical speed or a preferred language.
        if(all.Any(r=>r.Source=="NYAA"&&r.Seeders>0&&r.TorrentUrl.Length>0&&r.Episode==all[0].Episode))
            all=all.Where(r=>r.Source!="NYAA"||r.Seeders>0).ToArray();
        var embedded=all.Where(r=>!r.Sidecar).ToArray();
        if(embedded.Length==0||embedded.Length==all.Length)return PickLanguage(all,floor);
        var best=PickLanguage(embedded,floor);
        var speed=Estimate(best);
        if(speed>=floor)return best;
        double Rank(DirectRelease r)=>Desk.InitialUtility(r)+Bonus(r.Title);
        foreach(var alt in all.Where(r=>r.Sidecar&&r.Episode==best.Episode&&r.Seeders>=5)
            .OrderBy(EstimatedSeconds).ThenByDescending(Rank)){
            var estimate=Estimate(alt);
            if(speed is double rate){
                if(estimate is double rival&&rival>=rate+1&&rival>=rate*1.5&&
                    (best.Size<=0||alt.Size/rival<best.Size/Math.Max(rate,.01)))return alt;
            }else if(estimate is not <=0&&Rank(alt)>=Rank(best)+6)return alt;
        }
        return best;
    }
    double EstimatedSeconds(DirectRelease row)=>row.Size>0&&Estimate(row) is >0 and double rate
        ?row.Size/(rate*1048576d):double.PositiveInfinity;
    DirectRelease PickLanguage(IEnumerable<DirectRelease> rows,int floor){
        var ranked=rows.OrderByDescending(r=>Desk.InitialUtility(r)+Bonus(r.Title))
            .ThenByDescending(r=>r.Score).ThenByDescending(r=>r.Size).ToArray();
        var simple=ranked.Where(r=>r.Score>=300)
            .OrderBy(r=>Estimate(r) is <=0).ThenBy(EstimatedSeconds).ThenByDescending(Estimate).FirstOrDefault();
        if(simple==null)return ranked.First();
        // Without a baseline don't infer a numeric advantage from a tracker count.
        if(Estimate(simple) is not double speed){
            // A bare hash still has to find metadata. Prefer an available .torrent
            // with simplified subtitles over an unmeasured magnet for this episode.
            if(simple.Source!="NYAA"&&simple.TorrentUrl.Length==0&&simple.Magnet.Length>0){
                var seeded=ranked.FirstOrDefault(r=>r.Source=="NYAA"&&r.Episode==simple.Episode&&
                    r.Seeders>=1&&r.TorrentUrl.Length>0&&(r.Score>=300||r.Score>=200&&Desk.SimplifiedDual(r.Title)));
                if(seeded!=null)return seeded;
                var active=ranked.FirstOrDefault(r=>r.Source=="NYAA"&&r.Episode==simple.Episode&&
                    r.Seeders>=10&&r.TorrentUrl.Length>0&&r.Score>=100);
                if(active!=null)return active;
            }
            if(simple.Source=="NYAA"&&simple.Seeders is >0 and <=2){
                var alternative=ranked.FirstOrDefault(r=>r.Episode==simple.Episode&&r.Source=="NYAA"&&
                    r.Seeders>=20&&r.TorrentUrl.Length>0&&r.Score>=200&&Desk.SimplifiedDual(r.Title));
                if(alternative!=null)return alternative;
            }
            return simple.Source=="NYAA"&&simple.Seeders==0?ranked.First():simple;
        }
        if(speed>=floor)return simple;
        return ranked.Where(r=>r.Score<300).Select(r=>(row:r,rate:Estimate(r)))
            .Where(x=>Beats(speed,x.rate,x.row.Score/100,floor)&&
                (simple.Size<=0||x.row.Size<=0||EstimatedSeconds(x.row)<EstimatedSeconds(simple))).OrderBy(x=>EstimatedSeconds(x.row)).ThenByDescending(x=>x.rate)
            .Select(x=>x.row).FirstOrDefault()??simple;
    }
    // Per-transfer robust rate: median of three full-speed observations.
    // Avoids one stall/burst deciding a subtitle group's history.
    readonly Dictionary<string,List<double>> window=new();
    readonly Dictionary<string,Sample> history=new(StringComparer.OrdinalIgnoreCase);
    readonly string path;
    internal DirectSpeeds(string path="direct-speeds.json"){
        this.path=path;
        try{
            if(File.Exists(path)&&new FileInfo(path).Length<256000){
                foreach(var (hash,s) in JsonSerializer.Deserialize<Dictionary<string,Sample>>(File.ReadAllBytes(path))??new())
                    if(s!=null&&s.At>DateTime.UtcNow.AddDays(-30)&&s.At<=DateTime.UtcNow&&s.Rate>=0)history[hash]=s;
            }
        }catch(Exception e)when(e is IOException or JsonException or UnauthorizedAccessException){}
    }
    internal static string Group(string title){
        var m=Regex.Match(title,@"^\s*[\[【]([^\]】]{2,48})[\]】]");
        return m.Groups[1].Value.Trim().ToLowerInvariant();
    }
    internal double Bonus(string title){
        string group=Group(title);
        if(group.Length==0)return 0;
        var rates=history.Values.Where(s=>s.Group==group).OrderByDescending(s=>s.At).Take(10).Select(s=>s.Rate).OrderBy(x=>x).ToArray();
        if(rates.Length<3)return 0;
        double median=rates.Length%2==1?rates[rates.Length/2]:(rates[rates.Length/2-1]+rates[rates.Length/2])/2;
        // Weak, bounded signal: needs 3 distinct transfers before affecting a
        // group and never overwhelms live Nyaa swarm size or language weights.
        double strength=Math.Clamp(3*Math.Log2((median+0.5)/2.5),-4,4);
        return strength*rates.Length/(rates.Length+5.0);
    }
    internal void Observe(IEnumerable<Job> jobs,Dictionary<string,Transfer> tasks,long? tick=null){
        long time=tick??Environment.TickCount64;
        bool changed=false;
        var active=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var j in jobs){
            if(j.Local||!tasks.TryGetValue(j.Hash,out var t)||t.state is not ("downloading" or "forcedDL" or "stalledDL")||
                t.dl_limit>0||t.progress>=1||t.downloaded<0||!active.Add(j.Hash))continue;
            if(!rolling.TryGetValue(j.Hash,out var r))rolling[j.Hash]=r=new(j.MatchChinese?2:Feed.Analyze(j.Title).score/100);
            r.Add(time,t.downloaded);
            if(r.Rate is double avg&&time-r.Saved>=30000){
                var now=DateTime.UtcNow;
                var sample=history.GetValueOrDefault(j.Hash)??new Sample(Group(j.Title),avg,now);
                history[j.Hash]=sample with{Tier=r.Tier,Mean30=avg,Measured=now};
                r.Saved=time;changed=true;
            }
            if(history.ContainsKey(j.Hash)||t.state!="downloading"||
                t.progress<0.005||t.progress>0.98||t.dlspeed<=0)continue;
            string group=Group(j.Title);if(group.Length==0)continue;
            if(!window.TryGetValue(j.Hash,out var samples))window[j.Hash]=samples=[];
            samples.Add(t.dlspeed/1048576d);
            // Fast releases can finish within the 3s poll cadence, so requiring
            // eight samples systematically lost exactly the healthiest swarms.
            if(samples.Count<3)continue;
            window.Remove(j.Hash);samples.Sort();
            double rate=samples.Count%2==1?samples[samples.Count/2]:(samples[samples.Count/2-1]+samples[samples.Count/2])/2;
            history[j.Hash]=new(group,rate,DateTime.UtcNow);changed=true;
        }
        foreach(string hash in rolling.Keys.Where(h=>!active.Contains(h)).ToArray()){
            rolling.Remove(hash);window.Remove(hash);
        }
        if(!changed)return;
        while(history.Count>256)history.Remove(history.MinBy(p=>p.Value.At).Key);
        try{
            File.WriteAllBytes(path+".tmp",JsonSerializer.SerializeToUtf8Bytes(history));
            File.Move(path+".tmp",path,true);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
    }
}
