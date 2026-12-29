using System.Reflection;

partial class Desk {
    internal void CheckSidebar(){
        ShowInTaskbar=false;Opacity=0;Show();Application.DoEvents();
        int U(int v)=>LogicalToDeviceUnits(v);
        Console.WriteLine($"Sidebar DPI={DeviceDpi}");
        foreach(bool dark in new[]{false,true}){
            SetTheme(dark);
            foreach(int h in new[]{MinHeight,590,DesignHeight,760}){
                ClientSize=new Size(U(MinWidth),U(h));ArrangeWindow();Application.DoEvents();
                using var frame=new Bitmap(ClientSize.Width,ClientSize.Height);
                using(var g=Graphics.FromImage(frame))DrawSurface(g);
                int x=syncButton.Left+U(3);
                foreach(var toggle in new[]{syncButton,floatButton})
                    DesktopTests.Check(Enumerable.Range(toggle.Top,toggle.Height).All(y=>frame.GetPixel(x,y)==frame.GetPixel(x,toggle.Top)),
                        "no divider behind "+toggle.Text);
                foreach(var c in Controls.Cast<Control>().Where(c=>c is SwitchBox||c is SoftButton&&c.Visible&&
                    (c.Top<U(60)||c.Left<U(193)&&c.Top>=modes[0].Top)))
                    c.DrawToBitmap(frame,c.Bounds);
                frame.Save($"sidebar-{dark}-{h}.png",System.Drawing.Imaging.ImageFormat.Png);
                DesktopTests.Check(syncButton.Top>=modes[0].Bottom+U(4)&&floatButton.Top>=syncButton.Bottom+U(4)&&
                    appearance.Top>=floatButton.Bottom+U(4)&&syncButton.Left==floatButton.Left&&syncButton.Right==floatButton.Right,
                    $"sidebar rows aligned without overlap {h} dark={dark}");
                DesktopTests.Check(refresh.Left>=U(431)&&refresh.Right+U(12)<=pause.Left+1&&refresh.Text=="立即同步",
                    "manual sync separate from search and download pause");
            }
        }
        ExerciseAutoSyncSwitch();
        Hide();
    }
    // The sidebar switch turns the clock's automatic paths off without touching
    // the manual 立即同步 button.
    internal void ExerciseAutoSyncSwitch(){
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        ShowInTaskbar=false;Opacity=0;Show();Application.DoEvents();
        bool was=prefs.AutoSync;
        bool wasBusy=busy,wasWorking=working,wasDirect=directWorking,wasSwitch=switchRunning;
        try{
            busy=working=directWorking=switchRunning=false;
            DesktopTests.Check(syncButton.Text=="自动同步"&&syncButton.Checked==was,
                "the sidebar switch mirrors the saved preference");
            prefs.AutoSync=true;
            DesktopTests.Check(AutoSyncDue&&DirectSyncDue,
                "the clock's automatic paths are due while the switch is on");
            prefs.AutoSync=false;
            DesktopTests.Check(!AutoSyncDue&&!DirectSyncDue,
                "turning the switch off stops the automatic sync and the automatic follow-up downloads");
            UpdateDownloadControls();bool off=refresh.Enabled;
            prefs.AutoSync=true;UpdateDownloadControls();bool on=refresh.Enabled;
            DesktopTests.Check(off&&on,"the manual 立即同步 button is not disabled by the switch");
            prefs.AutoSync=was;
            bool before=syncButton.Checked;
            var oldResume=prefs.Resume.ToArray();
            state.DownloadsPaused=true;
            try{
                UpdateDownloadControls();
                typeof(CheckBox).GetMethod("OnClick",flags)!.Invoke(syncButton,[EventArgs.Empty]);
                DesktopTests.Check(!syncButton.Enabled&&!refresh.Enabled&&pause.Enabled&&syncButton.Checked==before&&
                    prefs.AutoSync==was&&prefs.Resume.SetEquals(oldResume)&&!AutoSyncDue&&!DirectSyncDue,
                    "global pause locks automatic preference, timers and manual sync without editing resume set");
            }finally{state.DownloadsPaused=false;UpdateDownloadControls();}
            typeof(CheckBox).GetMethod("OnClick",flags)!.Invoke(syncButton,[EventArgs.Empty]);
            Application.DoEvents();
            DesktopTests.Check(syncButton.Checked!=before&&prefs.AutoSync==syncButton.Checked,
                "clicking the switch toggles it and writes the preference");
        }finally{
            prefs.AutoSync=was;prefs.Save();
            busy=wasBusy;working=wasWorking;directWorking=wasDirect;switchRunning=wasSwitch;
            Hide();
        }
    }
}
