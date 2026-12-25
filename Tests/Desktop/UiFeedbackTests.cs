using System.Reflection;

partial class Desk {
    // A button pane is a two-stop gradient around its fill, so a painted
    // sample is never the exact colour. Compare with a small slack.
    static bool NearFill(Color a,Color b)=>Math.Abs(a.R-b.R)<=8&&Math.Abs(a.G-b.G)<=8&&Math.Abs(a.B-b.B)<=8;
    internal void ExercisePickerFeedback(){
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        ShowInTaskbar=false;Opacity=0;Show();Switch(true);Application.DoEvents();
        int today=Weekday(DateTime.Today);
        DesktopTests.Check(shelfDay==today&&dayBox.Text==DayText(today)+"  ▾"&&
            dayBox.BackColor==soft&&dayBox.ForeColor==ink,
            "closed weekday filter stays neutral when the picker is not expanded");
        PickDay();Application.DoEvents();
        DesktopTests.Check(dayPopup?.Visible==true&&dayBox.BackColor==mint&&dayBox.ForeColor==accent,
            "open weekday picker highlights its trigger only while open");
        // The weekday picker is now the same button panel as the quarter
        // picker, so the rows are buttons and not native menu items.
        // Select by stable tag: on Wednesdays the label is "今天 · 周三", not "周三".
        var host=dayPopup!.Items.OfType<ToolStripControlHost>().Single();
        var buttons=host.Control!.Controls.OfType<SoftButton>().ToArray();
        var chosen=buttons.Single(b=>b.Tag is int day&&day==3);
        using(var menuShot=new Bitmap(host.Width,host.Height)){
            host.Control.DrawToBitmap(menuShot,host.Control.ClientRectangle);
            var active=buttons.Single(b=>b.BackColor==mint);
            var quiet=buttons.First(b=>b.BackColor!=mint);
            // Below the centred label, so the sample is fill and not ink.
            var activePixel=menuShot.GetPixel(active.Left+active.Width/2,active.Bottom-LogicalToDeviceUnits(6));
            var quietPixel=menuShot.GetPixel(quiet.Left+quiet.Width/2,quiet.Bottom-LogicalToDeviceUnits(6));
            DesktopTests.Check(NearFill(activePixel,mint)&&!NearFill(quietPixel,activePixel),
                "expanded weekday picker keeps its chosen button on the selected fill");
        }
        chosen.PerformClick();Application.DoEvents();
        DesktopTests.Check(shelfDay==3&&dayPopup==null&&dayBox.Text==DayText(3)+"  ▾"&&
            dayBox.BackColor==soft&&dayBox.ForeColor==ink,
            "choosing a weekday commits the filter and removes both fill and accent from the closed trigger");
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

    internal void ExerciseSeasonPickerFeedback(){
        ShowInTaskbar=false;Opacity=0;Show();Switch(true);Application.DoEvents();
        try{
            SelectSeason(0);Application.DoEvents();
            PickSeason();Application.DoEvents();
            DesktopTests.Check(seasonPopup?.Visible==true&&seasonBox.BackColor==mint&&seasonBox.ForeColor==accent,
                "open quarter picker highlights its trigger only while open");
            var panel=((ToolStripControlHost)seasonPopup!.Items[0]).Control;
            SoftButton[] choices()=>panel.Controls.OfType<SoftButton>().ToArray();
            var all=choices().Single(b=>b.Text=="全部季度");
            DesktopTests.Check(all.BackColor==mint&&all.ForeColor==accent&&
                choices().Where(b=>b!=all).All(b=>b.BackColor==soft&&b.ForeColor==ink),
                "expanded quarter picker highlights 全部季度 when it is the active filter");
            var autumn=choices().Single(b=>b.Text=="秋季");
            autumn.PerformClick();Application.DoEvents();
            DesktopTests.Check(shelfSeason>0&&seasonPopup==null&&seasonBox.BackColor==soft&&seasonBox.ForeColor==ink,
                "choosing a quarter commits it and closes the picker without leaving a selected-looking trigger");
            PickSeason();Application.DoEvents();
            panel=((ToolStripControlHost)seasonPopup!.Items[0]).Control;
            all=choices().Single(b=>b.Text=="全部季度");
            autumn=choices().Single(b=>b.Text=="秋季");
            DesktopTests.Check(all.BackColor==soft&&autumn.BackColor==mint&&autumn.ForeColor==accent,
                "the checked quarter row is highlighted and 全部季度 is not");
            all.PerformClick();Application.DoEvents();
            DesktopTests.Check(shelfSeason==0&&seasonBox.Text=="全部季度  ▾"&&seasonPopup==null&&
                seasonBox.BackColor==soft,
                "choosing 全部季度 restores the all-quarters filter and neutral closed trigger");
            PickSeason();Application.DoEvents();
            panel=((ToolStripControlHost)seasonPopup!.Items[0]).Control;
            all=panel.Controls.OfType<SoftButton>().Single(b=>b.Text=="全部季度");
            DesktopTests.Check(all.BackColor==mint,
                "reopened all-quarters picker shows 全部季度 selected again");
        }finally{
            seasonPopup?.Close(ToolStripDropDownCloseReason.CloseCalled);Application.DoEvents();
            SelectSeason(0);Hide();
        }
    }

    internal void ExerciseScheduleTimeDisplay(){
        ShowInTaskbar=false;Opacity=0;Show();Switch(true);Application.DoEvents();
        string id="timeprobe";
        var sub=new DirectSubscription{
            Id=id,Title="排期时间测试番",Query="排期时间测试番",Season=Quarter(DateTime.Today),
            Day=2,Updated="10/6 20:55",Baseline=1};
        try{
            SelectSeason(Quarter(DateTime.Today));Application.DoEvents();
            SelectDay(-1);Application.DoEvents();
            DirectStore.All[id]=sub;UpdateShelf();Application.DoEvents();
            var card=shelf.Controls.OfType<Poster>().SingleOrDefault(p=>p.Id==id);
            DesktopTests.Check(card!=null&&card.Info.StartsWith("周二 20:55 · "),
                "library card shows the saved schedule weekday and clock as a schedule hint");
            sub.Updated="";UpdateShelf();
            BackfillDirectSchedule([new Airing("yuc-probe","排期时间测试番","",2,"10/6 20:55")]);
            DesktopTests.Check(sub.Updated=="10/6 20:55","legacy direct follow backfills its schedule time from calendar rows");
            UpdateShelf();Application.DoEvents();
            card=shelf.Controls.OfType<Poster>().SingleOrDefault(p=>p.Id==id);
            DesktopTests.Check(card!=null&&card.Info.StartsWith("周二 20:55 · "),
                "backfilled schedule time appears on the existing library card");
        }finally{
            DirectStore.All.Remove(id);UpdateShelf();Application.DoEvents();Hide();
        }
    }
}
