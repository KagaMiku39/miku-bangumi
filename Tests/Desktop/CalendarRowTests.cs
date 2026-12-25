using System.Runtime.InteropServices;

partial class Desk {
    // The calendar's season row shares its band with the download list's
    // filter tabs. A theme switch wakes the hidden part of the tree, so
    // those buttons have to be put away with the page, not only with the
    // panel that holds them.
    internal void ExerciseCalendarRowHidden(){
        const int GwlStyle=-16,WsVisible=0x10000000;
        bool Shown(Control c)=>c.IsHandleCreated&&(GetWindowLong(c.Handle,GwlStyle)&WsVisible)!=0;
        var page=currentPage;
        try{
            Switch(false);
            DesktopTests.Check(quarters.All(q=>!Shown(q))&&days.Values.All(d=>!Shown(d)),
                "the calendar's season row cannot paint over the download list");
            CalendarView();
            DesktopTests.Check(quarters.All(q=>Shown(q))&&days.Values.All(d=>Shown(d)),
                "the calendar's season row comes back with the calendar page");
        }finally{
            if(page==Page.Calendar)CalendarView();
            else if(page==Page.Library)Switch(true);
            else Switch(false);
        }
    }
    [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr window,int index);
}
