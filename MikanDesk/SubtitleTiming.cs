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
            if(Time(b.Value)<=Time(a.Value))throw new InvalidDataException();
            count++;
            return m.Value[..(a.Index-m.Index)]+Stamp(a)+","+Stamp(b)+m.Value[(b.Index+b.Length-m.Index)..];
        });
        if(count==0||count!=Regex.Matches(text,@"(?im)^Dialogue:").Count)throw new InvalidDataException();
        return Encoding.UTF8.GetBytes(result);
    }
    internal static Match? Compare(int[] input,int[] reference){
        if(input.Length<60||reference.Length<60||input[^1]-input[0]<120000)return null;
        List<Match> candidates=[];
        foreach(double scale in new[]{1d,1001d/1000,1000d/1001,25d/24,24d/25,25*1001d/24000,24000d/(25*1001)}){
            var stamps=input.Select(x=>(int)Math.Round(x*scale)).ToArray();
            var histogram=new int[2401];
            int low=0;
            foreach(int time in stamps){
                while(low<reference.Length&&reference[low]<time-120000)low++;
                for(int j=low;j<reference.Length&&reference[j]<=time+120000;j++)
                    histogram[(reference[j]-time+120050)/100]++;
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
        var best=candidates.OrderByDescending(x=>x.Coverage-.0008*x.MedianError).FirstOrDefault();
        if(best==null)return null;
        bool ambiguous=candidates.Any(other=>Math.Abs(other.ShiftMs-best.ShiftMs)>600&&other.Coverage>=best.Coverage-.08&&other.MedianError<=best.MedianError+30);
        return ambiguous?best with{Reliable=false}:best;
    }
}
