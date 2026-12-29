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
                    var edit=dialog.Controls.OfType<TextBox>().Single();
                    var buttons=dialog.Controls.OfType<SoftButton>();
                    var save=buttons.Single(b=>b.Text=="另存副本");
                    var undo=buttons.Single(b=>b.Text=="撤销副本");
                    Check(!save.Enabled&&!undo.Enabled,"no implicit offset");
                    edit.Text=dark?"0":"-501";
                    Check(!save.Enabled&&!undo.Enabled,"zero or sub-centisecond ASS offset refused");
                    edit.Text=dark?"+501":"-500";
                    string output=Path.ChangeExtension(path,".miku."+edit.Text+"ms"+ext);
                    Check(save.Enabled&&!undo.Enabled,"valid offset without copy enables only save");
                    Check(buttons.All(b=>dialog.ClientRectangle.Contains(b.Bounds)&&
                        !buttons.Any(x=>x!=b&&x.Bounds.IntersectsWith(b.Bounds))),"subtitle controls fit");
                    using var shot=new Bitmap(dialog.Width,dialog.Height);
                    dialog.DrawToBitmap(shot,dialog.ClientRectangle);
                    shot.Save(dark?"timing-dark.png":"timing-light.png",System.Drawing.Imaging.ImageFormat.Png);
                    Console.WriteLine($"Timing dpi {dialog.DeviceDpi}");
                    save.PerformClick();
                    var copy=File.ReadAllText(output);
                    Check(copy.Contains(dark?"00:00:02,501":"0:00:01.50")&&!save.Enabled&&undo.Enabled,"signed timing copy");
                    Check(dialog.Controls.OfType<Label>().Any(l=>l.Text.StartsWith("已有副本")),"saved name is no longer a preview");
                    string offset=edit.Text;
                    edit.Text="";edit.Text=offset;
                    Check(!save.Enabled&&undo.Enabled,"existing copy reselected by original and offset");
                    File.AppendAllText(output,"changed");
                    undo.PerformClick();
                    Check(File.ReadAllText(output)==copy+"changed","edited copy survives undo");
                    File.WriteAllText(output,copy);
                    undo.PerformClick();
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
