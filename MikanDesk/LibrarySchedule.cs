partial class Desk {
    SoftButton seasonBox=null!;
    SoftButton dayBox=null!;
    static int Weekday(DateTime date)=>date.DayOfWeek==DayOfWeek.Sunday?7:(int)date.DayOfWeek;
    readonly Dictionary<int,Dictionary<string,Airing>> schedules=new();
    readonly Dictionary<string,Airing> latestSchedule=new();
    int shelfDay=Weekday(DateTime.Today),shelfSeason=Quarter(DateTime.Today);
    bool readingSchedule;
    string scheduleError="";
    CancellationTokenSource? seasonLoad;
    static int Quarter(DateTime date)=>date.Year*100+(date.Month-1)/3*3+1;
    void BuildSchedule(){
        seasonBox=Btn(SeasonText(shelfSeason),213,75,145,PickSeason);
        seasonBox.Height=32;seasonBox.Font=small;
        dayBox=Btn("",367,75,145,PickDay);
        dayBox.Font=small;dayBox.Height=32;
        shelfActions.Add(dayBox);
        foreach(var picker in new[]{seasonBox,dayBox})
            picker.MouseDown+=(_,_)=>{
                // If the dismissing click never produced a Click (e.g. the pointer
                // left the button), do not swallow the next deliberate click.
                if(dismissedBy==picker&&dismissedUp){dismissedBy=null;dismissedUp=false;}
            };
        readingSchedule=!testing&&prefs.MikanEnabled;
        MarkDay();MarkSeason();
        if(!testing)Shown+=(_,_)=>_=PrimeSchedule();
        VisibleChanged+=(_,_)=>{if(Visible){MarkDay();MarkSeason();}};
        FormClosed+=(_,_)=>{seasonLoad?.Cancel();seasonLoad?.Dispose();};
    }
    static string SeasonText(int key)=>key==0?"全部季度  ▾":$"{key/100} 年 {"冬春夏秋"[key%100/3]}季  ▾";
    void SelectSeason(int key){
        shelfSeason=key;
        seasonBox.Text=SeasonText(key);
        MarkSeason();
        _=ReadSchedule();
    }
    void MarkSeason(){
        if(seasonBox is null)return;
        bool open=seasonPopup?.Visible==true;
        seasonBox.BackColor=open?mint:soft;
        seasonBox.ForeColor=open?accent:ink;
    }
    ToolStripDropDown? seasonPopup,dayPopup;
    Control? dismissedBy;
    bool dismissedUp;
#pragma warning disable CS0649 // Assigned by the desktop test harness to avoid moving the real pointer.
    internal Func<Control,bool>? PickerPointerOver;
#pragma warning restore CS0649
    bool TogglePicker(Control button,ToolStripDropDown? current){
        if(dismissedBy==button){
            bool sameClick=dismissedUp;
            dismissedBy=null;dismissedUp=false;
            if(sameClick)return false;
        }
        if(current?.Visible==true){current.Close();return false;}
        seasonPopup?.Close();dayPopup?.Close();
        return true;
    }
    void PickerClosed(ToolStripDropDown menu,Control owner,ToolStripDropDownClosedEventArgs e){
        // A press outside the menu closes it before the owner's MouseUp and Click.
        // Keep the guard until that Click has been observed; clearing it in MouseUp
        // makes the same click reopen the picker (the flicker this class had before).
        bool pointerOver=PickerPointerOver?.Invoke(owner)??(owner.Visible&&
            owner.ClientRectangle.Contains(owner.PointToClient(Cursor.Position)));
        if(e.CloseReason==ToolStripDropDownCloseReason.AppClicked&&pointerOver){
            dismissedBy=owner;dismissedUp=false;
            void Seen(object? sender,MouseEventArgs args){
                owner.MouseUp-=Seen;
                if(dismissedBy==owner)dismissedUp=true;
            }
            owner.MouseUp+=Seen;
        }
        dayBox.ResetInteraction();seasonBox.ResetInteraction();
        MarkDay();MarkSeason();
        if(IsHandleCreated)BeginInvoke(menu.Dispose);
    }
    void PickSeason(){
        if(!TogglePicker(seasonBox,seasonPopup))return;
        int year=shelfSeason==0?DateTime.Today.Year:shelfSeason/100;
        int U(int value)=>LogicalToDeviceUnits(value);
        // The button panel again: a year row, the four seasons and the
        // all-quarters key. As a list of menu rows every entry wore a mark and
        // the panel's own shape was lost.
        var panel=new Panel{Size=new Size(U(242),U(181)),BackColor=paper,Font=Font};
        var menu=seasonPopup=new PickerStrip();
        menu.Items.Add(new ToolStripControlHost(panel){Margin=Padding.Empty,Padding=Padding.Empty,AutoSize=false,Size=panel.Size});
        void Choose(int key){menu.Close();SelectSeason(key);}
        var yearText=Say(panel,"",U(64),U(10),U(114),U(34),true);
        yearText.TextAlign=ContentAlignment.MiddleCenter;
        SoftButton Key(string text,int x,int y,int w,Action action){
            var b=Command(panel,text,U(x),U(y),U(w),action);b.Height=U(34);return b;
        }
        var previous=Key("‹",10,10,48,()=>{});
        var nextYear=Key("›",184,10,48,()=>{});
        var choices=new List<SoftButton>();
        for(int i=0;i<4;i++){
            int month=1+i*3;
            choices.Add(Key("冬春夏秋"[i]+"季",10+114*(i%2),52+42*(i/2),108,()=>Choose(year*100+month)));
            choices[i].SetQuarter(i,calendar:false);
        }
        var allQuarters=Key("全部季度",10,136,222,()=>Choose(0));
        void UpdateYear(){
            yearText.Text=year+" 年";
            previous.Enabled=year>2012;nextYear.Enabled=year<DateTime.Today.Year+1;
            for(int i=0;i<choices.Count;i++){
                bool on=year*100+1+3*i==shelfSeason;
                choices[i].BackColor=on?mint:soft;choices[i].ForeColor=on?accent:ink;
            }
            bool allOn=shelfSeason==0;
            allQuarters.BackColor=allOn?mint:soft;allQuarters.ForeColor=allOn?accent:ink;
        }
        previous.Click+=(_,_)=>{year--;UpdateYear();};
        nextYear.Click+=(_,_)=>{year++;UpdateYear();};
        UpdateYear();
        menu.Closed+=(_,e)=>{seasonPopup=null;PickerClosed(menu,seasonBox,e);};
        menu.Show(seasonBox,new Point(0,seasonBox.Height));
        MarkSeason();
    }
    // The quarter picker is a button panel again, so it needs its own shell: a
    // plain dropdown has square corners and paints a stock border around it.
    sealed class PickerStrip:ContextMenuStrip {
        public PickerStrip(){
            ShowImageMargin=false;ShowCheckMargin=false;Padding=Padding.Empty;
            BackColor=Night?paper:Color.FromArgb(246,251,251);
            ForeColor=Night?ink:Color.FromArgb(26,48,56);
            Opacity=1;
            Renderer=new TrayRenderer(Night);
        }
        protected override void OnSizeChanged(EventArgs e){
            base.OnSizeChanged(e);
            if(ClientSize.Width<2||ClientSize.Height<2)return;
            using var outline=TrayRenderer.Round(ClientRectangle,LogicalToDeviceUnits(14));
            var old=Region;Region=new Region(outline);old?.Dispose();
        }
    }
    static string DayText(int day)=>day<0?"全部星期":
        (day==Weekday(DateTime.Today)?"今天 · ":"")+CalendarGrid.Week[day];
    void RefreshDayLabel(){
        if(dayBox is null)return;
        if(dayBox.Text!=DayText(shelfDay)+"  ▾")MarkDay();
    }
    void MarkDay(){
        dayBox.Text=DayText(shelfDay)+"  ▾";
        bool open=dayPopup?.Visible==true;
        dayBox.BackColor=open?mint:soft;
        dayBox.ForeColor=open?accent:ink;
    }
    void SelectDay(int day){shelfDay=day;MarkDay();Render();}
    void PickDay(){
        if(!TogglePicker(dayBox,dayPopup))return;
        var menu=new TrayStrip();dayPopup=menu;
        foreach(int day in new[]{-1,1,2,3,4,5,6,7,0}){
            var item=new ToolStripMenuItem(DayText(day)){Checked=shelfDay==day,Tag=day};
            item.Click+=(_,_)=>SelectDay(day);
            menu.Items.Add(item);
        }
        menu.Closed+=(_,e)=>{dayPopup=null;PickerClosed(menu,dayBox,e);};
        menu.Show(dayBox,new Point(0,dayBox.Height));
        MarkDay();
    }
    void IndexSeason(int season,List<Airing> list){
        if(!testing)PosterSources.Prime(season,list);
        schedules[season]=list.ToDictionary(a=>a.Id);
        RefreshScheduleIndex();
    }
    void RefreshScheduleIndex(){
        latestSchedule.Clear();
        foreach(var key in schedules.Keys.OrderDescending())
            foreach(var a in schedules[key].Values)latestSchedule.TryAdd(a.Id,a);
        if(library)Render();
    }
    Airing? ScheduleOf(string id){
        if(DirectStore.All.TryGetValue(id,out var sub)&&(shelfSeason==0||sub.Season==0||shelfSeason==sub.Season))
            return new Airing(id,sub.Title,sub.Cover,Math.Clamp(sub.Day,0,7),sub.Updated);
        var found=shelfSeason==0?latestSchedule.GetValueOrDefault(id):schedules.GetValueOrDefault(shelfSeason)?.GetValueOrDefault(id);
        return found??(shelfSeason==0?YucFeed.Meta(id):null);
    }
    // Existing follows predate the display-only schedule time. Backfill it from
    // the calendar's public rows; never touch download/priority fields here.
    void BackfillDirectSchedule(IReadOnlyList<Airing> items){
        if(items.Count==0)return;
        string[] names=items.Select(a=>a.Name).ToArray();
        bool changed=false;
        foreach(var sub in DirectStore.All.Values.Where(s=>s.Updated.Length==0)){
            int hit=TitleMatch.Match(sub.Title,names,out _);
            if(hit<0||items[hit].Updated.Length==0)continue;
            sub.Updated=items[hit].Updated;changed=true;
        }
        if(changed)try{DirectStore.Save();}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    bool VisibleShow(string id,string name){
        var airing=ScheduleOf(id);
        return (shelfSeason==0||airing!=null)&&(shelfDay<0||airing?.Day==shelfDay)
            &&name.Contains(search.Text.Trim(),StringComparison.OrdinalIgnoreCase);
    }
    // Read only verified public season files. A series can air in several seasons.
    async Task PrimeSchedule(){
        if(!prefs.MikanEnabled)return;
        try{
            var cache=await Task.Run(Seasons.LocalIndex);
            if(IsDisposed)return;
            foreach(var (season,rows) in cache)schedules.TryAdd(season,rows.ToDictionary(a=>a.Id));
            if(schedules.TryGetValue(Quarter(DateTime.Today),out var today))PosterSources.Prime(Quarter(DateTime.Today),today.Values);
            RefreshScheduleIndex();
        }catch(IOException){}catch(UnauthorizedAccessException){}
        if(!IsDisposed&&(shelfSeason==0||shelfSeason==Quarter(DateTime.Today)))await ReadSchedule();
    }
    async Task ReadSchedule(){
        seasonLoad?.Cancel();seasonLoad?.Dispose();seasonLoad=new();
        var token=seasonLoad.Token;
        int season=shelfSeason==0?Quarter(DateTime.Today):shelfSeason;
        readingSchedule=true;scheduleError="";Render();
        if(testing||!prefs.MikanEnabled){readingSchedule=false;UpdateShelf();return;}
        try{
            var (rows,_)=await Task.Run(()=>Seasons.Read(season,token),token);
            if(!token.IsCancellationRequested&&!IsDisposed)IndexSeason(season,rows);
        }catch(OperationCanceledException) when(token.IsCancellationRequested){}
        catch(Exception){
            if(!schedules.ContainsKey(season))scheduleError="暂时无法读取蜜柑排期，切换季度可重试";
        }finally{
            if(!token.IsCancellationRequested&&!IsDisposed){readingSchedule=false;if(library)UpdateShelf();}
        }
    }
    string EmptyShelf(){
        if(!Linked&&state.Jobs.Count==0&&DirectStore.All.Count==0)return "还没有追番。点击下方按钮打开新番表，右键封面即可追番；\n最新集和后续更新会自动下载，想补旧集可用「计划下载」。";
        if(shelfSeason!=0||shelfDay>=0){
            if(prefs.MikanEnabled&&readingSchedule)return "正在读取蜜柑排期…";
            if(prefs.MikanEnabled&&scheduleError!="")return scheduleError;
            return shelfDay>=0?"这一天没有匹配的番剧，切换到「全部星期」查看其他番剧":"当前筛选下没有番剧";
        }
        return search.Text.Length>0?"没有匹配的番剧":Linked?"正在同步番剧…":"打开新番表，选择要追的番剧";
    }
}
