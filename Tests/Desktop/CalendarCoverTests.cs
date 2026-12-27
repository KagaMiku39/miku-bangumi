// Run with -p:StartupObject=CalendarCoverTests. All fixtures are local.
static class CalendarCoverTests {
    [STAThread]
    static void Main(){
        ApplicationConfiguration.Initialize();
        Directory.SetCurrentDirectory(Directory.CreateTempSubdirectory("MikuCalendar-").FullName);
        const string path="i0.hdslb.com/bfs/new_dyn/0123456789abcdef0123456789abcdef.jpg";
        static string Row(string url,string title)=>$"<div class='div_date'><p class='imgep'>(全13话?)</p><img data-src='{url}'><td class='date_title_'>{title}</td></div>";
        var html="<td class='date2'>周三</td>"+Row("http://"+path,"冬季测试")+Row("https://"+path,"已有安全地址")+
            Row("http://example.org/"+path,"其他站点")+Row("http://"+path+"?foo=1","带参数");
        var entries=YucFeed.ParseSchedule(html,202601);
        DesktopTests.Check(entries.Count==4&&entries.All(x=>x.Day==3),"weekday and count preserved");
        DesktopTests.Check(entries.Take(2).All(x=>x.Cover=="https://"+path)&&entries.Skip(2).All(x=>x.Cover==""),
            "upgrade known CDN only, no unknown origin or query");
        DesktopTests.Check(CalendarGrid.EpisodeInfo("(全13话?) 22:00")=="预计全13集 22:00"&&
            CalendarGrid.EpisodeInfo("P1=12话 22:00")=="第 1 部分 12 集 · 总集数待定 22:00"&&
            CalendarGrid.EpisodeInfo("(全12话)")=="全12集"&&CalendarGrid.EpisodeInfo("P1=12话?")=="P1=12话?",
            "preserve estimates, part and unknown totals");
        using var host=new Form{Opacity=0,ShowInTaskbar=false};
        using var grid=new CalendarGrid{Dock=DockStyle.Fill};
        host.Controls.Add(grid);host.Show();
        var row=new Airing("yuc-202601-1","测试","https://i0.hdslb.com/invalid",3,"");
        grid.Bind([row]);grid.Refresh();Application.DoEvents();
        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var failed=(HashSet<string>)typeof(CalendarGrid).GetField("failed",flags)!.GetValue(grid)!;
        DesktopTests.Check(failed.Contains(row.Id),"rejected cover exposes retry");
        typeof(CalendarGrid).GetMethod("ShowActions",flags)!.Invoke(grid,[new Point(5,5),0]);
        var retry=grid.actions.Items.Cast<ToolStripItem>().Single(x=>x.Text=="重试封面");
        retry.PerformClick();grid.actions.Close();
        DesktopTests.Check(!failed.Contains(row.Id),"manual retry clears failure before next paint");
        grid.Bind([row with{Id="yuc-202604-1",Cover=""}],true);grid.Refresh();
        DesktopTests.Check(grid.Items.Single().Id=="yuc-202604-1"&&failed.Count==0,"change season releases old failures");
    }
}