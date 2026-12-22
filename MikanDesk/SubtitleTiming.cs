using System.Text.RegularExpressions;
using System.Text;
using System.Globalization;

// Shared desktop and CLI comparison. Dialogue onsets stay on this computer.
static partial class Timing {
    public record Match(int ShiftMs,double Scale,int Matches,double Coverage,double WorstQuarter,int MedianError,int P90,bool Reliable);
    static readonly Regex Ass=new(@"(?im)^Dialogue:\s*[^,\r\n]*,(?<s>\d:\d\d:\d\d\.\d\d),(?<e>\d:\d\d:\d\d\.\d\d),(?<style>[^,\r\n]+),");
    static readonly Regex Srt=new(@"(?m)^(?<s>\d\d:\d\d:\d\d,\d\d\d) --> (?<e>\d\d:\d\d:\d\d,\d\d\d)");
    static int Time(string t)=>checked((int)TimeSpan.ParseExact(t.Replace(',','.'),t.Length==10?@"h\:mm\:ss\.ff":@"hh\:mm\:ss\.fff",CultureInfo.InvariantCulture).TotalMilliseconds);
    internal static int[] Read(string file){
        if(new FileInfo(file).Length>4<<20)throw new InvalidDataException();
        return Onsets(File.ReadAllText(file,new UTF8Encoding(false,true)));
    }
    internal static int[] Onsets(string text){
        var items=Ass.Matches(text);
        if(items.Count==0)items=Srt.Matches(text);
        bool dialogue=items.Any(m=>m.Groups["style"].Value.StartsWith("Dial",StringComparison.OrdinalIgnoreCase));
        return items.Where(m=>!dialogue||m.Groups["style"].Value.StartsWith("Dial",StringComparison.OrdinalIgnoreCase))
            .Where(m=>Time(m.Groups["e"].Value)-Time(m.Groups["s"].Value) is >=300 and <=15000)
            .Select(m=>Time(m.Groups["s"].Value)).Distinct().Order().Take(2000).ToArray();
    }
    internal static byte[] Shift(byte[] source,int ms){
        string text=new UTF8Encoding(false,true).GetString(source);
        int count=0;
        string Stamp(Group time){
            int adjusted=Time(time.Value)+ms;
            if(adjusted<0||adjusted>=36000000)throw new InvalidDataException();
            return TimeSpan.FromMilliseconds(adjusted).ToString(@"h\:mm\:ss\.ff",CultureInfo.InvariantCulture);
        }
        string result=Ass.Replace(text,m=>{
            var a=m.Groups["s"];var b=m.Groups["e"];
            // Preserve invisible zero-duration ASS markers. Reversed intervals are invalid.
            if(Time(b.Value)<Time(a.Value))throw new InvalidDataException();
            count++;
            return m.Value[..(a.Index-m.Index)]+Stamp(a)+","+Stamp(b)+m.Value[(b.Index+b.Length-m.Index)..];
        });
        if(count==0||count!=Regex.Matches(text,@"(?im)^Dialogue:").Count)throw new InvalidDataException();
        return Encoding.UTF8.GetBytes(result);
    }
    // Karaoke syllables and signs can contribute hundreds of near-identical
    // timestamps in a single opening. Give spaced dialogue anchors equal votes.
    static int[] Anchors(int[] times){
        List<int> result=[];
        foreach(int t in times)if(result.Count==0||t-result[^1]>=600)result.Add(t);
        return result.ToArray();
    }
    // A global peak alone can hide a different cut at either end, a short
    // insertion or slow drift. Check overlapping windows against the full track.
    static bool Consistent(int[] input,int[] anchors,int[] reference,int shift){
        if(anchors.Length<45)return false;
        // Dense title cards can be invisible to sparse samples. Match each
        // timestamp at most once when checking contiguous missing sections.
        int next=0,gap=0;
        foreach(int t in input){
            while(next<reference.Length&&reference[next]<t+shift-250)next++;
            if(next<reference.Length&&reference[next]<=t+shift+250){next++;gap=0;}
            else if(++gap>=10)return false;
        }
        const int radius=220,window=12;
        int near=0,missing=0;
        var errors=new int[anchors.Length];
        for(int i=0;i<anchors.Length;i++){
            int t=anchors[i]+shift;
            int pos=Array.BinarySearch(reference,t);
            if(pos<0)pos=~pos;
            if(pos==reference.Length||pos>0&&t-reference[pos-1]<reference[pos]-t)pos--;
            int error=errors[i]=reference[pos]-t;
            if(Math.Abs(error)<=radius){near++;missing=0;}
            else if(++missing>=9)return false;
            if(i>=window&&Math.Abs(errors[i-window])<=radius)near--;
            if(i>=window-1&&near<3)return false;
        }
        // Consistent signed drift can still have low global absolute error
        // on a short episode. Compare the first and last fifth independently.
        static int? Center(ReadOnlySpan<int> sample){
            var hits=sample.ToArray().Where(e=>Math.Abs(e)<=300).Order().ToArray();
            return hits.Length<5?null:hits[hits.Length/2];
        }
        int edge=anchors.Length/5;
        if(Center(errors.AsSpan(0,edge)) is not int first||Center(errors.AsSpan(errors.Length-edge)) is not int last||
            Math.Abs(first-last)>130)return false;
        int span=Math.Clamp(anchors.Length/10,12,40);
        for(int start=0;start+span<=anchors.Length;start+=Math.Max(1,span/2)){
            var local=errors.AsSpan(start,span).ToArray();
            Array.Sort(local);
            if(Math.Abs(local[span/2])>170)return false;
        }
        return true;
    }
    internal static Match? Compare(int[] input,int[] reference){
        if(input.Length<60||reference.Length<60||input[^1]-input[0]<120000)return null;
        var anchors=Anchors(input);
        var targets=Anchors(reference);
        List<Match> candidates=[];
        foreach(double scale in new[]{1d,1001d/1000,1000d/1001,25d/24,24d/25,25*1001d/24000,24000d/(25*1001)}){
            var stamps=input.Select(x=>(int)Math.Round(x*scale)).ToArray();
            var histogram=new int[2401];
            int low=0;
            foreach(int anchor in anchors){
                int time=(int)Math.Round(anchor*scale);
                while(low<targets.Length&&targets[low]<time-120000)low++;
                for(int j=low;j<targets.Length&&targets[j]<=time+120000;j++)
                    histogram[(targets[j]-time+120050)/100]++;
            }
            var peaks=Enumerable.Range(1,histogram.Length-2).OrderByDescending(i=>histogram[i-1]+histogram[i]+histogram[i+1]);
            List<int> tried=[];
            foreach(var bin in peaks){
                if(tried.Any(x=>Math.Abs(bin-x)<8))continue;
                tried.Add(bin);
                int shift=bin*100-120000;
                for(int iteration=0;iteration<2;iteration++){
                    int j=0;
                    List<int> errors=[];int[] segment=new int[4];
                    for(int n=0;n<stamps.Length;n++){
                        int time=stamps[n]+shift;
                        while(j<reference.Length&&reference[j]<time-300)j++;
                        if(j==reference.Length)break;
                        if(reference[j]>time+300)continue;
                        if(j+1<reference.Length&&Math.Abs(reference[j+1]-time)<Math.Abs(reference[j]-time))j++;
                        errors.Add(reference[j++]-time);segment[n*4/input.Length]++;
                    }
                    if(errors.Count==0)break;
                    if(iteration==0){errors.Sort();shift+=errors[errors.Count/2];continue;}
                    var residual=errors.Select(x=>Math.Abs(x)).Order().ToArray();
                    double coverage=(double)errors.Count/Math.Max(stamps.Length,reference.Length);
                    double worst=4d*segment.Min()/input.Length;
                    int mad=residual[residual.Length/2],p90=residual[(residual.Length-1)*9/10];
                    candidates.Add(new(shift,scale,errors.Count,coverage,worst,mad,p90,coverage>=.58&&worst>=.48&&mad<=125&&p90<=255));
                }
                if(tried.Count==4)break;
            }
        }
        double Score(Match m){
            double raw=m.Coverage-.0008*m.MedianError;
            if(anchors.Length*4>=input.Length*3)return raw;
            int count=0;
            foreach(int t in anchors){
                int predicted=(int)Math.Round(t*m.Scale)+m.ShiftMs;
                int pos=Array.BinarySearch(reference,predicted-180);
                if(pos<0)pos=~pos;
                if(pos<reference.Length&&reference[pos]<=predicted+180)count++;
            }
            return .4*raw+.6*count/anchors.Length;
        }
        var best=candidates.OrderByDescending(Score).FirstOrDefault();
        if(best==null)return null;
        bool ambiguous=candidates.Any(other=>Math.Abs(other.ShiftMs-best.ShiftMs)>600&&other.Coverage>=best.Coverage-.08&&other.MedianError<=best.MedianError+30);
        return ambiguous||best.Scale==1&&best.Reliable&&!Consistent(input,anchors,reference,best.ShiftMs)
            ?best with{Reliable=false}:best;
    }
}
