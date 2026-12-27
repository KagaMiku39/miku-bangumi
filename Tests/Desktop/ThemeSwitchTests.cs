partial class Desk {
    void ExerciseThemeFrames(){
        int paints=0;
        PaintEventHandler seen=(_,_)=>paints++;
        Paint+=seen;
        try{
            foreach(var page in new[]{Page.Calendar,Page.Library,Page.Downloads}){
                SelectPage(page);
                Application.DoEvents();
                var stateBefore=(PausedQueue,prefs.AutoSync,state.Jobs.Count,search.Text,calendarQuery.Text);
                var rows=jobs.Items.Cast<ListViewItem>().ToArray();
                var selected=jobs.SelectedIndices.Cast<int>().ToArray();
                var times=new List<double>();
                int extra=0;
                for(int i=0;i<6;i++){
                    bool dark=!Night;
                    long start=System.Diagnostics.Stopwatch.GetTimestamp();
                    SetTheme(dark,true);
                    int committed=paints;
                    Update();
                    extra+=paints-committed;
                    times.Add(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                    Application.DoEvents();
                    DesktopTests.Check(Night==dark&&prefs.Dark==dark&&OrphanCount(this)==0,
                        "persisted theme leaves no hidden windows visible @"+page);
                    DesktopTests.Check(stateBefore==(PausedQueue,prefs.AutoSync,state.Jobs.Count,search.Text,calendarQuery.Text),
                        "theme preserves queue, sync and queries @"+page);
                }
                DesktopTests.Check(extra==0,"no second pending form repaint after theme commit @"+page);
                DesktopTests.Check(rows.SequenceEqual(jobs.Items.Cast<ListViewItem>())&&selected.SequenceEqual(jobs.SelectedIndices.Cast<int>()),
                    "theme preserves list rows and selection @"+page);
                times.Sort();
                Console.WriteLine($"Theme {page} median={(times[2]+times[3])/2:F1}ms extra={extra}/6");
            }
        }finally{Paint-=seen;}

        // Queue a character before the switch. It should reach the same edit
        // after the frame is ready, with its caret and previous text intact.
        string original=search.Text;
        bool initial=Night;
        try{
            search.Focus();
            search.Select(original.Length,0);
            DesktopTests.Check(PostMessageW(search.Handle,0x0102,(IntPtr)'x',1),"queue search input during theme switch");
            SetTheme(!initial,true);
            Application.DoEvents();
            DesktopTests.Check(search.Focused&&search.Text==original+"x"&&search.SelectionStart==original.Length+1,
                "queued search input and caret survive a theme switch");
        }finally{
            search.Text=original;
            SetTheme(initial,true);
        }
    }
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
