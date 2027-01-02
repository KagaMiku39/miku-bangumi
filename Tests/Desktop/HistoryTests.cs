partial class Desk {
    internal void CheckHistory(){
        if(Environment.GetEnvironmentVariable("MIKU_ARCHIVE_FIXTURES") is string archive){
            Directory.CreateDirectory("calendar");
            foreach(int season in new[]{202407,202610,202701})
                File.Copy(Path.Combine(archive,$"{season}.html"),$"calendar/yuc-{season}.html");
            var local=HistoryHit.Local([],202701,"抚物语",default);
            DesktopTests.Check(local.Rows.Any(x=>x.When.StartsWith("2024/07")),"cached Yuc summer chapter");
            DesktopTests.Check(HistoryHit.Local([],202701,"业物语",default).Rows.Count==0,"Yuc has no winter or autumn special");
        }
        Show();Application.DoEvents();
        using var history=new HistoryForm(this,()=>[],()=>202407);
        history.Show(this);
        HistoryChecks(history);
    }
    void HistoryChecks(HistoryForm form){
        var today=new DateOnly(2027,1,2);
        using var doc=System.Text.Json.JsonDocument.Parse("""
        [
        {"id":475354,"type":2,"name_cn":"物语系列 外传季&怪物季","date":"2024-07-06"},
        {"id":567936,"type":2,"name_cn":"物语系列 外传季&怪物季：业物语 火怜逢我","date":"2026-12-31"},
        {"id":1671,"type":2,"name_cn":"化物语","date":"2009-07-03"},
        {"id":184525,"type":1,"name_cn":"抚物语","date":"2016-01-01"},
        {"id":9,"type":2,"name_cn":"未来","date":"2027-01-03"},
        {"id":10,"type":2,"name_cn":"新作"},
        {"id":11,"type":2,"name_cn":"无关","date":"2025-03-18"}
        ]
        """);
        HistoryHit[] Hits(string query)=>HistoryHit.Subjects(doc.RootElement,query,today).ToArray();
        foreach(var (key,n) in new[]{("物语系列",2),("物语",3),("业物语",1),("抚物语",1),("化物语",1),
            ("Bakemonogatari",1),("Off & Monster Season",1),("未来",0),("找不到",0)})
            DesktopTests.Check(Hits(key).Length==n,"history relevance "+key);
        DesktopTests.Check(Hits("撫物語").Single().Id=="bgm-475354"&&Hits("").Single().Id=="bgm-567936"&&
            Hits("新作").Single().When=="未定档","chapter relation, recent across years and unknown date");
        string item="<item><title>[示例字幕组] 抚物语 01 "+new string('长',90)+"</title><torrent><pubDate>2024-07-13T22:00:00+08:00</pubDate></torrent></item>";
        var rss=HistoryHit.Releases(System.Text.Encoding.UTF8.GetBytes("<rss><channel>"+string.Concat(Enumerable.Repeat(item,100))+"</channel></rss>"));
        DesktopTests.Check(rss.Rows.Single().When.Contains("2024")&&rss.Notice.Contains("100"),"public RSS date, dedup and cap");
        form.Search("业物语",false);
        form.Search("",false);
        Application.DoEvents();
        var grid=form.Controls.OfType<DataGridView>().Single();
        DesktopTests.Check(grid.Rows.Count==0,"empty query cancels earlier search");
        var initial=Night;
        foreach(bool dark in new[]{false,true}){
            SetTheme(dark);
            using var preview=new HistoryForm(this,()=>[],()=>202407);
            preview.Show(this);
            if(dark)preview.Size=preview.MinimumSize;
            preview.Controls.OfType<TextBox>().Single(x=>!x.ReadOnly).Text="抚物语";
            preview.Display([new([new("a","Yuc 排期","愚物语&抚物语","2024/07 季度","周六")]),new([..Hits("抚物语")]),rss],
                ["本地 1","Bangumi 1","蜜柑 1 "+rss.Notice],0,false);
            var gridPreview=preview.Controls.OfType<DataGridView>().Single();
            gridPreview.CurrentCell=gridPreview.Rows[1].Cells[1];
            Application.DoEvents();
            DesktopTests.Check(preview.Controls.OfType<TextBox>().Single(x=>x.ReadOnly).Text.Contains("475354"),"selection shows matching chapter details");
            DesktopTests.Check(preview.Controls.Cast<Control>().All(c=>preview.ClientRectangle.Contains(c.Bounds)),"history bounds "+dark);
            using var bitmap=new Bitmap(preview.Width,preview.Height);
            preview.DrawToBitmap(bitmap,preview.ClientRectangle);bitmap.Save($"history-{dark}.png");
            preview.Display([new([]),null,null],["本地 0","Bangumi 超时","蜜柑失败"],2,false);
            DesktopTests.Check(preview.Controls.OfType<Label>().Single().Text.Contains("仅本地"),"local only");
            preview.Display([null],["Bangumi 超时"],1,true);
            DesktopTests.Check(preview.Controls.OfType<Label>().Single().Text.Contains("全部来源失败"),"all failed");
        }
        SetTheme(initial);
    }
}
