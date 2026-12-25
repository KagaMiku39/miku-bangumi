using System.Reflection;

partial class Desk {
    // The sidebar switch turns the clock's automatic paths off without touching
    // the manual 同步 button.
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
            DesktopTests.Check(off==on,"the manual 同步 button is not disabled by the switch");
            prefs.AutoSync=was;
            bool before=syncButton.Checked;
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