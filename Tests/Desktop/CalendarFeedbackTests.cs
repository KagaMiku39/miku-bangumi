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
}
