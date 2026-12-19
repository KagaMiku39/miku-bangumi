using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;

static partial class Timing {
    // Never overwrite the source or export ambiguous matches. ASS animation and
    // karaoke times are relative to each event, so avoid changing their scale.
    static void Export(string input,string output,Match fit){
        string ext=Path.GetExtension(input).ToLowerInvariant();
        if(ext is not (".ass" or ".srt")||ext!=Path.GetExtension(output).ToLowerInvariant()||!fit.Reliable)
            throw new InvalidDataException("请使用相同的 ASS 或 SRT 格式。");
        if(ext==".ass"&&fit.Scale!=1)throw new InvalidDataException("ASS 需变速，暂不导出，以免破坏特效。");
        var raw=File.ReadAllBytes(input);
        string text=new UTF8Encoding(false,true).GetString(raw);
        string Stamp(int ms){
            if(ms<0||ms>=360000000||ext==".ass"&&ms>=36000000)throw new InvalidDataException("时间超出可写范围。");
            var t=TimeSpan.FromMilliseconds(ms);
            return t.ToString(ext==".ass"?@"h\:mm\:ss\.ff":@"hh\:mm\:ss\,fff",CultureInfo.InvariantCulture);
        }
        int Adjust(Group t)=>(int)Math.Round(Time(t.Value)*fit.Scale)+fit.ShiftMs;
        int count=0;
        var pattern=ext==".ass"?Ass:Srt;
        string edited=pattern.Replace(text,m=>{
            var start=m.Groups["s"];var end=m.Groups["e"];
            int a=Adjust(start),b=Adjust(end);
            if(b<=a)throw new InvalidDataException("时间区间无效。");
            count++;
            return m.Value[..(start.Index-m.Index)]+Stamp(a)+(ext==".ass"?",":" --> ")+Stamp(b)+m.Value[(end.Index+end.Length-m.Index)..];
        });
        if(count==0||count!=(ext==".ass"?Regex.Matches(text,@"(?im)^Dialogue:").Count:Regex.Matches(text,@"(?m)^\d\d:\d\d:\d\d.*-->").Count))
            throw new InvalidDataException("检测到未识别的时间行。");
        using var stream=new FileStream(output,FileMode.CreateNew,FileAccess.Write);
        stream.Write(Encoding.UTF8.GetBytes(edited));
    }
    public static int Main(string[] args){
        if(args.Length is not (2 or 3)){
            Console.WriteLine("SubtitleTiming <待校准字幕> <已对齐的参考字幕> [另存为新文件]");return 1;
        }
        try{
            var a=Read(args[0]);var b=Read(args[1]);var result=Compare(a,b);
            if(result is not {Reliable:true}){
                Console.WriteLine("匹配不足或中途时间轴发生变化，未写入文件。");return 2;
            }
            Console.WriteLine($"偏移 {result.ShiftMs} ms，时间倍率 {result.Scale:F7}，匹配 {result.Matches} 行，覆盖率 {result.Coverage:P1}，中位残差 {result.MedianError} ms");
            if(args.Length==3){Export(args[0],args[2],result);Console.WriteLine("已另存副本。");}
            return 0;
        }catch(Exception ex)when(ex is FormatException or IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or OverflowException){
            Console.Error.WriteLine(ex.Message);return 1;
        }
    }
}
