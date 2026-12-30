using System.Reflection;

partial class Desk {
    internal void ExercisePickerFeedback(){
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        ShowInTaskbar=false;Opacity=0;Show();Switch(true);Application.DoEvents();
        // A popup opened on an inactive fixture closes on AppFocusChange before its first check.
        Activate();dayBox.Focus();Application.DoEvents();
        int today=Weekday(DateTime.Today);
        DesktopTests.Check(shelfDay==today&&dayBox.Text==DayText(today)+"  ▾"&&
            dayBox.BackColor==soft&&dayBox.ForeColor==ink,
            "closed weekday filter stays neutral when the picker is not expanded");
        PickDay();Application.DoEvents();
        DesktopTests.Check(dayPopup?.Visible==true&&dayBox.BackColor==mint&&dayBox.ForeColor==accent,
            "open weekday picker highlights its trigger only while open");
        // Select by stable tag: on Wednesdays the label is "今天 · 周三", not "周三".
        var chosen=dayPopup!.Items.OfType<ToolStripMenuItem>().Single(i=>i.Tag is int day&&day==3);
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
            // The picker is a button panel again, so its state lives on the keys.
            SoftButton[] keys()=>((Panel)((ToolStripControlHost)seasonPopup!.Items[0]).Control).Controls.OfType<SoftButton>().ToArray();
            static bool On(SoftButton b)=>b.BackColor==mint&&b.ForeColor==accent;
            string[] labels=["冬季 1–3月","春季 4–6月","夏季 7–9月","秋季 10–12月"];
            DesktopTests.Check(labels.All(label=>keys().Count(b=>b.AccessibleName==label&&b.Text==label[..2])==1),
                "library season picker keeps its month range");
            string[] starts=["冬季 一月","春季 四月","夏季 七月","秋季 十月"];
            DesktopTests.Check(starts.SequenceEqual(quarters.Select(b=>b.AccessibleName))&&
                quarters.Select(b=>b.Text).SequenceEqual(starts.Select(label=>label[..2])),
                "calendar announces the season and its opening month in order");
            var all=keys().Single(b=>b.Text=="全部季度");
            DesktopTests.Check(On(all)&&all.AccessibleName?.Contains("月")!=true&&keys().Where(b=>b!=all).All(b=>!On(b)),
                "expanded quarter picker marks 全部季度 when it is the active filter");
            int year=DateTime.Today.Year;
            keys().Single(b=>b.Text=="‹").PerformClick();
            var autumn=keys().Single(b=>b.AccessibleName=="秋季 10–12月");
            autumn.PerformClick();Application.DoEvents();
            DesktopTests.Check(shelfSeason==(year-1)*100+10&&seasonBox.Text==$"{year-1} 年 秋季  ▾"&&
                seasonPopup==null&&seasonBox.BackColor==soft&&seasonBox.ForeColor==ink,
                "choosing a quarter commits it and closes the picker without leaving a selected-looking trigger");
            PickSeason();Application.DoEvents();
            all=keys().Single(b=>b.Text=="全部季度");
            autumn=keys().Single(b=>b.Text=="秋季");
            DesktopTests.Check(!On(all)&&On(autumn),
                "the chosen quarter key is marked and 全部季度 is not");
            keys().Single(b=>b.Text=="›").PerformClick();
            DesktopTests.Check(!On(autumn)&&!On(all),"browsing another year clears the previous year's highlight");
            keys().Single(b=>b.AccessibleName=="冬季 1–3月").PerformClick();Application.DoEvents();
            DesktopTests.Check(shelfSeason==year*100+1&&seasonBox.Text==$"{year} 年 冬季  ▾",
                "next winter uses the January filter and a short closed label");
            PickSeason();Application.DoEvents();
            all=keys().Single(b=>b.Text=="全部季度");
            all.PerformClick();Application.DoEvents();
            DesktopTests.Check(shelfSeason==0&&seasonBox.Text=="全部季度  ▾"&&seasonPopup==null&&
                seasonBox.BackColor==soft,
                "choosing 全部季度 restores the all-quarters filter and neutral closed trigger");
            PickSeason();Application.DoEvents();
            all=keys().Single(b=>b.Text=="全部季度");
            DesktopTests.Check(On(all),"reopened all-quarters picker shows 全部季度 selected again");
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
