using System.Text.Json;
using System.Text.RegularExpressions;

// One sample per transfer, only during unrestricted downloads. No URLs or titles on disk.
sealed class DirectSpeeds {
    internal record Sample(string Group,double Rate,DateTime At);
    // Per-transfer robust rate: median of up to eight full-speed observations.
    // Avoids one stall/burst deciding a subtitle group's history.
    readonly Dictionary<string,List<double>> window=new();
    readonly Dictionary<string,Sample> history=new();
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
    internal void Observe(IEnumerable<Job> jobs,Dictionary<string,Transfer> tasks){
        bool changed=false;
        foreach(var j in jobs){
            if(history.ContainsKey(j.Hash)||!tasks.TryGetValue(j.Hash,out var t)||t.state!="downloading"||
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
        if(!changed)return;
        while(history.Count>256)history.Remove(history.MinBy(p=>p.Value.At).Key);
        try{
            File.WriteAllBytes(path+".tmp",JsonSerializer.SerializeToUtf8Bytes(history));
            File.Move(path+".tmp",path,true);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
    }
}
