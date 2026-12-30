partial class Desk {
    internal void CheckNetworkDialog(){
        _=Handle;
        DesktopTests.Check(ConnectionText(default).Contains("未知")&&ConnectionText(new(true,1,true)).Contains("Wi-Fi")&&
            ConnectionText(new(true,2,false)).Contains("按流量计费")&&ConnectionText(new(false,1,true)).Contains("未确认"),
            "plain network labels preserve unknown, offline, wifi and cost");
        link.Update(LinkState.Read(),Environment.TickCount64);
        Console.WriteLine($"network preview dpi={DeviceDpi} system high contrast={SystemInformation.HighContrast}");
        foreach(string theme in new[]{"light","dark","contrast"}){
            bool dark=theme!="light";
            var originalPalette=night.ToArray();
            if(theme=="contrast"){
                // In-process contrast fixture only. Never alter the Windows theme.
                Color[] contrast=[Color.White,Color.White,Color.DarkBlue,Color.Navy,Color.Black,
                    Color.Yellow,Color.Yellow,Color.Black,Color.FromArgb(44,44,44)];
                contrast.CopyTo(night,0);
            }
            SetTheme(dark);
            prefs.StrictPause=dark;
            prefs.Save();
            bool originalNotice=prefs.DesktopNotices;
            if(dark){
                state.DownloadsPaused=true;
                prefs.Resume.Add(new string('a',40));
                RefreshAll().GetAwaiter().GetResult();
                DesktopTests.Check(Paused&&prefs.Resume.Count==1&&status.Text.Contains("严格暂停"),"manual sync respects strict pause and saved resume set");
            }
            using var timer=new System.Windows.Forms.Timer{Interval=350};
            timer.Tick+=(_,_)=>{
                var dialog=Application.OpenForms.Cast<Form>().Single(f=>f.Modal);
                timer.Stop();
                try{
                    var tabs=dialog.Controls.OfType<ChoiceBar>().Single();
                    void Go(string name)=>tabs.Controls.OfType<SoftButton>().Single(b=>b.Text==name).PerformClick();
                    Go("网络");
                    var page=dialog.Controls.OfType<Panel>().Single(c=>c.AccessibleName=="网络");
                    var toggle=page.Controls.OfType<SwitchBox>().Single();
                    var expand=page.Controls.OfType<SoftButton>().Single();
                    var apply=dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="保存");
                    void Shot(string name){
                        foreach(Control c in page.Controls.Cast<Control>().Where(c=>c.Visible))
                            DesktopTests.Check(page.ClientRectangle.Contains(c.Bounds),"inside network page: "+c.GetType().Name);
                        foreach(var label in page.Controls.OfType<Label>().Where(c=>c.Visible)){
                            var needed=TextRenderer.MeasureText(label.Text,label.Font,new Size(label.Width,int.MaxValue),
                                TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
                            DesktopTests.Check(needed.Height<=label.Height,"network label fits without clipping");
                        }
                        using var image=new Bitmap(dialog.Width,dialog.Height);
                        dialog.DrawToBitmap(image,dialog.ClientRectangle);
                        image.Save(theme+"-"+name+".png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                    DesktopTests.Check(page.Visible&&toggle.Checked==dark&&expand.Text=="查看技术详情"&&
                        !dialog.Controls.OfType<SoftButton>().Any(b=>b.Text.StartsWith("网络")),"network is a tab, no footer popup");
                    Shot("basic");
                    expand.PerformClick();
                    DesktopTests.Check(toggle.Visible&&toggle.CanSelect&&page.Controls.OfType<Label>().Any(c=>c.Visible&&c.Text.Contains("Tracker")),"details retain keyboard-accessible strict pause");
                    DesktopTests.Check(!apply.Enabled,"expanding is not a settings edit");
                    toggle.Checked=!dark;
                    DesktopTests.Check(apply.Enabled&&prefs.StrictPause==dark,"expanded toggle stages policy");
                    toggle.Checked=dark;
                    DesktopTests.Check(!apply.Enabled,"undo disables save");
                    Shot("details");
                    var detail=page.Controls.OfType<Label>().Single(c=>c.Visible&&c.Text.Contains("Tracker"));
                    detail.Text=detail.Text.Replace("内置下载器未运行，配置未知",
                        "qB 代理 BT 代理无效，请先修正 · BT 开关 未知 · Peer 开关 未知 · 网卡绑定 未知 · 地址绑定 未知");
                    Shot("long");
                    expand.PerformClick();
                    toggle.Checked=!dark;
                    Go("下载");Go("网络");
                    DesktopTests.Check(toggle.Checked!=dark&&prefs.StrictPause==dark,"network draft is not applied by tab switching");
                    Shot("draft");
                    toggle.Checked=dark;
                    Go("下载");
                    var notices=dialog.Controls.OfType<Panel>().Single(p=>p.AccessibleName=="下载")
                        .Controls.OfType<SwitchBox>().Single(b=>b.Text=="桌面通知");
                    notices.Checked=!notices.Checked;
                    Go("网络");
                    DesktopTests.Check(apply.Enabled,"save includes drafts on other pages");
                    notices.Checked=!notices.Checked;
                    DesktopTests.Check(!apply.Enabled,"all drafts reverted");
                    toggle.Checked=!dark;
                    notices.Checked=!originalNotice;
                    dialog.Controls.OfType<SoftButton>().Single(b=>b.Text=="取消").PerformClick();
                }finally{dialog.Close();}
            };
            timer.Start();
            try{ConfigureMode();}finally{originalPalette.CopyTo(night,0);}
            var stored=LibraryPrefs.Read();
            DesktopTests.Check(prefs.StrictPause==dark&&stored.StrictPause==dark&&
                prefs.DesktopNotices==originalNotice&&stored.DesktopNotices==originalNotice,"cancel discards both drafts");
        }
        foreach(bool enable in new[]{false,true}){
            bool nextNotice=!prefs.DesktopNotices;
            using var save=new System.Windows.Forms.Timer{Interval=250};
            save.Tick+=(_,_)=>{
                save.Stop();
                var f=Application.OpenForms.Cast<Form>().Single(f=>f.Modal);
                var page=f.Controls.OfType<Panel>().Single(c=>c.AccessibleName=="网络");
                var toggle=page.Controls.OfType<SwitchBox>().Single();
                DesktopTests.Check(toggle.Checked==prefs.StrictPause&&toggle.AccessibleDescription!.Contains("更改后"),
                    "reopened settings reflect persisted state without pending changes");
                toggle.Checked=enable;
                f.Controls.OfType<Panel>().Single(c=>c.AccessibleName=="下载").Controls.OfType<SwitchBox>()
                    .Single(b=>b.Text=="桌面通知").Checked=nextNotice;
                f.Controls.OfType<SoftButton>().Single(b=>b.Text=="保存").PerformClick();
            };
            save.Start();
            Settings(SettingsPage.Network);
            var stored=LibraryPrefs.Read();
            DesktopTests.Check(prefs.DesktopNotices==nextNotice&&stored.DesktopNotices==nextNotice,"same save persists other page");
            DesktopTests.Check(prefs.StrictPause==enable&&stored.StrictPause==enable&&state.DownloadsPaused,
                "save applies strict pause once, release never resumes downloads");
        }
    }
}
