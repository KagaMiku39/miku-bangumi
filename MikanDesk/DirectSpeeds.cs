using System.Text.Json;
using System.Text.RegularExpressions;

// One sample per transfer, only during unrestricted downloads. No URLs or titles on disk.
sealed class DirectSpeeds {
    internal record Sample(string Group,double Rate,DateTime At);
    readonly Dictionary<string,(int Count,double Sum)> window=new();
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
    static string Group(string title){
        var m=Regex.Match(title,@"^\s*[\[【]([^\]】]{2,48})[\]】]");
        return m.Groups[1].Value.Trim().ToLowerInvariant();
    }
    internal double Bonus(string title){
        string group=Group(title);
        if(group.Length==0)return 0;
        var rates=history.Values.Where(s=>s.Group==group).OrderByDescending(s=>s.At).Take(6).Select(s=>s.Rate).ToArray();
        return rates.Length<2?0:Math.Clamp((rates.Average()-2)*2,-4,6);
    }
    internal void Observe(IEnumerable<Job> jobs,Dictionary<string,Transfer> tasks){
        bool changed=false;
        foreach(var j in jobs){
            if(history.ContainsKey(j.Hash)||!tasks.TryGetValue(j.Hash,out var t)||t.state!="downloading"||
                t.progress<0.03||t.progress>0.95||t.dlspeed<=0)continue;
            string group=Group(j.Title);if(group.Length==0)continue;
            var (n,sum)=window.GetValueOrDefault(j.Hash);
            sum+=t.dlspeed/1048576d;
            if(++n<8){window[j.Hash]=(n,sum);continue;}
            window.Remove(j.Hash);history[j.Hash]=new(group,sum/n,DateTime.UtcNow);changed=true;
        }
        if(!changed)return;
        while(history.Count>256)history.Remove(history.MinBy(p=>p.Value.At).Key);
        try{
            File.WriteAllBytes(path+".tmp",JsonSerializer.SerializeToUtf8Bytes(history));
            File.Move(path+".tmp",path,true);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
    }
}