static class EpisodeDisplayTests {
    internal static void CheckOrder(){
        var episodes=new (int Number,string? Extra)[]{(0,"ED"),(19,null),(0,"18.5"),(0,"OVA"),(18,null),(0,"NCOP"),(0,"12.5"),(12,null),(0,"SP")};
        var ordered=episodes.OrderBy(x=>Desk.EpisodeDisplayOrder(x.Number,x.Extra)).ToArray();
        DesktopTests.Check(ordered.Select(x=>x.Extra??x.Number.ToString()).SequenceEqual(
            new[]{"12","12.5","18","18.5","19","OVA","SP","NCOP","ED"}),"half episodes in order before specials and music");
        DesktopTests.Check(episodes.OrderByDescending(x=>Desk.EpisodeDisplayOrder(x.Number,x.Extra))
            .Where(x=>x.Number!=0||x.Extra=="18.5").Take(3).SequenceEqual(ordered[2..5].Reverse()),"reverse display 19, 18.5, 18");
        DesktopTests.Check(new FloatEpisode("show",0,0,0,"18.5").Caption=="18.5"&&
            new FloatEpisode("show",18,0,0).Caption=="第 18 集","floating caption keeps half episode");
    }
    [STAThread]
    static void Main(){
        ApplicationConfiguration.Initialize();
        Directory.SetCurrentDirectory(Directory.CreateTempSubdirectory("DisplayCheck-").FullName);
        foreach(var file in Directory.GetFiles(AppContext.BaseDirectory,"miku*.*"))File.Copy(file,Path.GetFileName(file));
        File.WriteAllText("library.path",Path.GetFullPath("Anime"));Host.Configure();
        using var desk=new Desk(false,true);
        desk.ExerciseSourceBrowser();
        desk.CheckModelessAndEpisodes();
    }
}
partial class Desk {
    internal void CheckModelessAndEpisodes(){
        Show();Switch(false);
        foreach(int n in new[]{19,0,18}){
            string key=n==0?"123-extra-18.5":"123-"+n;
            var j=new Job(key,"测试",n,"测试",n.ToString("x40"),Host.Root){ExtraLabel=n==0?"18.5":null};
            state.Jobs.Add(key,j);
        }
        Render();Application.DoEvents();
        DesktopTests.Check(jobs.Items.Cast<ListViewItem>().Select(r=>r.SubItems[1].Text).SequenceEqual(new[]{"18","18.5","19"}),
            "rendered half episode between 18 and 19");
        foreach(bool play in new[]{true,false}){
            string[]? labels=null;
            BeginInvoke((Action)(()=>{
                var dialog=OwnedForms.Single(f=>f.Modal);
                try{
                    labels=play
                        ?dialog.Controls.OfType<ShelfPanel>().Single().Controls.OfType<SoftButton>().Select(b=>b.Text).ToArray()
                        :dialog.Controls.OfType<ListView>().Single().Items.Cast<ListViewItem>().Select(r=>r.SubItems[1].Text).ToArray();
                }finally{dialog.Close();}
            }));
            OpenSelection(play);
            DesktopTests.Check(labels!=null&&labels.SequenceEqual(play
                ?new[]{"第 18 集","18.5","第 19 集"}:new[]{"18","18.5","19"}),"half episode labels in "+(play?"playback":"selection"));
        }
        ShowBall(true);
        try{
            for(int i=0;i<2;i++){
                SourceBrowser(this);Application.DoEvents();
                DesktopTests.Check(FloatWindow.IsWindowEnabled(Handle)&&FloatWindow.IsWindowEnabled(ball!.Handle),
                    "main and floating controls enabled while sites open");
                ball!.CheckMiddleDrop();ball.CheckMiniature();ball.CheckToggle();ball.CheckToggle();
                Switch(true);Application.DoEvents();Switch(false);Application.DoEvents();
                DesktopTests.Check(jobs.Visible&&sourceWindow!.Visible,"navigation with sites open");
                sourceWindow!.Close();
            }
        }finally{ShowBall(false);ball?.Dispose();Hide();tray.Dispose();}
    }
}