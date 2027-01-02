using System.Text;
using System.Reflection;

partial class Desk {
    internal void CheckArchive(){
        void Check(bool ok,string label)=>DesktopTests.Check(ok,"REQ-087 "+label);
        Task<byte[]> Page(string html)=>Task.FromResult(Encoding.UTF8.GetBytes(html));
        Task<byte[]> Missing(CancellationToken _)=>Task.FromException<byte[]>(new HttpRequestException("missing",null,System.Net.HttpStatusCode.NotFound));
        Task<byte[]> Fail(CancellationToken _)=>Task.FromException<byte[]>(new HttpRequestException("offline"));
        string Card(int i)=>$"""
            <section data-dayofweek="5"><li><img src="/images/Bangumi/201904/0d3305fe.jpg?width=400">
            <a href="/Home/Bangumi/{i}">番组 {i}</a><div class="yz-card__date">2026/11/22 更新</div></li></section>
            """;
        var lazy=Seasons.Parse(Card(5).Replace("<img src=","<img src=\"/loading.gif\" data-src="));
        Check(lazy.Single().Cover.EndsWith("0d3305fe.jpg"),"real lazy poster wins over placeholder");
        var six=string.Concat(Enumerable.Range(1,6).Select(Card));
        int count=0;
        Task<byte[]> Public(CancellationToken _){count++;return Page(six);}
        YucFeed.Schedule Read(int season,Func<CancellationToken,Task<byte[]>> yuc,Func<CancellationToken,Task<byte[]>> mikan,bool enabled=false){
            var t=Task.Run(()=>YucFeed.Read(season,default,withMikan:enabled,request:yuc,publicRequest:mikan));
            StreamPump(t);return t.GetAwaiter().GetResult();
        }
        Covers.MikanEnabled=false;
        Check(!Covers.PublicRoutes().Any()&&Covers.PublicRoutes(publicSchedule:true).Any(),"only public quarter routes when disabled");
        if(Environment.GetEnvironmentVariable("MIKU_LIVE_ARCHIVE")=="1"){
            foreach(int season in new[]{201407,202201}){
                var page=Task.Run(()=>YucFeed.Read(season,default)).GetAwaiter().GetResult();
                Check(page.Rows.Count>10&&!page.Offline,$"live {season} {page.Rows.Count} {page.Notice}");
                var row=page.Rows.First(a=>a.Cover!="");
                using var picture=Task.Run(()=>season==201407?Covers.Load(row.Id,row.Cover,publicSchedule:true):Covers.LoadYuc(row.Id,row.Cover)).GetAwaiter().GetResult();
                Console.WriteLine($"cover {season} {picture?.Width}x{picture?.Height}");
            }
        }
        var result=Read(202101,Missing,Public);
        Check(result.Rows.Count==6&&result.Rows[0] is {Day:5,Updated:"11/22",Cover:"/images/Bangumi/201904/0d3305fe.jpg"}&&
            result.Notice.Contains("蜜柑公共排期")&&!result.Offline,"404 fallback without extension");
        Check(Read(202104,Fail,Public,true).Rows.Count==6&&count==2,"network failure reuses single public request");
        Check(Read(202110,_=>Page(""),Public).Rows.Count==6,"200 empty fallback");
        Check(Read(202304,_=>Page("<html/>"),Public).Rows.Count==6,"unknown layout fallback");
        int attempts=0;
        var next=Read(202404,Missing,_=>Page(++attempts==1?" ":six));
        Check(next.Rows.Count==6&&attempts==2&&!next.Offline,"blank public route tries next before reporting empty");
        Check(Read(201701,Missing,_=>Page("\n")).Notice=="该季度暂无可用排期","empty season");
        Check(Read(202307,Fail,Fail).Notice.Contains("来源失败"),"both failed");
        Check(Read(202310,Missing,_=>Page("<html>broken</html>")).Notice.Contains("失败"),"truncated public page");
        Check(Seasons.Accept(8,10)&&!Seasons.Accept(7,10)&&!Seasons.Accept(0,0),"drop threshold");
        string file="calendar/mikan-202101.html";
        File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddDays(-1));
        var stale=Read(202101,Missing,_=>Page(Card(1)));
        Check(stale.Offline&&stale.Rows.Count==6&&stale.Notice.Contains("离线缓存")&&File.ReadAllText(file)==six,"public drop retains dated cache");
        Check(Read(202101,Missing,_=>Page("")).Offline&&File.ReadAllText(file)==six,"empty response cannot erase good cache");
        File.WriteAllText("calendar/mikan-201907.html",six);
        string cards=string.Concat(Enumerable.Range(1,6).Select(i=>$"<td class=\"title_main\"><p class=\"title_cn\">作品{i}</p></td><p class=\"broadcast\">1/5周三深夜</p>"));
        File.WriteAllText("calendar/yuc-201404.html",cards);
        File.SetLastWriteTimeUtc("calendar/yuc-201404.html",DateTime.UtcNow.AddDays(-1));
        var early=Task.Run(()=>YucFeed.Read(201404,default,publicRequest:Public)).GetAwaiter().GetResult();
        Check(early.Notice.Contains("蜜柑")&&early.Rows.First().Name=="番组 1","ignore pre-archive Yuc cache");
        Check(Read(202001,_=>Page(cards),Fail).Rows.Count==6,"primary wins");
        file="calendar/yuc-202001.html";
        File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddDays(-1));
        foreach(var partial in new[]{"",cards[..cards.IndexOf("</td>",StringComparison.Ordinal)]+"</td>"}){
            var cached=Read(202001,_=>Page(partial),Fail);
            Check(cached.Offline&&cached.Rows.Count==6&&cached.Notice.Contains("yuc.wiki")&&File.ReadAllText(file)==cards,"Yuc protects good cache");
        }
        using var cancelled=new CancellationTokenSource();
        cancelled.Cancel();
        try{Task.Run(()=>YucFeed.Read(201907,cancelled.Token)).GetAwaiter().GetResult();Check(false,"cancel");}
        catch(OperationCanceledException){Check(true,"cancel");}
        var archive=Environment.GetEnvironmentVariable("MIKU_ARCHIVE_FIXTURES");
        if(archive!=null){
            // Frozen metadata only, outside the checkout. Recheck counts when upstream edits a season.
            foreach(var (season,total,posters,weekday,first) in new[]{
                (201910,52,52,48,"星合之空"),(202001,51,50,45,"22/7"),(202107,40,40,34,"白砂水族馆"),
                (202201,45,45,37,"东京24区"),(202204,57,57,47,"群青幻想曲"),(202207,50,50,44,"契约之吻"),
                (202210,60,60,52,"永久少年"),(202301,62,62,56,"HIGH CARD"),(202407,65,65,57,"新 狼与香辛料"),
                (202610,76,76,71,"PSYREN 决战游戏"),(202701,78,78,75,"贤者大叔的 异世界生活日记")}){
                var rows=YucCalendar.Parse(File.ReadAllText(Path.Combine(archive,$"{season}.html")),season);
                Check(rows.Count==total&&rows.Count(a=>a.Cover!="")==posters&&rows.Count(a=>a.Day>0)==weekday&&
                    rows[0].Title==first&&rows[0].Updated.Length>0,$"frozen {season}");
            }
            foreach(int year in new[]{2014,2019}){
                string real=File.ReadAllText(Path.Combine(archive,$"m{year}.html"));
                var live=Read(year==2014?201401:201910,Missing,_=>Page(real));
                Check(live.Rows.Count>15&&live.Rows.Any(a=>a.Cover!=""&&a.Day>0),$"public {year} {live.Rows.Count}");
            }
            File.Copy(Path.Combine(archive,"m2019.html"),"calendar/mikan-201907.html",true);
            File.Copy(Path.Combine(archive,"201910.html"),"calendar/yuc-201910.html",true);
        }else File.WriteAllText("calendar/yuc-201910.html",cards);
        prefs.MikanEnabled=false;
        ShowInTaskbar=false;Opacity=0;Show();CalendarView();Application.DoEvents();
        var label=calendarPanel.Controls.OfType<Label>().Single(l=>l.Name=="calendarSourceNotice");
        var retry=calendarPanel.Controls.OfType<SoftButton>().Single(b=>b.Text=="重试");
        Check(CalendarGrid.ScheduleText("P1=12话 21:00")=="第1部分 · 12话 21:00"&&
            CalendarGrid.ScheduleText("SP1=12话 P2=12话")=="SP1=12话 第2部分 · 12话","part count presentation");
        var context=new WindowsFormsSynchronizationContext();
        void LoadSeason(int month){
            var previous=SynchronizationContext.Current;
            try{
                SynchronizationContext.SetSynchronizationContext(context);
                StreamPump(reloadCalendar!(new DateTime(2019,month,1)));
            }finally{SynchronizationContext.SetSynchronizationContext(previous);}
            Application.DoEvents();
        }
        foreach(bool dark in new[]{false,true}){
            SetTheme(dark);ClientSize=LogicalToDeviceUnits(new Size(930,548));Application.DoEvents();
            string original=Directory.GetCurrentDirectory();
            try{
                Directory.SetCurrentDirectory(Directory.CreateDirectory("blocked-"+dark).FullName);
                File.WriteAllText("calendar","fixture");
                LoadSeason(10);
            }finally{Directory.SetCurrentDirectory(original);}
            Check(retry.Visible&&label.Text==YucFeed.FailedNotice&&label.Right<=retry.Left&&
                retry.Bottom<=calendarGrid.Top&&calendarGrid.Items.Count==0,"failure offers adjacent retry");
            Shot("failure");
            calendarQuery.Text="no-match";
            var prior=SynchronizationContext.Current;
            try{SynchronizationContext.SetSynchronizationContext(null);retry.PerformClick();}
            finally{SynchronizationContext.SetSynchronizationContext(prior);}
            Check(!retry.Visible&&label.Text.Contains("正在读取"),"retry enters loading state");
            var wait=System.Diagnostics.Stopwatch.StartNew();
            while(label.Visible&&wait.ElapsedMilliseconds<5000){Application.DoEvents();Thread.Sleep(5);}
            Check(!label.Visible&&calendarGrid.EmptyHint.Contains("筛选")&&calendarQuery.Text=="no-match","retry preserves filter");
            calendarQuery.Clear();
            Check(calendarGrid.Items.Count>0&&calendarGrid.EmptyHint=="","retry recovers requested season");
            LoadSeason(7);
            Check(label.Visible&&label.Text.Contains("可能不完整")&&label.Bottom<=calendarGrid.Top&&
                label.Top>days.Values.Max(b=>b.Bottom)&&label.PreferredWidth<=label.Width&&calendarGrid.Items.Count>0,"fallback visible at minimum width");
            var band=label.Bounds;
            calendarGrid.AutoScrollPosition=new Point(0,calendarGrid.Height);
            Application.DoEvents();
            Check(label.Visible&&label.Bounds==band&&label.PreferredHeight<=label.Height&&label.ForeColor!=label.BackColor&&
                (archive==null||calendarGrid.AutoScrollPosition.Y<0),"scroll keeps source band visible");
            calendarQuery.Text="no-match-087";Check(calendarGrid.Items.Count==0,"filter");
            typeof(TextBox).GetMethod("OnKeyDown",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(calendarQuery,[new KeyEventArgs(Keys.Escape)]);
            Check(calendarGrid.Items.Count>0&&label.Visible,"escape restores quarter");
            Shot("mikan");
            LoadSeason(10);
            Check(!label.Visible&&calendarGrid.Items.Count==(archive==null?6:52),"switch to original Yuc season");
            Check(calendarInfo.Text.Contains("yuc.wiki"),"primary source visible");
            Shot("yuc");
            void Shot(string kind){
                var actions=calendarPanel.Controls.OfType<SoftButton>().Where(b=>b.Text is "搜索历季" or "今日与近期特别篇").ToArray();
                Check(actions.Length==2&&actions.All(b=>b.Visible&&b.Top>=calendarGrid.Bottom&&
                    TextRenderer.MeasureText(b.Text,b.Font).Width<b.Width),"history actions outside scrolling grid "+kind);
                if(kind=="yuc"){
                    calendarGrid.AutoScrollPosition=Point.Empty;
                    Application.DoEvents();
                    Check(calendarGrid.AutoScrollPosition.Y==0&&calendarGrid.Top>days.Values.Max(b=>b.Bottom),"first row starts below filters");
                    using var top=new Bitmap(Width,Height);
                    DrawToBitmap(top,new Rectangle(Point.Empty,Size));
                    top.Save($"top-{dark}.png",System.Drawing.Imaging.ImageFormat.Png);
                }
                calendarGrid.AutoScrollPosition=new Point(0,calendarGrid.AutoScrollMinSize.Height);
                Application.DoEvents();
                Check(calendarGrid.AutoScrollMinSize.Height+calendarGrid.AutoScrollPosition.Y<=calendarGrid.ClientSize.Height,
                    "last row above history actions "+kind);
                using var frame=new Bitmap(Width,Height);
                DrawToBitmap(frame,new Rectangle(Point.Empty,Size));
                frame.Save($"{kind}-{dark}.png",System.Drawing.Imaging.ImageFormat.Png);
                Console.WriteLine($"DPI {DeviceDpi} frame {Width}x{Height}");
            }
        }
        Hide();
    }
}
