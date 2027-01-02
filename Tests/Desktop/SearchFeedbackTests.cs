using System.Net.Http;
using System.Text;

partial class Desk {
    internal void ExerciseSearchFeedback(){
        ShowInTaskbar=false;Opacity=0;Show();
        foreach(bool dark in new[]{false,true}){
            SetTheme(dark);
            int phase=0,requests=0;
            long end=Environment.TickCount64+12000;
            using var timer=new System.Windows.Forms.Timer{Interval=120};
            timer.Tick+=(_,_)=>{
                var f=Application.OpenForms.Cast<Form>().Single(x=>x.Text=="添加磁链");
                var input=f.Controls.OfType<CollectionField>().Single(c=>c.Visible).Edit;
                var search=f.Controls.OfType<SoftButton>().Single(b=>b.Text=="搜索");
                if(!search.Enabled&&Environment.TickCount64<end)return;
                if(phase==0){
                    phase++;
                    DesktopTests.Check(!f.Controls.OfType<QueueList>().Any(c=>c.Visible),"empty input shows guidance without blank table");
                    input.Text=new string('a',111);search.PerformClick();
                    DesktopTests.Check(requests==0&&f.Controls.OfType<Label>().Any(c=>c.Visible&&c.Text.Contains("110")&&c.Text.Contains("111")&&c.Top>=input.Parent!.Bottom&&c.Top-input.Parent.Bottom<f.LogicalToDeviceUnits(12)),"long query reports length without network");
                    using var validation=new Bitmap(f.Width,f.Height);
                    f.DrawToBitmap(validation,f.ClientRectangle);
                    validation.Save(dark?"validation-dark.png":"validation-light.png",System.Drawing.Imaging.ImageFormat.Png);
                    input.Text="OVA";search.PerformClick();return;
                }
                var retry=f.Controls.OfType<SoftButton>().SingleOrDefault(b=>b.Visible&&b.Text=="重试搜索");
                string expected=phase switch{1=>"超时",2=>"解析",3=>"连接",4=>"未找到",_=>"个合集"};
                var message=f.Controls.OfType<Label>().FirstOrDefault(c=>c.Visible&&c.Text.Contains(expected));
                DesktopTests.Check(message!=null&&input.Text=="OVA"&&requests==phase&&search.Enabled,"text query retains input and reports "+expected);
                if(phase<5){
                    DesktopTests.Check(retry!=null&&retry.ForeColor==Color.White&&search.ForeColor==ink&&message!.Bottom<retry.Top&&retry.Bottom<f.LogicalToDeviceUnits(350),"inline retry in results");
                    if(phase==1){
                        using var shot=new Bitmap(f.Width,f.Height);
                        f.DrawToBitmap(shot,f.ClientRectangle);
                        shot.Save(dark?"timeout-dark.png":"timeout-light.png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                    phase++;retry!.PerformClick();return;
                }
                timer.Stop();
                DesktopTests.Check(retry==null&&f.Controls.OfType<SoftButton>().Any(b=>b.Text=="查看选集"&&b.Enabled),"retry restores results and action");
                input.Text="magnet:?xt=urn:btih:bad";
                var parse=f.Controls.OfType<SoftButton>().Single(b=>b.Text=="解析");
                parse.PerformClick();
                DesktopTests.Check(f.Controls.OfType<Label>().Any(l=>l.Visible&&l.Text.Contains("磁链格式"))&&requests==5&&!f.Controls.OfType<SoftButton>().Single(b=>b.Text=="查看选集").Enabled,"bad magnet stays out of text lookup");
                input.Text="OVA";
                DesktopTests.Check(search.Text=="搜索"&&search.Enabled,"switching back restores text action");
                f.Close();
            };
            timer.Start();
            ChooseCollection(null,(_,_)=>++requests switch{
                1=>throw new TaskCanceledException(),
                2=>Task.FromResult("<html/>"u8.ToArray()),
                3=>throw new HttpRequestException("sensitive URL"),
                4=>Task.FromResult("<rss><channel/></rss>"u8.ToArray()),
                _=>Task.FromResult(Encoding.UTF8.GetBytes($"<rss><channel><item><title>示例 S01 01-12 合集 1080p</title><infoHash>{new string('a',40)}</infoHash><link>https://nyaa.si/download/777.torrent</link><size>3 GiB</size></item></channel></rss>"))
            },(_,_)=>throw new InvalidOperationException(),(_,_,_,_,_)=>throw new InvalidOperationException());
            DesktopTests.Check(phase==5,"recovered after failures");
            using var partialTimer=new System.Windows.Forms.Timer{Interval=150};
            partialTimer.Tick+=(_,_)=>{
                partialTimer.Stop();
                var picker=Application.OpenForms.Cast<Form>().Single(x=>x.Text=="选集下载");
                var banner=picker.Controls.OfType<Label>().Single(c=>c.Text.Contains(dark?"部分来源超时":"蜜柑计划"));
                var panel=picker.Controls.OfType<FlowLayoutPanel>().Single();
                DesktopTests.Check(banner.Visible&&banner.Text.Contains("已保留 1 集")&&banner.Bottom<=panel.Top,"partial search shows warning above usable results");
                var retry=picker.Controls.OfType<SoftButton>().Single(b=>b.Text=="重新检索");
                DesktopTests.Check(retry.Enabled,"partial search can retry");
                panel.Controls.OfType<SoftButton>().First().PerformClick();
                DesktopTests.Check(!retry.Enabled&&banner.Text.Contains("取消勾选"),"retry cannot discard a pending selection");
                panel.Controls.OfType<SoftButton>().First().PerformClick();
                DesktopTests.Check(retry.Enabled&&banner.Text.Contains("已保留"),"unchecking restores retry");
                panel.Controls.OfType<SoftButton>().First().PerformClick();
                using var shot=new Bitmap(picker.Width,picker.Height);
                picker.DrawToBitmap(shot,picker.ClientRectangle);
                shot.Save(dark?"partial-dark.png":"partial-light.png",System.Drawing.Imaging.ImageFormat.Png);
                picker.Controls.OfType<SoftButton>().Single(b=>b.Text.EndsWith("(1)")).PerformClick();
            };
            partialTimer.Start();
            var rows=PickDirectEpisodes(new DirectSubscription{Id="123",Title="示例番剧"},
                [new DirectRelease("测试","示例",new string('b',40),"","",3,300,400000000)],dark?"部分来源超时":"蜜柑计划 暂时不可用",out bool retry);
            DesktopTests.Check(!retry&&rows is [{Episode:3}],"partial search keeps available episode");
        }
        var original=LookupEpisodes;
        int calls=0,dialogs=0;
        using var retryTimer=new System.Windows.Forms.Timer{Interval=120};
        retryTimer.Tick+=(_,_)=>{
            var picker=Application.OpenForms.Cast<Form>().SingleOrDefault(x=>x.Text=="选集下载");
            if(picker==null)return;
            var panel=picker.Controls.OfType<FlowLayoutPanel>().Single();
            DesktopTests.Check(panel.Controls.OfType<SoftButton>().Any(b=>b.Text=="第 3 集"),"retry preserves old row");
            string expected=dialogs switch{1=>"超时",2=>"解析",3=>"连接",4=>"暂不可用",_=>""};
            if(expected.Length>0)DesktopTests.Check(picker.Controls.OfType<Label>().Any(l=>l.Visible&&l.Text.Contains(expected)),"retry distinguishes "+expected);
            if(++dialogs<=5)picker.Controls.OfType<SoftButton>().Single(b=>b.Text=="重新检索").PerformClick();
            else{
                DesktopTests.Check(panel.Controls.Count==2&&!picker.Controls.OfType<SoftButton>().Any(b=>b.Text=="重新检索"),"successful retry merges and clears warning");
                picker.Close();
            }
        };
        try{
            var sub=new DirectSubscription{Id="123",Title="示例番剧"};
            LookupEpisodes=(_,_,_)=>++calls switch{
                1=>Task.FromResult(new SearchResult([new DirectRelease("测试","示例",new string('b',40),"","",3,300,400000000)],"部分来源超时")),
                2=>throw new TimeoutException(),
                3=>throw new System.Xml.XmlException(),
                4=>throw new HttpRequestException("private"),
                5=>throw new FormatException(),
                _=>Task.FromResult(new SearchResult([new DirectRelease("测试","示例",new string('c',40),"","",4,300,400000000)],""))
            };
            retryTimer.Start();
            P54PumpTask(DownloadDirectAvailable([sub.Id],false,choose:true,single:sub),"retry selection");
            DesktopTests.Check(calls==6&&dialogs==6,"unclassified retry failure keeps rows and still retries");
        }finally{retryTimer.Stop();LookupEpisodes=original;}
    }
}
