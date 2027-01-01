using System.Reflection;

partial class Desk {
    static void CheckDetachedPoster(){
        using var panel=new ShelfPanel();
        using var poster=new Poster("9580","海报重绘"){Size=new Size(240,360)};
        using var image=new Bitmap(240,360);
        using var g=Graphics.FromImage(image);
        using var args=new PaintEventArgs(g,poster.ClientRectangle);
        var paint=typeof(Poster).GetMethod("OnPaint",BindingFlags.Instance|BindingFlags.NonPublic)!
            .CreateDelegate<Action<PaintEventArgs>>(poster);
        int loads=0;
        poster.OnFirstPaint=()=>loads++;
        bool Blank()=>image.GetPixel(120,120).ToArgb()==Color.Magenta.ToArgb();
        g.Clear(Color.Magenta);
        paint(args);
        DesktopTests.Check(Blank()&&loads==0,"REQ-080 detached paint preserves first load");
        panel.Controls.Add(poster);
        paint(args);
        DesktopTests.Check(!Blank()&&loads==1,"REQ-080 normal attached paint still draws");
        _=panel.Handle;_=poster.Handle;
        for(int i=0;i<100;i++){
            panel.Controls.Remove(poster);
            if(poster.Parent!=null||!poster.IsHandleCreated)throw new InvalidDataException("expected live detached handle");
            g.Clear(Color.Magenta);
            paint(args);
            if(!Blank())throw new InvalidDataException("detached preview drawn");
            panel.Controls.Add(poster);
            poster.Picked=!poster.Picked;
            paint(args);
            if(Blank())throw new InvalidDataException("reattached preview missing");
        }
        DesktopTests.Check(loads==1,"REQ-080 100 cached detach and reattach cycles");
        poster.OnFirstPaint=()=>panel.Controls.Remove(poster);
        g.Clear(Color.Magenta);
        paint(args);
        DesktopTests.Check(Blank()&&poster.Parent==null,"REQ-080 first paint callback removes control");
        panel.Controls.Add(poster);
        poster.OnFirstPaint=poster.Dispose;
        paint(args);
        DesktopTests.Check(poster.IsDisposed&&Blank(),"REQ-080 disposal during first paint never reuses a disposed preview");
    }
}
