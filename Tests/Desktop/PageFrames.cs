using System.Diagnostics;
partial class Desk {
    // Half-resolution, fixed dark theme. Ignore the caption, sidebar and
    // individual white glyphs. Scan after recording to keep capture cadence.
    static void CheckDarkPageFrames(List<long> frames){
        int flashes=0;
        foreach(var ms in frames){
            using var image=new Bitmap($"frame-{ms:0000}.bmp");
            bool White(int x,int y){
                var c=image.GetPixel(x,y);
                return c.R>225&&c.G>225&&c.B>225;
            }
            bool found=false;
            // A light native scrollbar can be narrower than the block probe.
            for(int x=image.Width/5;x<image.Width;x+=4){
                if(!White(x,image.Height/2))continue;
                if(Enumerable.Range(-6,13).All(i=>White(x,image.Height/2+8*i))){
                    Console.WriteLine($"white strip at {ms}ms x={x}");
                    flashes++;found=true;break;
                }
            }
            for(int y=image.Height/6;y+12<image.Height&&!found;y+=12)
                for(int x=image.Width/5;x+12<image.Width;x+=12)
                    if(White(x,y)&&White(x+12,y)&&White(x,y+12)&&White(x+12,y+12)&&White(x+6,y+6)){
                        Console.WriteLine($"white patch at {ms}ms x={x} y={y}");
                        flashes++;found=true;break;
                    }
        }
        DesktopTests.Check(frames.Count>0,"captured page transitions");
        DesktopTests.Check(flashes==0,$"dark navigation white frames={flashes}");
    }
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
                    if(!Motion.Reduced())DesktopTests.Check(fade is {Visible:true},"page snapshot shown");
                    Console.WriteLine($"page {page} click={start} return={sw.ElapsedMilliseconds} overlappingChanges={overlaps}");
                }
            }
            await Task.Delay(400);
            DesktopTests.Check(overlaps==0,"shared page controls never visible at the same time");
            DesktopTests.Check(home&&calendarPanel.Visible&&!jobs.Visible&&!shelf.Visible&&fade==null&&OrphanCount(this)==0,
                "last page wins after rapid navigation");
            bool active=ContainsFocus;
            bool focused=calendarQuery.Focus();
            Console.WriteLine($"input active={active} focus={focused} enabled={calendarQuery.Enabled}");
            PostMessageW(calendarQuery.Handle,0x0102,(IntPtr)'星',1);
            await Task.Delay(150);
            // A different desktop window can take focus during recording.
            Console.WriteLine($"input delivered={calendarQuery.Text=="星"} active={ContainsFocus} focus={calendarQuery.Focused}");
            DesktopTests.Check(calendarQuery.CanFocus&&calendarQuery.Text=="星"&&
                (!ContainsFocus||calendarQuery.Focused),"last page accepts keyboard input");
        }finally{foreach(var control in observed)control.VisibleChanged-=Observe;}
    }
}
