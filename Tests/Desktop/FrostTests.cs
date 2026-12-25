using System.Drawing.Imaging;
using System.Runtime.InteropServices;

partial class Desk {
    // The frosted material has to do three things at once: carry a grain so
    // the surface never reads as a flat tint, let the backdrop through, and
    // keep its ink readable when it does.
    internal void ExerciseFrost(){
        DesktopTests.Check(Frost.Specks(6)>0&&Frost.Specks(0)==0,
            "the grain tile carries visible specks");
        DesktopTests.Check(Frost.Surface>0&&Frost.Surface<1,
            "the frosted surface is not fully opaque");
        DesktopTests.Check(!SystemInformation.HighContrast||!Frost.Enabled,
            "high contrast keeps every surface opaque");

        // A frosted body really is translucent, so a layered window can show
        // the desktop through it.
        using(var pane=new Bitmap(60,60,PixelFormat.Format32bppPArgb)){
            using(var g=Graphics.FromImage(pane))
                Frost.Pane(g,new Rectangle(0,0,60,60),10,Color.FromArgb(250,250,250),
                    Color.FromArgb(235,246,246),200,Color.FromArgb(120,190,190),6);
            int alpha=pane.GetPixel(30,30).A;
            DesktopTests.Check(alpha>120&&alpha<255,"the frosted body lets the backdrop through");
        }

        // The menu is a layered window, so the window opacity is what makes it
        // translucent. The renderer cannot contribute its own alpha.
        using(var menu=new Desk.TrayStrip()){
            DesktopTests.Check(Math.Abs(menu.Opacity-(Frost.Enabled?Frost.Surface:1))<.001,
                "the menu follows the frosted opacity");
        }

        // The floating card is drawn into a layered surface, so its body may
        // let the desktop through while the ink on top stays opaque.
        using(var fw=new FloatWindow(()=>{},()=>{})){
            fw.Show();Application.DoEvents();
            using(var frame=new Bitmap(fw.ClientSize.Width,fw.ClientSize.Height,PixelFormat.Format32bppPArgb)){
                using(var g=Graphics.FromImage(frame))fw.DrawFrame(g);
                int soft=0;
                for(int y=0;y<frame.Height;y+=3)for(int x=0;x<frame.Width;x+=3){
                    int a=frame.GetPixel(x,y).A;
                    if(a>0&&a<255)soft++;
                }
                if(Frost.Enabled)DesktopTests.Check(soft>0,"the floating card body is translucent");
                else DesktopTests.Check(soft==0,"the floating card body stays opaque without transparency effects");
            }
            fw.Hide();
        }

        // The sheet caption is a band of its own, so the sheet reads as a
        // glass panel with a body below it.
        using(var sheet=new Sheet{Text="毛玻璃",FormBorderStyle=FormBorderStyle.None,
            BackColor=paper,ForeColor=ink,ClientSize=new Size(320,220)}){
            sheet.CreateControl();
            using var shot=new Bitmap(sheet.Width,sheet.Height,PixelFormat.Format32bppArgb);
            sheet.DrawToBitmap(shot,new Rectangle(0,0,sheet.Width,sheet.Height));
            var band=shot.GetPixel(40,6);
            var body=shot.GetPixel(40,140);
            int diff=Math.Abs(band.R-body.R)+Math.Abs(band.G-body.G)+Math.Abs(band.B-body.B);
            DesktopTests.Check(diff>=3,"the sheet caption band is tinted apart from its body");
        }

        // The main window asks the compositor for a backdrop, so its title
        // bar is a material rather than a flat plate.
        using var window=new Form{FormBorderStyle=FormBorderStyle.Sizable};
        Glass.Material(window);
        int backdrop=0;
        if(DwmGetWindowAttribute(window.Handle,38,ref backdrop,4)==0&&
            OperatingSystem.IsWindowsVersionAtLeast(10,0,22621))
            DesktopTests.Check(backdrop!=0,"the main window asks the compositor for a backdrop");
    }
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr window,int attr,ref int value,int bytes);
}
