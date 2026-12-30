using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Keep the last complete frame above the native ListView, edit controls and
// DWM caption while they repaint independently. Only the snapshot fades.
sealed class ThemeFade:Form {
    [DllImport("user32.dll")]static extern bool SystemParametersInfo(uint action,uint param,out int enabled,uint flags);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out Rectangle rect,int bytes);
    readonly System.Windows.Forms.Timer timer=new(){Interval=15};
    readonly Stopwatch elapsed=new();
    readonly LayeredSurface frame;
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
    static readonly IntPtr HwndTopmost=new(-1);
    const uint SwpNoSize=1,SwpNoMove=2,SwpNoActivate=0x10;
    readonly Desk desk;
    readonly bool pageCover;
    int paperAlpha;
    byte opacity=255;
    readonly Point offset;
    readonly FloatWindow? card;
    Bitmap? oldCard;
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams{
        get{var cp=base.CreateParams;cp.ExStyle|=0x08000000|0x80|0x20;
            cp.ExStyle|=0x80000; // WS_EX_LAYERED
            return cp;}
    }
    ThemeFade(Desk owner,LayeredSurface image,Rectangle area,FloatWindow? ball,bool page){
        pageCover=page;
        desk=owner;frame=image;card=ball;
        offset=new Point(owner.Left-area.Left,owner.Top-area.Top);
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual;Bounds=area;
        SetStyle(ControlStyles.Opaque,true);
        timer.Tick+=(_,_)=>{
            double ms=elapsed.Elapsed.TotalMilliseconds;
            if(pageCover&&paperAlpha<255){
                // Fade through paper so unrelated labels never crossfade.
                int next=(int)Math.Min(255,ms*255/65);
                // Composite only the additional paper needed since the previous tick.
                using(var g=Graphics.FromImage(frame.Frame)){
                    using var brush=new SolidBrush(Color.FromArgb((next-paperAlpha)*255/(255-paperAlpha),Desk.paper));
                    g.FillRectangle(brush,-offset.X,-offset.Y,Width,Height);
                }
                paperAlpha=next;
                if(!PresentFrame(255)){Stop(this,EventArgs.Empty);return;}
                if(paperAlpha<255)return;
            }
            double t=Math.Clamp(pageCover?(ms-65)/115:ms/210,0,1);
            if(t>=1){Stop(this,EventArgs.Empty);return;}
            double alpha=1-t*t*(3-2*t);
            opacity=(byte)Math.Round(255*alpha);
            if(!PresentFrame(opacity)){Stop(this,EventArgs.Empty);return;}
            card?.BlendTheme(oldCard,opacity/255f);
        };
    }
    bool PresentFrame(byte alpha)=>frame.PresentSnapshot(Handle,Bounds,new Point(-offset.X,-offset.Y),alpha);
    void Stop(object? sender,EventArgs e){
        Dispose();
        if(card is {IsDisposed:false})card.RefreshTheme();
    }
    protected override void Dispose(bool disposing){
        if(disposing&&!IsDisposed){
            timer.Dispose();
            desk.LocationChanged-=Stop;desk.SizeChanged-=Stop;desk.VisibleChanged-=Stop;
            if(desk.fade==this)desk.fade=null;
            oldCard?.Dispose();oldCard=null;
            frame.Dispose();
        }
        base.Dispose(disposing);
    }
    internal static ThemeFade? Cover(Desk owner,FloatWindow? ball,bool page=false){
        if(!owner.Visible||owner.Opacity<1||owner.WindowState==FormWindowState.Minimized||
           (long)owner.Width*owner.Height>16_000_000)return null;
        var bounds=owner.Bounds;
        // DWM returns a Win32 RECT, whose last two fields are right/bottom.
        if(DwmGetWindowAttribute(owner.Handle,9,out var r,16)==0)
            bounds=Rectangle.Intersect(bounds,Rectangle.FromLTRB(r.X,r.Y,r.Width,r.Height));
        if(page){
            var body=owner.RectangleToScreen(owner.ClientRectangle);
            int left=body.Left+owner.LogicalToDeviceUnits(194);
            bounds=Rectangle.Intersect(bounds,Rectangle.FromLTRB(left,body.Top+owner.LogicalToDeviceUnits(66),body.Right,body.Bottom));
        }
        if(bounds.Width<=0||bounds.Height<=0)return null;
        LayeredSurface? image=null;
        ThemeFade? layer=null;
        try{
            image=new LayeredSurface(owner.Size,opaque:true);
            if(!image.CaptureWindow(owner.Handle))return null;
            if(owner.fade is {pageCover:false} previous&&!page){
                using var g=Graphics.FromImage(image.Frame);
                Blend(g,previous.frame.Frame,previous.opacity/255f);
            }
            layer=new ThemeFade(owner,image,bounds,ball,page);
            layer.oldCard=ball?.ThemeSnapshot();
            // Submit the complete snapshot before Show, including the caption
            // for theme changes. Form.Opacity would require a later WM_PAINT.
            layer.Owner=owner;
            if(page)layer.TopMost=owner.TopMost;
            if(!layer.PresentFrame(255))return null;
            layer.Show(owner);
            // A topmost desk can obscure its owned snapshot. Raise it after
            // Show without activating it or taking the search caret.
            if(!page&&owner.TopMost&&!SetWindowPos(layer.Handle,HwndTopmost,0,0,0,0,
                SwpNoSize|SwpNoMove|SwpNoActivate)){
                // Fall back to the normal synchronous repaint. The finally
                // block releases this uncommitted layer and its snapshot.
                owner.fade?.Dispose();
                return null;
            }
            // Page transitions do not animate the floating card. Finish any
            // interrupted theme blend instead of leaving a partial palette.
            if(page&&owner.fade is {pageCover:false} theme)theme.Stop(null,EventArgs.Empty);
            else owner.fade?.Dispose();
            owner.fade=layer;
            owner.LocationChanged+=layer.Stop;owner.SizeChanged+=layer.Stop;owner.VisibleChanged+=layer.Stop;
            return layer;
        }catch(Exception ex) when(ex is OutOfMemoryException or ExternalException){
            // A snapshot is optional. Never prevent a theme change on GDI allocation failure.
            return null;
        }finally{
            if(layer==null)image?.Dispose();
            else if(owner.fade!=layer)layer.Dispose();
        }
    }
    internal static bool AnimationsEnabled=>!SystemInformation.HighContrast&&
        SystemParametersInfo(0x1042,0,out int enabled,0)&&enabled!=0;
    internal void Reveal(){
        if(IsDisposed)return;
        // SPI_GETCLIENTAREAANIMATION. Still cover partial paints when motion is off.
        if(!AnimationsEnabled){
            Stop(this,EventArgs.Empty);return;
        }
        elapsed.Restart();timer.Start();
    }
    internal static void Blend(Graphics g,Bitmap image,float amount){
        using var attr=new ImageAttributes();
        attr.SetColorMatrix(new ColorMatrix{Matrix33=amount});
        g.DrawImage(image,new Rectangle(Point.Empty,image.Size),0,0,image.Width,image.Height,GraphicsUnit.Pixel,attr);
    }
}
partial class Desk {
    internal ThemeFade? fade;
}
sealed partial class FloatWindow {
    internal Bitmap? ThemeSnapshot(){
        if(!Visible||morphing||surface==null)return null;
        // Keep the animation independent of the DIB backing the live window.
        return new Bitmap(surface.Frame);
    }
    internal void BlendTheme(Bitmap? old,float amount){
        if(old!=null&&old.Size==ClientSize)PresentFrame(null,old,amount);
    }
}
