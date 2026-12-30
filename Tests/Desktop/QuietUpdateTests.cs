partial class Desk {
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="IsWindowVisible")]
    static extern bool CardVisible(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetForegroundWindow")]
    static extern IntPtr ForegroundForCard();
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="WindowFromPoint")]
    static extern IntPtr HitCard(Point point);
    void CheckQuietUpdates(){
        DesktopTests.Check(QuietUpdate.Alpha(0,true)==1&&QuietUpdate.Alpha(2999,true)==1&&
            QuietUpdate.Alpha(3250,true)==.5&&QuietUpdate.Alpha(3500,true)==0&&
            QuietUpdate.Alpha(3000,false)==0,"quiet update fades then closes, reduced motion skips fade");
        foreach(bool dark in new[]{false,true}){
            SetTheme(dark);
            Application.DoEvents();
            var before=ForegroundForCard();
            using var card=new QuietUpdate("新集更新 · 第 24 集 · 另有 3 条","极长番名与符号 & 第二季 · 漫长的旅程一直延伸到海的尽头 [简日双语]");
            var area=Screen.FromControl(this).WorkingArea;
            var timer=System.Diagnostics.Stopwatch.StartNew();
            card.Present(area);
            Application.DoEvents();
            DesktopTests.Check(CardVisible(card.Handle)&&!card.ShowInTaskbar&&before==ForegroundForCard()&&area.Contains(card.Bounds),
                "passive card stays inside workspace without taking activation");
            DesktopTests.Check(HitCard(new Point(card.Left+card.Width/2,card.Top+card.Height/2))!=card.Handle,
                "pointer passes through the center of the visible card");
            using var bitmap=new Bitmap(card.Width,card.Height);
            card.DrawToBitmap(bitmap,card.ClientRectangle);
            bitmap.Save(dark?"quiet-dark.png":"quiet-light.png",System.Drawing.Imaging.ImageFormat.Png);
            bool faded=false;
            while(!card.IsDisposed&&timer.ElapsedMilliseconds<6000){
                Application.DoEvents();
                if(!card.IsDisposed&&card.Opacity<.95)faded=true;
                Thread.Sleep(15);
            }
            DesktopTests.Check(!ThemeFade.AnimationsEnabled||faded,"native card enters fade before dismissal");
            DesktopTests.Check(card.IsDisposed&&timer.ElapsedMilliseconds>=2800,"quiet update closes itself and disposes timer");
        }
    }
}
