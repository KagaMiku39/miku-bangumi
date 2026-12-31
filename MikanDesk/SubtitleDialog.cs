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
        Say(f,"只适合整体提前或延后。片头不同或越播越偏，请换同版字幕。",24,8,488,22);
        var source=Say(f,"",24,34,350,36,true);
        Say(f,"偏移（毫秒）",24,82,104,36,true);
        var field=Put(f,new CollectionField("偏移毫秒","例：-500",10),132,78,220,44);
        var edit=field.Edit;
        var message=Say(f,"",24,126,488,22);
        var target=Say(f,"",24,150,488,22);
        Say(f,"另存后请在播放器中手动加载副本，原件保持不变。",24,174,488,20).ForeColor=ink;
        Say(f,"撤销只停用未改动的副本，并保留 .disabled 备份。",24,196,488,20).ForeColor=ink;
        Say(f,"字幕须为 UTF-8，不超过 4 MiB，不支持目录链接。",24,218,488,20).ForeColor=ink;
        void Status(string text,Color color){
            message.Text=text;
            message.ForeColor=SystemInformation.HighContrast?ink:color;
            edit.AccessibleDescription=text;
        }
        void Error(string text)=>Status(text,Night?Color.Salmon:DangerB);
        int shift=0;
        string output="";
        SoftButton undo=null!,save=null!;
        undo=Command(f,"撤销副本",24,246,112,()=>Apply(true));
        Command(f,"关闭",270,246,100,f.Close).TabIndex=3;
        save=Command(f,"另存副本",386,246,126,()=>Apply(false),true);
        Command(f,"选择字幕",386,34,126,()=>{
            using var picker=new OpenFileDialog{
                Title="选择原字幕",Filter="UTF-8 字幕 (*.ass, *.srt)|*.ass;*.srt",
                CheckFileExists=true,RestoreDirectory=true
            };
            if(picker.ShowDialog(f)==DialogResult.OK){input=picker.FileName;Preview();}
        }).TabIndex=0;
        field.TabIndex=1;undo.TabIndex=2;save.TabIndex=4;
        void Preview(){
            source.Text=input==""?"请选择 UTF-8 的 ASS 或 SRT 字幕":Path.GetFileName(input);
            source.AccessibleDescription=input;
            target.Text=target.AccessibleDescription="";
            save.Enabled=undo.Enabled=false;
            field.ClearError();
            if(input==""){Status("请先选择 UTF-8 的 ASS 或 SRT 字幕。",muted);return;}
            string ext=Path.GetExtension(input);
            if(ext.ToLowerInvariant() is not (".ass" or ".srt")){
                Error("请选择 ASS 或 SRT 字幕。");return;
            }
            const string guide="负数提前，正数延后。ASS 须为 10 毫秒的整数倍。";
            if(edit.TextLength==0){Status(guide,muted);return;}
            if(!int.TryParse(edit.Text.Trim(),NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out shift)||
                shift==0||shift is <= -86400000 or >=86400000){
                Error("偏移须为非零整数，绝对值小于一天。");field.Error();return;
            }
            if(ext.Equals(".ass",StringComparison.OrdinalIgnoreCase)&&shift%10!=0){
                Error("ASS 时间精度为 10 毫秒，请输入 10 的整数倍。");field.Error();return;
            }
            output=Path.ChangeExtension(input,".miku."+shift.ToString("+0;-0",CultureInfo.InvariantCulture)+"ms"+ext);
            undo.Enabled=File.Exists(output);
            target.Text=(undo.Enabled?"已有副本":"将另存到原目录")+"  ·  "+Path.GetFileName(output);
            target.AccessibleDescription=output;
            save.Enabled=!undo.Enabled;
            if(undo.Enabled)Status("已有同名副本，可点「撤销副本」停用。",ink);
            else Status(guide,muted);
        }
        void Apply(bool retire){
            try{
                var file=new FileInfo(input);
                if(!file.Exists||file.Length>4<<20||file.Attributes.HasFlag(FileAttributes.ReparsePoint)){
                    Error("请选择不超过 4 MiB 的普通字幕文件。");return;
                }
                for(var dir=file.Directory;dir!=null;dir=dir.Parent)
                    if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint)){
                        Error("请从实际目录选择字幕，不能通过目录链接保存。");return;
                    }
                Timing.ManualCopy(input,output,shift,retire,keepBackups:true);
                Preview();
                Status(retire?"已撤销副本，原目录保留 .disabled 备份，原件未改动。":"已另存副本，请在播放器中手动加载。",accent);
            }catch(IOException){
                Preview();
                Error(retire?"无法撤销，请核对原件和偏移量。已编辑的副本会保留。":"无法另存，请检查同名副本或文件占用情况。");
            }catch(UnauthorizedAccessException){
                Error("没有读写权限，请检查字幕所在目录。");
            }catch(Exception ex)when(ex is InvalidDataException or ArgumentException or FormatException or OverflowException){
                Error("请检查 UTF-8 字幕格式和偏移量，调整后的时间不能越界。");
            }
        }
        edit.TextChanged+=(_,_)=>Preview();
        Preview();
        ScaleDialog(f);
        return f;
    }
}
