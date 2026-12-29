using System.Drawing.Imaging;
using System.Reflection;
using System.Security.Cryptography;

partial class Desk {
    // A card dropped anywhere keeps its position between updates.
    internal void ExerciseFloatKeepsPosition(){
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        using var fw=new FloatWindow(()=>{},()=>{});
        fw.Show();Application.DoEvents();
        var cardField=typeof(FloatWindow).GetField("card",flags)!;
        var area=Screen.PrimaryScreen?.WorkingArea??SystemInformation.WorkingArea;
        var spot=new Point(area.Left+area.Width/4,area.Top+area.Height/3);
        cardField.SetValue(fw,spot);
        typeof(FloatWindow).GetMethod("Arrange",flags)!.Invoke(fw,null);
        var after=(Point)cardField.GetValue(fw)!;
        DesktopTests.Check(after==spot,"a card parked in the middle of the screen keeps its spot");
        fw.Hide();
    }
    // The floating card follows the theme, answers a press with more than a
    // colour change, drops the press look while dragging, and skips its morph
    // when the system asks for reduced motion.
    internal void ExerciseFloatTheme(){
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var hit=typeof(FloatWindow).GetNestedType("Hit",BindingFlags.NonPublic)!;
        object Hit(string name)=>Enum.Parse(hit,name);
        var forced=typeof(Motion).GetField("forced",BindingFlags.Static|BindingFlags.NonPublic)!;
        var ballField=typeof(Desk).GetField("ball",flags)!;
        object? wired=ballField.GetValue(this);
        bool theme=Night;
        using var fw=new FloatWindow(()=>{},()=>{});
        void Set(string name,object? value)=>typeof(FloatWindow).GetField(name,flags)!.SetValue(fw,value);
        void Call(string name,params object?[] args)=>typeof(FloatWindow).GetMethod(name,flags)!.Invoke(fw,args);
        bool Flag(string name)=>(bool)typeof(FloatWindow).GetField(name,flags)!.GetValue(fw)!;
        byte[] Frame(string? save=null,Size? size=null){
            var canvas=size??fw.ClientSize;
            using var frame=new Bitmap(canvas.Width,canvas.Height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(frame))fw.DrawFrame(g,size);
            if(save!=null)frame.Save(save,ImageFormat.Png);
            using var stream=new MemoryStream();frame.Save(stream,ImageFormat.Png);return SHA256.HashData(stream.ToArray());
        }
        int CardY(int logicalY)=>fw.LogicalToDeviceUnits(logicalY);
        void Probe(string label){
            using var frame=new Bitmap(fw.ClientSize.Width,fw.ClientSize.Height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(frame))fw.DrawFrame(g);
            DesktopTests.Check(frame.GetPixel(0,0).A==0&&frame.GetPixel(fw.Width/2,CardY(44)).A>200,label);
        }
        void Settle(){
            var until=Environment.TickCount64+1500;
            while(Flag("morphing")&&Environment.TickCount64<until){Application.DoEvents();Thread.Sleep(8);}
            Application.DoEvents();
        }
        void Rest(){
            Set("hover",Hit("None"));Set("pressed",Hit("Body"));Set("down",false);Set("dragging",false);
        }
        try{
            fw.Show();Application.DoEvents();
            fw.UpdateStats(7,46,.27,1048576,[new FloatEpisode("示例番剧",12,.5,1048576)]);
            Rest();
            byte[] day=Frame("float-theme-day.png");
            Probe("day floating card keeps a transparent corner and an opaque body");
            // Wire the window the way ShowBall does, so a theme switch has to
            // repaint the layered surface through Theme.cs.
            ballField.SetValue(this,fw);
            SetTheme(true);
            byte[] night=Frame("float-theme-night.png");
            Probe("night floating card keeps a transparent corner and an opaque body");
            DesktopTests.Check(!day.SequenceEqual(night),"the floating card repaints in the night palette");
            Set("expanded",true);
            int tall=(int)typeof(FloatWindow).GetProperty("DetailHeight",flags)!.GetValue(fw)!;
            Frame("float-theme-night-details.png",fw.LogicalToDeviceUnits(new Size(320,tall)));
            Set("expanded",false);
            Set("mini",true);
            Frame("float-theme-night-ball.png");
            Set("mini",false);
            SetTheme(false);
            byte[] back=Frame();
            DesktopTests.Check(back.SequenceEqual(day),"leaving the night theme restores the day card exactly");

            Set("hover",Hit("Toggle"));
            byte[] hot=Frame();
            Set("pressed",Hit("Toggle"));Set("down",true);
            byte[] down=Frame();
            Set("dragging",true);
            byte[] dragging=Frame();
            Rest();
            DesktopTests.Check(!day.SequenceEqual(hot)&&!hot.SequenceEqual(down)&&!day.SequenceEqual(down),
                "the details button answers hover and press with different frames");
            DesktopTests.Check(dragging.SequenceEqual(hot),
                "dragging releases the pressed look on the details button");
            Set("pressed",Hit("Close"));Set("down",true);
            byte[] closeDown=Frame();
            Rest();
            DesktopTests.Check(!closeDown.SequenceEqual(day),"the close button answers a press");
            Set("mini",true);
            byte[] ballIdle=Frame();
            foreach(bool dark in new[]{false,true}){
                SetTheme(dark);
                string label=dark?"下载失败":"正在同步";
                fw.UpdateStats(1,3,.33,0,[],status:label);
                DesktopTests.Check(fw.AccessibleName!.StartsWith(label),"activity announced "+label);
                string sample=dark?"alert":"sync";
                Frame($"float-{sample}-mini.png");
                Set("mini",false);
                Frame($"float-{sample}-card.png");
                Set("mini",true);
            }
            SetTheme(false);
            fw.UpdateStats(7,46,.27,1048576,[new FloatEpisode("示例番剧",12,.5,1048576)]);
            Rest();
            Set("pressed",Hit("Body"));Set("down",true);
            byte[] ballDown=Frame();
            Rest();Set("mini",false);
            DesktopTests.Check(!ballIdle.SequenceEqual(ballDown),"the collapsed ball answers a press");

            forced.SetValue(null,true);
            Call("ToggleDetails");
            DesktopTests.Check(!Flag("morphing")&&Flag("expanded"),
                "reduced motion skips the floating morph and lands on the final card");
            forced.SetValue(null,false);
            Call("ToggleDetails");
            bool started=Flag("morphing");
            Settle();
            DesktopTests.Check(started&&!Flag("morphing")&&!Flag("expanded"),
                "with animation allowed the morph runs and settles");
        }finally{
            forced.SetValue(null,null);
            ballField.SetValue(this,wired);
            SetTheme(theme);
            fw.Hide();
        }
    }
}
