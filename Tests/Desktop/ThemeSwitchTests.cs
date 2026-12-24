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
        }finally{probe.Paint-=seen;probe.Hide();}
    }
}
