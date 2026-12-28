using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;

static partial class Timing {
    // Never overwrite the source or export ambiguous matches. ASS animation and
    // karaoke times are relative to each event, so avoid changing their scale.
    static byte[] Render(string input,string output,int shiftMs,double scale){
        string ext=Path.GetExtension(input).ToLowerInvariant();
        if(ext is not (".ass" or ".srt")||ext!=Path.GetExtension(output).ToLowerInvariant())
            throw new InvalidDataException("请使用相同的 ASS 或 SRT 格式。");
        if(ext==".ass"&&scale!=1)throw new InvalidDataException("ASS 需变速，暂不导出，以免破坏特效。");
        var raw=File.ReadAllBytes(input);
        if(ext==".ass")return Shift(raw,shiftMs);
        string text=new UTF8Encoding(false,true).GetString(raw);
        string Stamp(int ms){
            if(ms<0||ms>=86400000)throw new InvalidDataException("时间超出可写范围。");
            return TimeSpan.FromMilliseconds(ms).ToString(@"hh\:mm\:ss\,fff",CultureInfo.InvariantCulture);
        }
        int Adjust(Group t)=>checked((int)Math.Round(Time(t.Value)*scale)+shiftMs);
        int count=0;
        string edited=Srt.Replace(text,m=>{
            var start=m.Groups["s"];var end=m.Groups["e"];
            int a=Adjust(start),b=Adjust(end);
            if(b<=a)throw new InvalidDataException("时间区间无效。");
            count++;
            return Stamp(a)+" --> "+Stamp(b);
        });
        if(count==0||count!=Regex.Matches(text,@"(?m)^[ \t]*\d+:[^\r\n]*-->").Count)
            throw new InvalidDataException("检测到未识别的时间行。");
        return Encoding.UTF8.GetBytes(edited);
    }
    static void Export(string output,byte[] data){
        string dest=Path.GetFullPath(output);
        string temp=Path.Combine(Path.GetDirectoryName(dest)!,".timing-"+Guid.NewGuid().ToString("N")+".tmp");
        bool created=false;
        try{
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;
                stream.Write(data);
            }
            File.Move(temp,dest,false);
            created=false;
        }finally{if(created)File.Delete(temp);}
    }
    static int Manual(string[] args){
        string input=args[2],output=args[3];
        if(!int.TryParse(args[1],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out int ms)||
           ms==0||ms is <= -86400000 or >=86400000)
            throw new ArgumentException("请输入非零偏移毫秒数，绝对值须小于一天。");
        if(Path.GetExtension(input).Equals(".ass",StringComparison.OrdinalIgnoreCase)&&ms%10!=0)
            throw new ArgumentException("ASS 偏移量须为 10 毫秒的整数倍。");
        if(Path.GetFullPath(input).Equals(Path.GetFullPath(output),StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请为副本选择不同的文件名。");
        var data=Render(input,output,ms,1);
        if(args[0]=="--undo"){
            // Only retire a byte-identical copy. Keep it recoverable outside the subtitle extensions.
            var info=new FileInfo(output);
            if(!info.Exists||info.Attributes.HasFlag(FileAttributes.ReparsePoint)||info.Length!=data.Length||
               !File.ReadAllBytes(output).AsSpan().SequenceEqual(data))
                throw new IOException("副本与指定原件、偏移量不符或已编辑，未撤销。");
            File.Move(output,output+".disabled",false);
            Console.WriteLine("已停用副本，保留为 "+output+".disabled");
        }else{
            Export(output,data);
            Console.WriteLine($"已另存手调副本，偏移 {ms} ms。撤销时将 --shift 换成 --undo，其他参数保持不变。");
        }
        return 0;
    }
    public static int Main(string[] args){
        try{
            bool manual=args.Length>0&&args[0] is "--shift" or "--undo";
            if(manual&&args.Length==4)return Manual(args);
            if(manual||args.Length is not (2 or 3)){
                Console.WriteLine("SubtitleTiming <待校准字幕> <已对齐的参考字幕> [另存为新文件]");
                Console.WriteLine("SubtitleTiming --shift|--undo <毫秒，正为延后，负为提前> <原字幕> <副本>");
                return 1;
            }
            var a=Read(args[0]);var b=Read(args[1]);var result=Compare(a,b);
            if(result is not {Reliable:true}){
                Console.WriteLine("匹配不足或中途时间轴发生变化，未写入文件。仅在确认固定偏移时使用 --shift 手调。");return 2;
            }
            Console.WriteLine($"偏移 {result.ShiftMs} ms，时间倍率 {result.Scale:F7}，匹配 {result.Matches} 行，覆盖率 {result.Coverage:P1}，中位残差 {result.MedianError} ms");
            if(args.Length==3){Export(args[2],Render(args[0],args[2],result.ShiftMs,result.Scale));Console.WriteLine("已另存副本。");}
            return 0;
        }catch(Exception ex)when(ex is FormatException or IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or OverflowException){
            Console.Error.WriteLine(ex.Message);return 1;
        }
    }
}
