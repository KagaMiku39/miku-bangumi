static partial class DesktopTests {
    // The playback dialog's cover has to hug its picture the way a library card
    // does, instead of letterboxing it into a square box with bars.
    internal static void ExerciseCoverCard(){
        using var host=new Form{Size=new Size(220,300),BackColor=Color.White,ShowInTaskbar=false,Opacity=0};
        using var art=new Bitmap(400,300);
        using(var g=Graphics.FromImage(art))g.Clear(Color.FromArgb(200,30,30));
        var card=new CoverCard{Cover=art,Dock=DockStyle.Fill};
        host.Controls.Add(card);
        try{
            host.Show();Application.DoEvents();
            using var shot=new Bitmap(card.Width,card.Height);
            card.DrawToBitmap(shot,card.ClientRectangle);
            var area=Poster.ArtBounds(card.ClientRectangle,art.Size);
            var above=shot.GetPixel(card.Width/2,3);
            var inside=shot.GetPixel(area.Left+area.Width/2,area.Top+area.Height/2);
            Check(area.Height<card.Height&&above.ToArgb()==Color.White.ToArgb()&&
                inside.ToArgb()==Color.FromArgb(200,30,30).ToArgb(),
                "the playback cover hugs its picture and leaves no bars above or below it");
        }finally{host.Controls.Remove(card);card.Dispose();host.Hide();}
    }
}