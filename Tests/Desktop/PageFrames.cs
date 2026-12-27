using System.Diagnostics;
partial class Desk {
    async Task ExercisePageFrames(){
        int overlaps=0;
        void Observe(object? sender,EventArgs e){
            if(quarters.Any(c=>c.Visible)&&filters.Any(c=>c.Visible)||
               shelfActions.Any(c=>c.Visible)&&jobActions.Any(c=>c.Visible)||
               jobs.Visible&&shelf.Visible)overlaps++;
        }
        var observed=quarters.Cast<Control>().Concat(filters).Concat(shelfActions).Concat(jobActions).Append(jobs).Append(shelf).ToArray();
        foreach(var control in observed)control.VisibleChanged+=Observe;
        var sw=Stopwatch.StartNew();
        try{
            foreach(var delay in new[]{520,80}){
                foreach(var page in new[]{Page.Library,Page.Downloads,Page.Calendar,Page.Downloads,Page.Library,Page.Calendar}){
                    await Task.Delay(delay);
                    long start=sw.ElapsedMilliseconds;
                    navigation[(int)page].PerformClick();
                    Console.WriteLine($"page {page} click={start} return={sw.ElapsedMilliseconds} overlappingChanges={overlaps}");
                }
            }
            await Task.Delay(400);
            DesktopTests.Check(overlaps==0,"shared page controls never visible at the same time");
            DesktopTests.Check(home&&calendarPanel.Visible&&!jobs.Visible&&!shelf.Visible&&fade==null&&OrphanCount(this)==0,
                "last page wins after rapid navigation");
        }finally{foreach(var control in observed)control.VisibleChanged-=Observe;}
    }
}
