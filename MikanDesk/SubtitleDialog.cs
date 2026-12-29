using System.Globalization;

partial class Desk {
    static void SubtitleButton(Form owner,int x,int y){
        Command(owner,"字幕调时",x,y,118,()=>{
            using var f=SubtitleDialog();
            f.ShowDialog(owner);
        });
    }

    static Form SubtitleDialog(string input=""){
        var f=Dialog("字幕调时",536,306);
        Say(f,"仅适用于固定偏移。片头不同或越播越偏时，请换用同版字幕。",22,9,492,28);
        var source=Say(f,"",22,45,354,36,true);
        Say(f,"偏移（毫秒）",22,97,98,32);
        var field=Put(f,new TextBox{AccessibleName="偏移毫秒",PlaceholderText="例：-500",MaxLength=10,BorderStyle=BorderStyle.FixedSingle},124,100,118,32);
        Say(f,"负数提前，正数延后",260,97,254,32);
        var target=Say(f,"",22,141,492,30);
        var message=Say(f,"",22,176,492,62);
        message.ForeColor=ink;
        int shift=0;
        string output="";
        SoftButton undo=null!,save=null!;
        undo=Command(f,"撤销副本",22,250,112,()=>Apply(true));
        Command(f,"关闭",272,250,100,f.Close).TabIndex=4;
        save=Command(f,"另存副本",388,250,126,()=>Apply(false),true);
        Command(f,"选择字幕",388,45,126,()=>{
            using var picker=new OpenFileDialog{
                Title="选择原字幕",Filter="UTF-8 字幕 (*.ass, *.srt)|*.ass;*.srt",
                CheckFileExists=true,RestoreDirectory=true
            };
            if(picker.ShowDialog(f)==DialogResult.OK){input=picker.FileName;Preview();}
        }).TabIndex=0;
        field.TabIndex=1;save.TabIndex=2;undo.TabIndex=3;
        void Preview(){
            source.Text=input==""?"请选择 UTF-8 的 ASS 或 SRT 字幕":Path.GetFileName(input);
            source.AccessibleDescription=input;
            target.Text="副本将保存在原字幕目录，原件保持不变。";
            save.Enabled=undo.Enabled=false;
            if(!int.TryParse(field.Text.Trim(),NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out shift)||
                shift==0||shift is <= -86400000 or >=86400000){
                message.Text=field.Text.Length==0?"例如字幕慢了半秒，输入 -500。":"请输入非零整数，偏移量须小于一天。";
                return;
            }
            string ext=Path.GetExtension(input);
            if(ext.Equals(".ass",StringComparison.OrdinalIgnoreCase)&&shift%10!=0){
                message.Text="ASS 的时间精度为 10 毫秒，请输入 10 的整数倍。";return;
            }
            if(input==""){message.Text="请先选择原字幕。";return;}
            if(ext.ToLowerInvariant() is not (".ass" or ".srt")){
                message.Text="请选择 ASS 或 SRT 字幕。";return;
            }
            output=Path.ChangeExtension(input,".miku."+shift.ToString("+0;-0",CultureInfo.InvariantCulture)+"ms"+ext);
            undo.Enabled=File.Exists(output);
            target.Text=(undo.Enabled?"已有副本":"将另存到同目录")+"  ·  "+Path.GetFileName(output);
            save.Enabled=!undo.Enabled;
            message.Text=undo.Enabled?"已有同名副本。撤销仅停用未编辑的副本，并保留 .disabled 备份。":
                "另存后，请在播放器中加载副本。\n撤销时，选择同一原件并输入相同偏移量。";
        }
        void Apply(bool retire){
            try{
                var file=new FileInfo(input);
                if(!file.Exists||file.Length>4<<20||file.Attributes.HasFlag(FileAttributes.ReparsePoint)){
                    message.Text="请选择不超过 4 MiB 的普通字幕文件。";return;
                }
                for(var dir=file.Directory;dir!=null;dir=dir.Parent)
                    if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint)){
                        message.Text="请从实际目录选择字幕，不能通过目录链接保存。";return;
                    }
                Timing.ManualCopy(input,output,shift,retire,keepBackups:true);
                Preview();
                message.Text=retire?"已撤销副本，原目录中保留 .disabled 备份。":"已另存，请在播放器中加载上方副本。需要还原时点「撤销副本」。";
            }catch(IOException){
                Preview();
                message.Text=retire?"无法撤销，请核对原件和偏移量。已编辑的副本会保留。":"无法另存，请检查同名副本或文件占用情况。";
            }catch(UnauthorizedAccessException){
                message.Text="没有读写权限，请检查字幕所在目录。";
            }catch(Exception ex)when(ex is InvalidDataException or ArgumentException or FormatException or OverflowException){
                message.Text="请检查 UTF-8 字幕格式和偏移量，调整后的时间不能越界。";
            }
        }
        field.TextChanged+=(_,_)=>Preview();
        Preview();
        ScaleDialog(f);
        return f;
    }
}
