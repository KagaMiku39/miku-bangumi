partial class Desk {
    internal void ExerciseDayLabelRefresh(){
        int today=Weekday(DateTime.Today);
        int yesterday=Weekday(DateTime.Today.AddDays(-1));
        ShowInTaskbar=false;Opacity=0;Show();Switch(true);
        SelectDay(today);
        dayBox.Text=DayText(yesterday)+"  ▾";
        UpdateShelf();
        DesktopTests.Check(dayBox.Text==DayText(today)+"  ▾"&&dayBox.Text.Contains("今天"),
            "shelf refresh restores the current-day label after stale day text");
        dayBox.Text="昨天残留";
        UpdateShelf();
        DesktopTests.Check(dayBox.Text==DayText(shelfDay)+"  ▾","shelf refresh repairs any stale weekday label");
        Hide();
    }
}
