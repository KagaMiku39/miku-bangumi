using System.Drawing.Imaging;
using System.Reflection;
using System.Security.Cryptography;

partial class Desk {
    // Hover and keyboard focus are overlays: neither may rebuild a cached card.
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
            DesktopTests.Check(grid.Focused&&grid.TileCount==tiles&&!plain.SequenceEqual(focused),
                "keyboard focus marks the current card without rebuilding tiles");
            typeof(CalendarGrid).GetMethod("OnKeyDown",flags)!.Invoke(grid,[new KeyEventArgs(Keys.Right)]);
            Application.DoEvents();
            byte[] moved=Shot();
            DesktopTests.Check(grid.TileCount==tiles&&!moved.SequenceEqual(focused),
                "moving the keyboard focus keeps the cached tiles");
            var card=grid.Card(1);
            typeof(CalendarGrid).GetMethod("OnMouseMove",flags)!.Invoke(grid,
                [new MouseEventArgs(MouseButtons.None,0,card.Left+card.Width/2,card.Top+card.Height/2,0)]);
            byte[] hovered=Shot();
            DesktopTests.Check(grid.TileCount==tiles&&!hovered.SequenceEqual(moved),
                "hover marks the card under the pointer without rebuilding tiles");
            typeof(CalendarGrid).GetMethod("OnMouseLeave",flags)!.Invoke(grid,[EventArgs.Empty]);
            byte[] left=Shot();
            DesktopTests.Check(grid.TileCount==tiles&&!left.SequenceEqual(hovered),
                "leaving the grid removes the hover mark");
        }finally{
            grid.LoadImages=load;grid.Bind(items);Hide();
        }
    }
    // The focused card is marked with the accent ring, never with the pale
    // muted one, so only the green frame is ever drawn over the artwork.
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
            using var focused=new Bitmap(grid.Width,grid.Height,PixelFormat.Format32bppRgb);
            typeof(CalendarGrid).GetMethod("OnMouseLeave",flags)!.Invoke(grid,[EventArgs.Empty]);
            // SelectPage already focused the grid, so move focus away first:
            // the baseline frame must be the unmarked card.
            calendarQuery.Focus();Application.DoEvents();
            grid.DrawToBitmap(plain,grid.ClientRectangle);
            grid.Focus();Application.DoEvents();
            grid.DrawToBitmap(focused,grid.ClientRectangle);
            // A one-pixel antialiased stroke never lands a pure colour, so read the
            // hue instead: the accent ring keeps red well below green and blue,
            // the muted ring does not.
            int changed=0,teal=0;
            for(int y=card.Top;y<card.Bottom;y++)for(int x=card.Left;x<card.Right;x++){
                var before=plain.GetPixel(x,y);var after=focused.GetPixel(x,y);
                if(before==after)continue;
                changed++;
                if(after.G>after.R+30&&after.B>after.R+30)teal++;
            }
            DesktopTests.Check(changed>0&&teal*10>=changed*6,
                "keyboard focus marks the card with the accent ring and never with the muted one");
        }finally{
            grid.LoadImages=load;grid.Bind(items);Hide();
        }
    }
}
