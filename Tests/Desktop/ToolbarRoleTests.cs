using System.Drawing.Imaging;
using System.Reflection;
using System.Security.Cryptography;

partial class Desk {
    // Toolbar roles: one filled primary per page, one rose danger action, soft
    // secondary actions and quiet ghosts that only paint a fill while hovered.
    internal void ExerciseToolbarRoles(){
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        const TextFormatFlags measure=TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|
            TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.PreserveGraphicsClipping;
        void Raise(Control c,string name,params object?[] args)=>c.GetType().GetMethod(name,flags)!.Invoke(c,args);
        byte[] Frame(Control c){
            using var bmp=new Bitmap(c.Width,c.Height,PixelFormat.Format32bppRgb);
            c.DrawToBitmap(bmp,c.ClientRectangle);
            using var stream=new MemoryStream();bmp.Save(stream,ImageFormat.Png);return SHA256.HashData(stream.ToArray());
        }
        int Count(Control c,Color target){
            using var bmp=new Bitmap(c.Width,c.Height,PixelFormat.Format32bppRgb);
            c.DrawToBitmap(bmp,c.ClientRectangle);
            int hits=0;
            for(int y=0;y<bmp.Height;y++)for(int x=0;x<bmp.Width;x++){
                var p=bmp.GetPixel(x,y);
                if(Math.Abs(p.R-target.R)+Math.Abs(p.G-target.G)+Math.Abs(p.B-target.B)<60)hits++;
            }
            return hits;
        }
        // The same measurement SoftButton.OnPaint uses before it draws a glyph.
        bool Fits(SoftButton b,string text){
            using var probe=new Bitmap(1,1);
            using var g=Graphics.FromImage(probe);
            return TextRenderer.MeasureText(g,text,b.Font,Size.Empty,measure).Width+b.LogicalToDeviceUnits(26)<b.Width;
        }
        DesktopTests.Check(jobActions.Count(b=>b.BackColor==aqua&&b.ForeColor==Color.White)==1&&
            shelfActions.Count(b=>b.BackColor==aqua&&b.ForeColor==Color.White)==1,
            "each page keeps exactly one filled primary action");
        DesktopTests.Check(jobActions.Count(b=>b.BackColor==rose&&b.ForeColor==pink)==1&&
            shelfActions.Count(b=>b.BackColor==rose&&b.ForeColor==pink)==1,
            "each page keeps exactly one rose danger action");
        DesktopTests.Check(jobActions.Where(b=>b.Quiet).Select(b=>b.Symbol).OrderBy(s=>s,StringComparer.Ordinal)
                .SequenceEqual(new[]{"\uE713","\uE8B3","\uED25"})&&
            shelfActions.Where(b=>b.Quiet).Select(b=>b.Symbol).SequenceEqual(new[]{"\uED25"}),
            "only the folder, select-all and settings actions stay quiet");
        // dayBox is a picker that carries its caption instead of a glyph.
        var shelfButtons=shelfActions.Where(b=>b!=dayBox).ToArray();
        DesktopTests.Check(jobActions.All(b=>b.Symbol.Length>0)&&shelfButtons.All(b=>b.Symbol.Length>0),
            "every toolbar action carries its own glyph");
        DesktopTests.Check(Fits(selectJobs,"全选")&&Fits(selectJobs,"取消全选")&&
            Fits(jobActions[0],"删除所选")&&Fits(jobActions[0],"清空列表")&&
            jobActions.All(b=>Fits(b,b.Text))&&shelfButtons.All(b=>Fits(b,b.Text)),
            "every toolbar glyph fits its button in both text states");
        using var host=new Panel{Size=new Size(LogicalToDeviceUnits(260),LogicalToDeviceUnits(90)),BackColor=paper};
        var danger=new SoftButton{Text="删除",Symbol="\uE74D",BackColor=rose,ForeColor=pink,
            Size=new Size(LogicalToDeviceUnits(94),LogicalToDeviceUnits(35))};
        var neutral=new SoftButton{Text="开始",Symbol="\uE768",BackColor=soft,ForeColor=ink,
            Size=new Size(LogicalToDeviceUnits(94),LogicalToDeviceUnits(35)),Location=new Point(0,LogicalToDeviceUnits(40))};
        var ghost=new SoftButton{Text="全选",Symbol="\uE8B3",BackColor=soft,ForeColor=ink,Quiet=true,
            Size=new Size(LogicalToDeviceUnits(83),LogicalToDeviceUnits(35)),Location=new Point(LogicalToDeviceUnits(110),0)};
        host.Controls.Add(danger);host.Controls.Add(neutral);host.Controls.Add(ghost);
        DesktopTests.Check(Count(danger,accent)==0&&Count(neutral,accent)>0,
            "a danger action tints its glyph with the danger ink while a neutral one keeps the accent");
        byte[] cold=Frame(ghost);
        Raise(ghost,"OnMouseEnter",EventArgs.Empty);
        byte[] hot=Frame(ghost);
        Raise(ghost,"OnMouseLeave",EventArgs.Empty);
        ghost.Quiet=false;
        byte[] solid=Frame(ghost);
        DesktopTests.Check(!cold.SequenceEqual(hot)&&!cold.SequenceEqual(solid),
            "a quiet action hides its fill until the pointer arrives");
        host.Controls.Clear();
    }
    // One name for the plan window: both toolbars open it under the same label
    // and the old one is gone. The cover menu entry is renamed in the same
    // change; it is built per poster and is checked on screen.
    internal void ExercisePlanNaming(){
        DesktopTests.Check(planButton.Text=="下载计划"&&jobActions.Any(b=>b.Text=="下载计划")&&
            !jobActions.Any(b=>b.Text=="下载选项")&&!shelfActions.Any(b=>b.Text=="下载选项"),
            "both toolbars name the plan entry the same way");
    }
}
