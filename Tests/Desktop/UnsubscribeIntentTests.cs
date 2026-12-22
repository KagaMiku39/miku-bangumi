partial class Desk {
    internal void ExerciseUnsubscribeDirectIntentCleanup(){
        DirectStore.All.Clear();state.Jobs.Clear();state.DirectAddIntents.Clear();
        foreach(var (id,name) in new[]{("9101","清理目标"),("9102","保留订阅")}){
            DirectStore.All[id]=new(){Id=id,Title=name,Baseline=1};
        }
        string droppedHash=new('a',40),keptHash=new('b',40);
        var droppedRelease=new DirectRelease("NYAA","清理目标 第2集",droppedHash,"","",2,300,100,5);
        var keptRelease=new DirectRelease("NYAA","保留订阅 第2集",keptHash,"","",2,300,100,5);
        string droppedKey="9101-2",keptKey="9102-2";
        state.DirectAddIntents[droppedKey]=new(droppedKey,"9101","清理目标",droppedRelease,
            Path.Combine(Host.Root,Feed.FolderName("清理目标")),JobOrigin.AutoFollow,false,false,false,false,false);
        state.DirectAddIntents[keptKey]=new(keptKey,"9102","保留订阅",keptRelease,
            Path.Combine(Host.Root,Feed.FolderName("保留订阅")),JobOrigin.AutoFollow,false,false,false,false,false);
        prefs.LatestOnly.Add("9101");prefs.LatestOnly.Add("9102");
        prefs.ManualThrough["9101"]=5;prefs.ManualThrough["9102"]=7;
        prefs.Requested.Add(droppedKey);prefs.Requested.Add(keptKey);
        prefs.Save();
        state.Save();DirectStore.Save();
        ShowInTaskbar=false;Opacity=0;Show();Switch(true);SelectDay(-1);
        picked.Clear();picked.Add("9101");
        BeginInvoke((Action)(()=>{
            var dialog=OwnedForms.Single(x=>x.Text=="取消追番");
            var box=dialog.Controls.OfType<CheckBox>().Single();
            DesktopTests.Check(!box.Enabled&&box.Text.Contains("0 项"),"pending-only direct unsubscribe has no tracked job removal choice");
            dialog.Controls.OfType<SoftButton>().Single(x=>x.Text=="取消追番").PerformClick();
        }));
        Unsubscribe();
        for(int i=0;i<200&&working;i++){Application.DoEvents();Thread.Sleep(10);}
        var persisted=State.Read();
        DesktopTests.Check(!DirectStore.All.ContainsKey("9101")&&DirectStore.All.ContainsKey("9102")&&
            !state.DirectAddIntents.ContainsKey(droppedKey)&&state.DirectAddIntents.ContainsKey(keptKey)&&
            !persisted.DirectAddIntents.ContainsKey(droppedKey)&&persisted.DirectAddIntents.ContainsKey(keptKey),
            "direct unsubscribe clears only its pending intents and persists the cleanup");
        var keptPrefs=LibraryPrefs.Read();
        DesktopTests.Check(!prefs.LatestOnly.Contains("9101")&&prefs.LatestOnly.Contains("9102")&&
            !prefs.ManualThrough.ContainsKey("9101")&&prefs.ManualThrough["9102"]==7&&
            !prefs.Requested.Contains(droppedKey)&&prefs.Requested.Contains(keptKey)&&
            !keptPrefs.LatestOnly.Contains("9101")&&keptPrefs.LatestOnly.Contains("9102")&&
            !keptPrefs.ManualThrough.ContainsKey("9101")&&keptPrefs.ManualThrough["9102"]==7&&
            !keptPrefs.Requested.Contains(droppedKey)&&keptPrefs.Requested.Contains(keptKey),
            "direct unsubscribe clears only its follow preferences and persists them");
        Hide();
    }
    internal void ExerciseCalendarUnfollowDirectIntentCleanup(){
        DirectStore.All.Clear();state.Jobs.Clear();state.DirectAddIntents.Clear();
        foreach(var (id,name) in new[]{("9201","日历清理目标"),("9202","日历保留目标")}){
            DirectStore.All[id]=new(){Id=id,Title=name,Baseline=1};
        }
        string droppedHash=new('c',40),keptHash=new('d',40);
        var droppedRelease=new DirectRelease("NYAA","日历清理目标 第2集",droppedHash,"","",2,300,100,5);
        var keptRelease=new DirectRelease("NYAA","日历保留目标 第2集",keptHash,"","",2,300,100,5);
        string droppedKey="9201-2",keptKey="9202-2";
        state.DirectAddIntents[droppedKey]=new(droppedKey,"9201","日历清理目标",droppedRelease,
            Path.Combine(Host.Root,Feed.FolderName("日历清理目标")),JobOrigin.AutoFollow,false,false,false,false,false);
        state.DirectAddIntents[keptKey]=new(keptKey,"9202","日历保留目标",keptRelease,
            Path.Combine(Host.Root,Feed.FolderName("日历保留目标")),JobOrigin.AutoFollow,false,false,false,false,false);
        prefs.LatestOnly.Add("9201");prefs.LatestOnly.Add("9202");
        prefs.ManualThrough["9201"]=5;prefs.ManualThrough["9202"]=7;
        prefs.Requested.Add(droppedKey);prefs.Requested.Add(keptKey);
        prefs.Save();
        state.Save();DirectStore.Save();
        ShowInTaskbar=false;Opacity=0;Show();
        calendarGrid.ToggleFollow!(new Airing("calendar-test","日历清理目标","",1,""));
        Application.DoEvents();
        var persisted=State.Read();
        DesktopTests.Check(!DirectStore.All.ContainsKey("9201")&&DirectStore.All.ContainsKey("9202")&&
            !state.DirectAddIntents.ContainsKey(droppedKey)&&state.DirectAddIntents.ContainsKey(keptKey)&&
            !persisted.DirectAddIntents.ContainsKey(droppedKey)&&persisted.DirectAddIntents.ContainsKey(keptKey),
            "calendar unfollow clears only its pending intents and persists the cleanup");
        var keptPrefs=LibraryPrefs.Read();
        DesktopTests.Check(!prefs.LatestOnly.Contains("9201")&&prefs.LatestOnly.Contains("9202")&&
            !prefs.ManualThrough.ContainsKey("9201")&&prefs.ManualThrough["9202"]==7&&
            !prefs.Requested.Contains(droppedKey)&&prefs.Requested.Contains(keptKey)&&
            !keptPrefs.LatestOnly.Contains("9201")&&keptPrefs.LatestOnly.Contains("9202")&&
            !keptPrefs.ManualThrough.ContainsKey("9201")&&keptPrefs.ManualThrough["9202"]==7&&
            !keptPrefs.Requested.Contains(droppedKey)&&keptPrefs.Requested.Contains(keptKey),
            "calendar unfollow clears only its follow preferences and persists them");
        Hide();
    }
}
