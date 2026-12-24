using System.Drawing.Imaging;
using System.Reflection;
using System.Security.Cryptography;

partial class Desk {
    // Shared state tokens: a disabled control ignores hover and press, an enabled
    // one answers both, and a pressed navigation button darkens its own fill.
    internal void ExerciseStateTokens(){
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        byte[] Frame(Control c){
            using var bmp=new Bitmap(c.Width,c.Height,PixelFormat.Format32bppRgb);
            c.DrawToBitmap(bmp,c.ClientRectangle);
            using var stream=new MemoryStream();bmp.Save(stream,ImageFormat.Png);return SHA256.HashData(stream.ToArray());
        }
        void Raise(Control c,string name,params object?[] args)=>c.GetType().GetMethod(name,flags)!.Invoke(c,args);
        var left=new MouseEventArgs(MouseButtons.Left,1,10,10,0);
        using var host=new Panel{Size=new Size(LogicalToDeviceUnits(220),LogicalToDeviceUnits(90)),BackColor=paper};
        var nav=new SoftButton{Text="状态",Navigation=true,BackColor=soft,ForeColor=ink,Size=new Size(LogicalToDeviceUnits(120),LogicalToDeviceUnits(36))};
        host.Controls.Add(nav);
        byte[] cold=Frame(nav);
        Raise(nav,"OnMouseEnter",EventArgs.Empty);
        byte[] hot=Frame(nav);
        Raise(nav,"OnMouseDown",left);
        byte[] pressed=Frame(nav);
        Raise(nav,"OnMouseUp",left);
        Raise(nav,"OnMouseLeave",EventArgs.Empty);
        nav.Enabled=false;
        byte[] disabled=Frame(nav);
        Raise(nav,"OnMouseEnter",EventArgs.Empty);
        byte[] disabledHot=Frame(nav);
        Raise(nav,"OnMouseDown",left);
        byte[] disabledPressed=Frame(nav);
        DesktopTests.Check(!cold.SequenceEqual(hot)&&!hot.SequenceEqual(pressed)&&!cold.SequenceEqual(pressed),
            "enabled navigation button answers hover and press");
        DesktopTests.Check(disabled.SequenceEqual(disabledHot)&&disabled.SequenceEqual(disabledPressed)&&!disabled.SequenceEqual(cold),
            "disabled navigation button ignores hover and press");
        nav.Enabled=true;
        var toggle=new SwitchBox{Text="开关",Checked=true,Size=new Size(LogicalToDeviceUnits(180),LogicalToDeviceUnits(30))};
        toggle.Location=new Point(0,LogicalToDeviceUnits(44));
        host.Controls.Add(toggle);
        byte[] switchCold=Frame(toggle);
        Raise(toggle,"OnMouseEnter",EventArgs.Empty);
        byte[] switchHot=Frame(toggle);
        Raise(toggle,"OnMouseLeave",EventArgs.Empty);
        toggle.Enabled=false;
        byte[] switchOff=Frame(toggle);
        Raise(toggle,"OnMouseEnter",EventArgs.Empty);
        byte[] switchOffHot=Frame(toggle);
        DesktopTests.Check(!switchCold.SequenceEqual(switchHot)&&!switchOff.SequenceEqual(switchCold),
            "switch tints its track on hover and changes when disabled");
        DesktopTests.Check(switchOff.SequenceEqual(switchOffHot),
            "disabled switch ignores hover");
        host.Controls.Clear();
    }
}
