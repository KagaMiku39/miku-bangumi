partial class Desk {
    // A theme switch holds the repaint while the tree is remapped, and a round
    // trip through the other theme comes back to the same palette.
    internal void ExerciseThemeSwitch(){
        int paints=0;
        using var probe=new Form{Size=new Size(140,70),ShowInTaskbar=false,Opacity=0};
        PaintEventHandler seen=(_,_)=>paints++;
        probe.Paint+=seen;
        try{
            probe.Show();Application.DoEvents();
            // The first frame is already out of the way; count only what the
            // hold and the release each produce.
            paints=0;
            SetRedraw(probe,false);
            probe.Invalidate();probe.Update();
            DesktopTests.Check(paints==0,"a held control does not paint while its redraw is off");
            SetRedraw(probe,true);
            probe.Invalidate();probe.Update();
            DesktopTests.Check(paints>0,"releasing the redraw lets the control paint again");
            bool night=Night;
            Color ink0=ink,accent0=accent,paper0=paper;
            SetTheme(!night);
            DesktopTests.Check(Night==!night&&ink!=ink0&&accent!=accent0&&paper!=paper0,
                "switching the theme swaps the whole palette");
            SetTheme(night);
            DesktopTests.Check(Night==night&&ink==ink0&&accent==accent0&&paper==paper0,
                "switching back restores the same palette");
            // A destructive button that cannot act has to read as unavailable.
            // The pause button is red only while it can actually pause.
            bool wasEnabled=pause.Enabled,wasDanger=pause.Danger;
            try{
                pause.Danger=true;pause.Enabled=false;pause.Invalidate();
                using var shot=new Bitmap(pause.Width,pause.Height);
                pause.DrawToBitmap(shot,new Rectangle(0,0,pause.Width,pause.Height));
                var c=shot.GetPixel(pause.Width/2,3);
                var fill=Glass.DisabledFill;
                DesktopTests.Check(Math.Abs(c.R-fill.R)+Math.Abs(c.G-fill.G)+Math.Abs(c.B-fill.B)<40,
                    "a disabled danger button uses the disabled fill, not the warning colour");
            }finally{pause.Danger=wasDanger;pause.Enabled=wasEnabled;pause.Invalidate();}
        }finally{probe.Paint-=seen;probe.Hide();}
    }
}
