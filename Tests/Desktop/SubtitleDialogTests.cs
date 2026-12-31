partial class Desk {
    static void CheckTimingEntry(Form owner){
        var start=owner.Controls.OfType<SoftButton>().Single(b=>b.Text=="字幕调时");
        DesktopTests.Check(start.Enabled&&owner.ClientRectangle.Contains(start.Bounds)&&
            !owner.Controls.OfType<SoftButton>().Any(b=>b!=start&&b.Bounds.IntersectsWith(start.Bounds)),
            owner.Text+" timing action fits");
        owner.BeginInvoke((Action)(()=>{
            var sheet=owner.OwnedForms.Single(d=>d.Text=="字幕调时");
            DesktopTests.Check(sheet.Controls.OfType<SoftButton>().Single(b=>b.Text=="选择字幕").Enabled&&
                sheet.Controls.OfType<SoftButton>().Where(b=>b.Text is "撤销副本" or "另存副本").All(b=>!b.Enabled),
                owner.Text+" timing action starts without a file");
            sheet.Close();
        }));
        start.PerformClick();
        DesktopTests.Check(owner.Visible,owner.Text+" remains open");
    }

    internal void CheckSubtitleDialog(){
        static void Check(bool ok,string name)=>DesktopTests.Check(ok,name);
        foreach(bool dark in new[]{false,true}){
            SetTheme(dark);
            string ext=dark?".srt":".ass";
            string sample=dark?"1\n00:00:02,000 --> 00:00:03,500\n示例\n":
                "[Script Info]\n[Events]\nDialogue: 0,0:00:02.00,0:00:03.50,Default,,0,0,0,,示例";
            string path=Path.GetFullPath("星空列车 第 03 集.chs"+ext);
            File.WriteAllText(path,sample);
            using var dialog=SubtitleDialog(path);
            dialog.Opacity=0;
            dialog.Shown+=(_,_)=>{
                try{
                    Check(!dialog.Controls.OfType<TextBox>().Any(),"offset uses rounded field");
                    var wrapper=dialog.Controls.OfType<CollectionField>().Single();
                    var edit=wrapper.Edit;
                    Check(edit.AccessibleName=="偏移毫秒"&&edit.PlaceholderText=="例：-500"&&edit.MaxLength==10&&edit.BorderStyle==BorderStyle.None,"offset editor contract");
                    var buttons=dialog.Controls.OfType<SoftButton>();
                    var save=buttons.Single(b=>b.Text=="另存副本");
                    var undo=buttons.Single(b=>b.Text=="撤销副本");
                    var choose=buttons.Single(b=>b.Text=="选择字幕");
                    var close=buttons.Single(b=>b.Text=="关闭");
                    var labels=dialog.Controls.OfType<Label>().ToArray();
                    var source=labels.Single(l=>l.AccessibleDescription==path);
                    var controls=dialog.Controls.Cast<Control>().Where(c=>c.Visible).ToArray();
                    int U(int v)=>dialog.LogicalToDeviceUnits(v);
                    void Capture(string state){
                        using var image=new Bitmap(dialog.Width,dialog.Height);
                        dialog.DrawToBitmap(image,dialog.ClientRectangle);
                        image.Save($"timing-{state}-{(dark?"dark":"light")}.png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                    void CheckStatus(Color color){
                        var label=labels.Single(l=>l.Text==edit.AccessibleDescription);
                        Check(label.ForeColor==(SystemInformation.HighContrast?ink:color)&&label.GetPreferredSize(Size.Empty).Width<=label.Width,"status fits "+label.Text);
                    }
                    Check(Math.Abs(dialog.ClientSize.Width-U(536))<=1&&Math.Abs(dialog.ClientSize.Height-U(354))<=1,"compact timing dialog");
                    foreach(var c in controls)Console.WriteLine($"{c.GetType().Name} {c.Text} {c.Bounds} {c.GetPreferredSize(Size.Empty)}");
                    Check(controls.All(a=>dialog.ClientRectangle.Contains(a.Bounds)&&!controls.Any(b=>b!=a&&a.Bounds.IntersectsWith(b.Bounds))),"dialog controls do not overlap");
                    foreach(var label in labels.Where(l=>l!=source&&l.Text.Length>0)){
                        var size=label.GetPreferredSize(Size.Empty);
                        Check(size.Width<=label.Width&&size.Height<=label.Height,$"label {label.Text} {size} fits {label.Size}");
                    }
                    Check(source.AutoEllipsis&&wrapper.ClientRectangle.Contains(edit.Bounds)&&
                        new[]{"整体提前或延后","原件保持不变",".disabled","4 MiB","目录链接"}.All(t=>labels.Any(l=>l.Text.Contains(t))),"file and safety guidance");
                    Check(choose.TabIndex==0&&wrapper.TabIndex==1&&undo.TabIndex==2&&close.TabIndex==3&&save.TabIndex==4,"timing tab order");
                    Check(dialog.ActiveControl==choose&&dialog.SelectNextControl(choose,true,true,true,true)&&edit.Focused,"choose then offset");
                    Check(!save.Enabled&&!undo.Enabled,"no implicit offset");
                    edit.Text=dark?"0":"-501";
                    Check(!save.Enabled&&!undo.Enabled,"zero or sub-centisecond ASS offset refused");
                    Check(wrapper.HasError,"invalid offset error border");
                    CheckStatus(dark?Color.Salmon:DangerB);
                    Capture("invalid");
                    edit.Clear();
                    Check(!wrapper.HasError&&!save.Enabled&&!undo.Enabled,"clearing offset clears error");
                    edit.Text="-86400000";
                    Check(wrapper.HasError&&!save.Enabled&&!undo.Enabled,"full day rejected");
                    edit.Text=dark?"+501":"-500";
                    Check(!wrapper.HasError&&dialog.SelectNextControl(edit,true,true,true,true)&&close.Focused&&
                        dialog.SelectNextControl(close,true,true,true,true)&&save.Focused,"disabled undo skipped");
                    edit.Focus();
                    string output=Path.ChangeExtension(path,".miku."+edit.Text+"ms"+ext);
                    Check(save.Enabled&&!undo.Enabled,"valid offset without copy enables only save");
                    Check(buttons.All(b=>dialog.ClientRectangle.Contains(b.Bounds)&&
                        !buttons.Any(x=>x!=b&&x.Bounds.IntersectsWith(b.Bounds))),"subtitle controls fit");
                    using var shot=new Bitmap(dialog.Width,dialog.Height);
                    dialog.DrawToBitmap(shot,dialog.ClientRectangle);
                    shot.Save(dark?"timing-dark.png":"timing-light.png",System.Drawing.Imaging.ImageFormat.Png);
                    Console.WriteLine($"Timing dpi {dialog.DeviceDpi}");
                    save.PerformClick();
                    CheckStatus(accent);
                    Check(labels.Any(l=>l.AccessibleDescription==output),"accessible output path");
                    Capture("copy");
                    var copy=File.ReadAllText(output);
                    Check(copy.Contains(dark?"00:00:02,501":"0:00:01.50")&&!save.Enabled&&undo.Enabled,"signed timing copy");
                    Check(dialog.Controls.OfType<Label>().Any(l=>l.Text.StartsWith("已有副本")),"saved name is no longer a preview");
                    string offset=edit.Text;
                    edit.Text="";edit.Text=offset;
                    Check(!save.Enabled&&undo.Enabled,"existing copy reselected by original and offset");
                    CheckStatus(ink);
                    Check(dialog.SelectNextControl(edit,true,true,true,true)&&undo.Focused,"existing copy reachable by keyboard");
                    File.AppendAllText(output,"changed");
                    undo.PerformClick();
                    CheckStatus(dark?Color.Salmon:DangerB);
                    Check(File.ReadAllText(output)==copy+"changed","edited copy survives undo");
                    File.WriteAllText(output,copy);
                    undo.PerformClick();
                    CheckStatus(accent);
                    Check(!File.Exists(output)&&File.ReadAllText(output+".disabled")==copy,"undo retains backup");
                    save.PerformClick();
                    undo.PerformClick();
                    Check(!File.Exists(output)&&Directory.GetFiles(Path.GetDirectoryName(output)!,Path.GetFileName(output)+"*.disabled").Length==2,
                        "repeat undo retains both backups");
                    Check(File.ReadAllText(path)==sample,"manual timing preserves original");
                }finally{dialog.Close();}
            };
            dialog.ShowDialog();
        }
    }
}
