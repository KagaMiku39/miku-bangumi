using System.Drawing.Imaging;
using System.Reflection;
using System.Security.Cryptography;

partial class Desk {
    // Hover is an overlay: it must never rebuild a cached card.
    internal void ExerciseCalendarFeedback(){
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var grid=calendarGrid;
        var items=grid.Items;
        bool load=grid.LoadImages;
        ShowInTaskbar=false;Opacity=0;Show();CalendarView();Application.DoEvents();
        calendarQuery.Focus();Application.DoEvents();
        try{
            var rows=Enumerable.Range(0,6).Select(i=>new Airing("probe"+i,"探针 "+i,"",2,"")).ToArray();
            grid.LoadImages=false;grid.Bind(rows);
            using var frame=new Bitmap(grid.Width,grid.Height,PixelFormat.Format32bppRgb);
            byte[] Shot(){
                grid.DrawToBitmap(frame,grid.ClientRectangle);
                using var stream=new MemoryStream();frame.Save(stream,ImageFormat.Png);return SHA256.HashData(stream.ToArray());
            }
            byte[] plain=Shot();
            int tiles=grid.TileCount;
            grid.Focus();Application.DoEvents();
            byte[] focused=Shot();
            // There is no keyboard cursor any more, so taking focus must not
            // mark a card and must not rebuild the cached tiles.
            DesktopTests.Check(grid.Focused&&grid.TileCount==tiles&&plain.SequenceEqual(focused),
                "taking focus marks no card and rebuilds no tiles");
            var card=grid.Card(1);
            typeof(CalendarGrid).GetMethod("OnMouseMove",flags)!.Invoke(grid,
                [new MouseEventArgs(MouseButtons.None,0,card.Left+card.Width/2,card.Top+card.Height/2,0)]);
            byte[] hovered=Shot();
            DesktopTests.Check(grid.TileCount==tiles&&!hovered.SequenceEqual(focused),
                "hover marks the card under the pointer without rebuilding tiles");
            typeof(CalendarGrid).GetMethod("OnMouseLeave",flags)!.Invoke(grid,[EventArgs.Empty]);
            byte[] left=Shot();
            DesktopTests.Check(grid.TileCount==tiles&&!left.SequenceEqual(hovered),
                "leaving the grid removes the hover mark");
        }finally{
            grid.LoadImages=load;grid.Bind(items);Hide();
        }
    }
    // The hovered card is marked with the accent ring, never with the pale
    // muted one, so only the accent frame is ever drawn over the artwork.
    internal void ExerciseCalendarRingColor(){
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var grid=calendarGrid;
        var items=grid.Items;
        bool load=grid.LoadImages;
        ShowInTaskbar=false;Opacity=0;Show();CalendarView();Application.DoEvents();
        try{
            var rows=Enumerable.Range(0,3).Select(i=>new Airing("ring"+i,"环 "+i,"",2,"")).ToArray();
            grid.LoadImages=false;grid.Bind(rows);Application.DoEvents();
            var card=grid.Card(0);
            using var plain=new Bitmap(grid.Width,grid.Height,PixelFormat.Format32bppRgb);
            using var hovered=new Bitmap(grid.Width,grid.Height,PixelFormat.Format32bppRgb);
            typeof(CalendarGrid).GetMethod("OnMouseLeave",flags)!.Invoke(grid,[EventArgs.Empty]);
            Application.DoEvents();
            grid.DrawToBitmap(plain,grid.ClientRectangle);
            typeof(CalendarGrid).GetMethod("OnMouseMove",flags)!.Invoke(grid,
                [new MouseEventArgs(MouseButtons.None,0,card.Left+card.Width/2,card.Top+card.Height/2,0)]);
            Application.DoEvents();
            grid.DrawToBitmap(hovered,grid.ClientRectangle);
            // A one-pixel antialiased stroke never lands a pure colour, so read the
            // hue instead: the accent ring keeps red well below green and blue,
            // the muted ring does not.
            int changed=0,teal=0;
            for(int y=card.Top;y<card.Bottom;y++)for(int x=card.Left;x<card.Right;x++){
                var before=plain.GetPixel(x,y);var after=hovered.GetPixel(x,y);
                if(before==after)continue;
                changed++;
                if(after.G>after.R+30&&after.B>after.R+30)teal++;
            }
            DesktopTests.Check(changed>0&&teal*10>=changed*6,
                "hover marks the card with the accent ring and never with the muted one");
        }finally{
            grid.LoadImages=load;grid.Bind(items);Hide();
        }
    }
}
