using System.Globalization;

partial class Desk {
    static void SubtitleButton(Form owner,int x,int y){
        var entry=Command(owner,"字幕调时",x,y,118,()=>{
            using var f=SubtitleDialog();
            f.ShowDialog(owner);
        });
        entry.Quiet=true;
        entry.ForeColor=muted;
    }

    static Form SubtitleDialog(string input="",bool? highContrast=null){
        bool contrast=highContrast??SystemInformation.HighContrast;
        var f=Dialog("字幕调时",448,198);
        var source=Say(f,"",24,8,272,36,true);
        Say(f,"偏移（毫秒）",24,58,104,36,true);
        var field=Put(f,new CollectionField("偏移毫秒","例：-500",10),132,54,292,44);
        var edit=field.Edit;
        var message=Say(f,"",24,102,400,24);
        void Status(string text,Color color){
            message.Text=text;
            message.ForeColor=contrast?ink:color;
            edit.AccessibleDescription=text;
        }
        void Error(string text)=>Status(text,Night?Color.Salmon:DangerB);
        int shift=0;
        string output="";
        SoftButton undo=null!,save=null!;
        undo=Command(f,"撤销副本",24,140,116,()=>Apply(true));
        Command(f,"关闭",192,140,100,f.Close).TabIndex=3;
        save=Command(f,"另存副本",308,140,116,()=>Apply(false),true);
        Command(f,"选择字幕",308,8,116,()=>{
            using var picker=new OpenFileDialog{
                Title="选择原字幕",Filter="UTF-8 字幕 (*.ass, *.srt)|*.ass;*.srt",
                CheckFileExists=true,RestoreDirectory=true
            };
            if(picker.ShowDialog(f)==DialogResult.OK){input=picker.FileName;Preview();}
        }).TabIndex=0;
        field.TabIndex=1;undo.TabIndex=2;save.TabIndex=4;
        void Preview(){
            source.Text=input==""?"未选择字幕":Path.GetFileName(input);
            source.AccessibleDescription=input;
            save.Visible=true;
            undo.Visible=false;
            save.AccessibleDescription=undo.AccessibleDescription="";
            save.Enabled=undo.Enabled=false;
            field.ClearError();
            const string guide="例：-500 提前半秒，+500 延后半秒。";
            if(input==""){Status(edit.TextLength==0?guide:"请先选择字幕。",muted);return;}
            string ext=Path.GetExtension(input);
            if(ext.ToLowerInvariant() is not (".ass" or ".srt")){
                Error("请选择 ASS 或 SRT 字幕。");return;
            }
            bool ass=ext.Equals(".ass",StringComparison.OrdinalIgnoreCase);
            if(edit.TextLength==0){Status(guide,muted);return;}
            if(!int.TryParse(edit.Text.Trim(),NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out shift)||
                shift==0||shift is <= -86400000 or >=86400000){
                Error("偏移须为非零整数，绝对值小于一天。");field.Error();return;
            }
            if(ass&&shift%10!=0){
                Error("ASS 偏移须为 10 毫秒的整数倍。");field.Error();return;
            }
            output=Path.ChangeExtension(input,".miku."+shift.ToString("+0;-0",CultureInfo.InvariantCulture)+"ms"+ext);
            undo.Enabled=File.Exists(output);
            save.AccessibleDescription=undo.AccessibleDescription=output;
            undo.Visible=undo.Enabled;
            save.Visible=!undo.Enabled;
            save.Enabled=!undo.Enabled;
            if(undo.Enabled)Status("已有副本，撤销会保留备份。",ink);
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
                edit.Focus();
                Status(retire?"已撤销，保留 .disabled 备份。":"已有副本，请在播放器中手动加载。",accent);
            }catch(IOException){
                Preview();
                Error(retire?"无法撤销，已编辑的副本会保留。":"无法另存，请检查同名副本或文件占用情况。");
            }catch(UnauthorizedAccessException){
                Error("没有读写权限，请检查字幕所在目录。");
            }catch(Exception ex)when(ex is InvalidDataException or ArgumentException or FormatException or OverflowException){
                Error("请检查 UTF-8 格式和时间范围。");
            }
        }
        edit.TextChanged+=(_,_)=>Preview();
        Preview();
        ScaleDialog(f);
        if(contrast){
            foreach(var label in f.Controls.OfType<Label>())label.ForeColor=ink;
        }
        return f;
    }
}
