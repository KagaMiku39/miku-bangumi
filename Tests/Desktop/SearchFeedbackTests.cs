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
                if(phase==0){phase++;input.Text="OVA";search.PerformClick();return;}
                var retry=f.Controls.OfType<SoftButton>().SingleOrDefault(b=>b.Visible&&b.Text=="重试");
                string expected=phase switch{1=>"超时",2=>"解析",3=>"连接",4=>"未找到",_=>"个合集"};
                var message=f.Controls.OfType<Label>().FirstOrDefault(c=>c.Visible&&c.Text.Contains(expected));
                DesktopTests.Check(message!=null&&input.Text=="OVA"&&requests==phase&&search.Enabled,"text query retains input and reports "+expected);
                if(phase<5){
                    DesktopTests.Check(retry!=null&&message!.Bottom<retry.Top&&retry.Bottom<f.LogicalToDeviceUnits(350),"inline retry in results");
                    if(phase==1){
                        using var shot=new Bitmap(f.Width,f.Height);
                        f.DrawToBitmap(shot,f.ClientRectangle);
                        shot.Save(dark?"timeout-dark.png":"timeout-light.png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                    phase++;retry!.PerformClick();return;
                }
                timer.Stop();
                DesktopTests.Check(retry==null&&f.Controls.OfType<SoftButton>().Any(b=>b.Text=="查看选集"&&b.Enabled),"retry restores results and action");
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
                var banner=picker.Controls.OfType<Label>().Single(c=>c.Text.Contains("部分来源"));
                var panel=picker.Controls.OfType<FlowLayoutPanel>().Single();
                DesktopTests.Check(banner.Visible&&banner.Bottom<=panel.Top,"partial search shows warning above usable results");
                panel.Controls.OfType<SoftButton>().First().PerformClick();
                using var shot=new Bitmap(picker.Width,picker.Height);
                picker.DrawToBitmap(shot,picker.ClientRectangle);
                shot.Save(dark?"partial-dark.png":"partial-light.png",System.Drawing.Imaging.ImageFormat.Png);
                picker.Controls.OfType<SoftButton>().Single(b=>b.Text.EndsWith("(1)")).PerformClick();
            };
            partialTimer.Start();
            var rows=PickDirectEpisodes(new DirectSubscription{Id="123",Title="示例番剧"},
                [new DirectRelease("测试","示例",new string('b',40),"","",3,300,400000000)],true);
            DesktopTests.Check(rows is [{Episode:3}],"partial search keeps available episode");
        }
    }
}
