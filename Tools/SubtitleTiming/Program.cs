using System.Globalization;

static partial class Timing {
    static int Manual(string[] args){
        string input=args[2],output=args[3];
        if(!int.TryParse(args[1],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out int ms))
            throw new ArgumentException("请输入非零偏移毫秒数，绝对值须小于一天。");
        ManualCopy(input,output,ms,args[0]=="--undo");
        if(args[0]=="--undo"){
            Console.WriteLine("已停用副本，保留为 "+output+".disabled");
        }else{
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
