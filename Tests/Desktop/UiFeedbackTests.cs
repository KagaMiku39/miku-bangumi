using System.Reflection;

partial class Desk {
    internal void ExercisePickerFeedback(){
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        ShowInTaskbar=false;Opacity=0;Show();Switch(true);Application.DoEvents();
        int today=Weekday(DateTime.Today);
        DesktopTests.Check(shelfDay==today&&dayBox.Text==DayText(today)+"  ▾"&&
            dayBox.BackColor==soft&&dayBox.ForeColor==accent,
            "closed weekday filter keeps neutral fill while marking the active filter in text");
        PickDay();Application.DoEvents();
        DesktopTests.Check(dayPopup?.Visible==true&&dayBox.BackColor==mint&&dayBox.ForeColor==accent,
            "open weekday picker highlights its trigger only while open");
        var chosen=dayPopup!.Items.OfType<ToolStripMenuItem>().Single(i=>i.Text=="周三");
        using(var menuShot=new Bitmap(dayPopup.Width,dayPopup.Height)){
            dayPopup.DrawToBitmap(menuShot,dayPopup.ClientRectangle);
            var active=dayPopup.Items.OfType<ToolStripMenuItem>().Single(i=>i.Checked);
            var quiet=dayPopup.Items.OfType<ToolStripMenuItem>().First(i=>!i.Checked);
            int x=active.Bounds.Right-dayPopup.LogicalToDeviceUnits(12);
            var activePixel=menuShot.GetPixel(x,active.Bounds.Top+active.Height/2);
            var quietPixel=menuShot.GetPixel(x,quiet.Bounds.Top+quiet.Height/2);
            DesktopTests.Check(activePixel.ToArgb()==mint.ToArgb()&&quietPixel.ToArgb()!=activePixel.ToArgb(),
                "expanded weekday menu keeps its checked row on the selected fill");
        }
        chosen.PerformClick();Application.DoEvents();
        DesktopTests.Check(shelfDay==3&&dayPopup==null&&dayBox.Text=="周三  ▾"&&
            dayBox.BackColor==soft&&dayBox.ForeColor==accent,
            "choosing a weekday commits the filter and removes the selected fill from the closed trigger");
        PickDay();Application.DoEvents();
        var popup=dayPopup??throw new InvalidDataException("weekday popup missing");
        var pointerHook=PickerPointerOver;
        PickerPointerOver=_=>true;
        try{
            popup.Close(ToolStripDropDownCloseReason.AppClicked);Application.DoEvents();
            DesktopTests.Check(dismissedBy==dayBox&&!dismissedUp,
                "outside dismissal arms the weekday picker click guard");
            DesktopTests.Check(dayPopup==null&&dayBox.BackColor==soft&&
                dayBox.BackColor!=mint,
                "outside dismissal closes the weekday popup without leaving a selected-looking trigger");
            // Real WinForms order: the dismiss closes the menu, then the owning button
            // receives MouseUp (clearing its pressed state) and Click (our toggle handler).
            typeof(SoftButton).GetMethod("OnMouseUp",flags)!.Invoke(dayBox,
                [new MouseEventArgs(MouseButtons.Left,1,dayBox.Width/2,dayBox.Height/2,0)]);
            DesktopTests.Check(dismissedBy==dayBox&&dismissedUp,
                "the dismissed picker waits for the owning button click before releasing its guard");
            dayBox.PerformClick();Application.DoEvents();
            DesktopTests.Check(dayPopup==null,
                "the click that dismisses an open weekday picker does not reopen it and flicker");
            PickDay();Application.DoEvents();
            popup=dayPopup??throw new InvalidDataException("weekday popup missing after guarded click");
            popup.Close(ToolStripDropDownCloseReason.AppClicked);Application.DoEvents();
            dayBox.PerformClick();Application.DoEvents();
            DesktopTests.Check(dayPopup?.Visible==true,
                "after the dismiss click the next deliberate weekday click opens the picker again");
            dayPopup?.Close(ToolStripDropDownCloseReason.CloseCalled);Application.DoEvents();
            PickSeason();PickSeason();Application.DoEvents();
            DesktopTests.Check(seasonPopup==null,"second quarter click still closes without reopening");
        }finally{
            PickerPointerOver=pointerHook;
            dayPopup?.Close(ToolStripDropDownCloseReason.CloseCalled);seasonPopup?.Close(ToolStripDropDownCloseReason.CloseCalled);
            Application.DoEvents();Hide();
        }
    }

    internal void ExerciseRecordSelection(){
        ShowInTaskbar=false;Opacity=0;Show();Switch(true);Application.DoEvents();
        string? opened=null;
        RecordLauncher=path=>opened=path;
        try{
            DesktopTests.Check(recordButton.BackColor==soft&&recordButton.ForeColor==ink,
                "sync record command starts without a selected fill");
            recordButton.PerformClick();Application.DoEvents();
            DesktopTests.Check(opened==Path.GetFullPath("同步记录.txt"),
                "record command opens the sync record file");
            DesktopTests.Check(recordActive&&recordButton.BackColor==aqua&&recordButton.ForeColor==Color.White,
                "opening the task record gives the command the selected color");
            Switch(false);Application.DoEvents();
            DesktopTests.Check(!recordActive&&recordButton.BackColor==soft&&recordButton.ForeColor==ink,
                "switching to Downloads clears the task-record selection");
            recordButton.PerformClick();Application.DoEvents();
            navigation[1].PerformClick();Application.DoEvents();
            DesktopTests.Check(!recordActive&&library&&shelf.Visible&&!jobs.Visible,
                "clicking a navigation tab clears the task-record selection");
        }finally{RecordLauncher=null;Hide();}
    }
}
