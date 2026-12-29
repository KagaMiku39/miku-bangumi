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
    internal static void ManualCopy(string input,string output,int ms,bool undo,bool keepBackups=false){
        if(ms==0||ms is <= -86400000 or >=86400000)
            throw new ArgumentException("请输入非零偏移毫秒数，绝对值须小于一天。");
        if(Path.GetExtension(input).Equals(".ass",StringComparison.OrdinalIgnoreCase)&&ms%10!=0)
            throw new ArgumentException("ASS 偏移量须为 10 毫秒的整数倍。");
        if(Path.GetFullPath(input).Equals(Path.GetFullPath(output),StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请为副本选择不同的文件名。");
        var data=Render(input,output,ms,1);
        if(undo){
            // Only retire a byte-identical copy. Keep it recoverable outside the subtitle extensions.
            var info=new FileInfo(output);
            if(!info.Exists||info.Attributes.HasFlag(FileAttributes.ReparsePoint)||info.Length!=data.Length||
               !File.ReadAllBytes(output).AsSpan().SequenceEqual(data))
                throw new IOException("副本与指定原件、偏移量不符或已编辑，未撤销。");
            string backup=output+".disabled";
            if(keepBackups&&File.Exists(backup))backup=output+"."+Guid.NewGuid().ToString("N")+".disabled";
            File.Move(output,backup,false);
        }else Export(output,data);
    }
}
