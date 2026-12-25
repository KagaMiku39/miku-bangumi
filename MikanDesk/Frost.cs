using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Microsoft.Win32;

// One shared frosted material. Three parts make a surface read as glass: a
// translucent body, a fine grain and a hairline that catches the light.
//
// The Windows compositor is not available to a GDI+ surface, so the blur
// itself is not reproduced here. What this delivers is the part that reads:
// the body lets the backdrop through, the grain breaks up the flat fill, and
// the edge draws the outline that separates glass from the wall behind it.
static class Frost {
    // Windows keeps a per-user "Transparency effects" switch. When it is off,
    // every surface stays fully opaque, so no ink ever loses contrast.
    static bool? transparency;
    internal static bool Enabled{
        get{
            if(SystemInformation.HighContrast)return false;
            return transparency??= ReadTransparency();
        }
    }
    static bool ReadTransparency(){
        try{
            using var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if(key?.GetValue("EnableTransparency") is int value)return value!=0;
        }catch{}
        return true;
    }
    // How much of the desktop a translucent window may show through. A whole
    // window fades by this factor, so the ink fades with it; the panel and its
    // label are scaled together and the contrast between them barely moves.
    internal const double Surface=0.92;
    // The body alpha for a surface that owns its own alpha channel, such as
    // the floating card, which is drawn into a layered window.
    internal const byte Body=232;

    static readonly Dictionary<int,Bitmap> grains=new();
    // A small tile of light and dark specks. The tile is cached per strength
    // so repeated painting never regenerates it.
    internal static Bitmap Grain(int strength){
        if(strength<=0)return null!;
        if(grains.TryGetValue(strength,out var cached))return cached;
        const int size=64;
        var tile=new Bitmap(size,size,PixelFormat.Format32bppArgb);
        var data=tile.LockBits(new Rectangle(0,0,size,size),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
        var bytes=new byte[size*size*4];
        var rand=new Random(20261225);
        for(int i=0;i<bytes.Length;i+=4){
            bool light=(rand.Next(2)==0);
            int mag=rand.Next(128);
            bytes[i]=bytes[i+1]=bytes[i+2]=light?(byte)255:(byte)0;
            bytes[i+3]=(byte)(mag*strength/128);
        }
        Marshal.Copy(bytes,0,data.Scan0,bytes.Length);
        tile.UnlockBits(data);
        grains[strength]=tile;
        return tile;
    }
    // How many specks the tile carries. The tests read this so a frosted
    // surface can never quietly fall back to a flat tint.
    internal static int Specks(int strength){
        var tile=Grain(strength);
        if(tile==null)return 0;
        int count=0;
        for(int y=0;y<tile.Height;y+=4)for(int x=0;x<tile.Width;x+=4)
            if(tile.GetPixel(x,y).A>0)count++;
        return count;
    }
    // Lay the grain over a rectangle. The caller clips it to the shape it drew.
    internal static void Grain(Graphics g,Rectangle r,int strength){
        if(strength<=0||r.Width<2||r.Height<2)return;
        var tile=Grain(strength);
        using var brush=new TextureBrush(tile,new Rectangle(0,0,tile.Width,tile.Height)){WrapMode=WrapMode.Tile};
        g.FillRectangle(brush,r);
    }
    // The same grain, clipped to a shape that was already filled.
    internal static void Grain(Graphics g,GraphicsPath shape,int strength){
        if(strength<=0)return;
        var tile=Grain(strength);
        using var brush=new TextureBrush(tile,new Rectangle(0,0,tile.Width,tile.Height)){WrapMode=WrapMode.Tile};
        g.FillPath(brush,shape);
    }
    // A translucent body with a grain and a hairline edge.
    internal static void Pane(Graphics g,Rectangle r,int radius,Color top,Color bottom,int alpha,Color edge,int strength=8){
        if(r.Width<2||r.Height<2)return;
        using var shape=Glass.Round(r,radius);
        using var fill=new LinearGradientBrush(r,Color.FromArgb(alpha,top),Color.FromArgb(alpha,bottom),90f);
        g.FillPath(fill,shape);
        Grain(g,shape,strength);
        using var pen=new Pen(edge,Math.Max(1f,g.DpiX/118f));
        g.DrawPath(pen,shape);
    }
    // The same body without a hairline, for a band that meets the edge of
    // its window on two sides.
    internal static void Band(Graphics g,Rectangle r,Color top,Color bottom,int alpha,int strength=6){
        if(r.Width<2||r.Height<2)return;
        using var fill=new LinearGradientBrush(r,Color.FromArgb(alpha,top),Color.FromArgb(alpha,bottom),90f);
        g.FillRectangle(fill,r);
        Grain(g,r,strength);
    }
}
