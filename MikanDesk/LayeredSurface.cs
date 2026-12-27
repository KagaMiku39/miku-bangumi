using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// A top-down premultiplied BGRA surface shared by GDI+ and the compositor.
// Keep it for subsequent frames at the same size, including during downloads.
sealed class LayeredSurface : IDisposable {
    [StructLayout(LayoutKind.Sequential)]
    struct Header {
        public int bytes,width,height;
        public ushort planes,bits;
        public int compression,length,xResolution,yResolution,colors,important;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Blend {public byte op,flags,opacity,alpha;}
    [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr source);
    [DllImport("gdi32.dll")]static extern IntPtr CreateDIBSection(IntPtr dc,ref Header header,uint usage,out IntPtr data,IntPtr file,uint offset);
    [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr handle);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr handle);
    [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool UpdateLayeredWindow(IntPtr window,IntPtr target,ref Point position,ref Size size,
        IntPtr source,ref Point start,uint colorKey,ref Blend blend,uint flags);
    IntPtr dc,handle,old;
    internal Bitmap Frame {get;}
    [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr hwnd,IntPtr target,uint flags);
    [DllImport("gdi32.dll")]static extern bool BitBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int left,int top,uint op);
    internal bool CaptureWindow(IntPtr window)=>PrintWindow(window,dc,2);
    internal void CopyTo(Graphics g,Point offset){
        var target=g.GetHdc();
        try{BitBlt(target,offset.X,offset.Y,Frame.Width,Frame.Height,dc,0,0,0x00CC0020);}
        finally{g.ReleaseHdc(target);}
    }
    internal LayeredSurface(Size size,bool opaque=false){
        dc=CreateCompatibleDC(IntPtr.Zero);
        if(dc==IntPtr.Zero)throw new OutOfMemoryException();
        try{
            var header=new Header{bytes=Marshal.SizeOf<Header>(),width=size.Width,height=-size.Height,planes=1,bits=32};
            handle=CreateDIBSection(dc,ref header,0,out var pixels,IntPtr.Zero,0);
            if(handle==IntPtr.Zero)throw new OutOfMemoryException();
            old=SelectObject(dc,handle);
            if(old==IntPtr.Zero)throw new InvalidOperationException("无法创建悬浮窗画布");
            Frame=new Bitmap(size.Width,size.Height,4*size.Width,opaque?PixelFormat.Format32bppRgb:PixelFormat.Format32bppPArgb,pixels);
        }catch{Dispose();throw;}
    }
    // PrintWindow supplies RGB pixels with no meaningful per-pixel alpha.
    internal bool PresentSnapshot(IntPtr window,Rectangle area,Point start,byte opacity){
        var position=area.Location;
        var size=area.Size;
        var blend=new Blend{opacity=opacity};
        return UpdateLayeredWindow(window,IntPtr.Zero,ref position,ref size,dc,ref start,0,ref blend,2);
    }
    internal bool Present(IntPtr window,Point position,int? visibleHeight=null){
        var start=Point.Empty;
        var size=Frame.Size;
        if(visibleHeight is int h)size.Height=Math.Clamp(h,1,size.Height);
        var blend=new Blend{opacity=255,alpha=1};
        return UpdateLayeredWindow(window,IntPtr.Zero,ref position,ref size,dc,ref start,0,ref blend,2);
    }
    public void Dispose(){
        if(dc==IntPtr.Zero)return;
        Frame?.Dispose();
        if(old!=IntPtr.Zero)SelectObject(dc,old);
        if(handle!=IntPtr.Zero)DeleteObject(handle);
        DeleteDC(dc);dc=IntPtr.Zero;
    }
}
