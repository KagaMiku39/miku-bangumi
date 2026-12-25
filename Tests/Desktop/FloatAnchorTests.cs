using System.Reflection;
using System.Runtime.InteropServices;

partial class Desk {
    [StructLayout(LayoutKind.Sequential)]
    struct WinRect{public int left,top,right,bottom;}
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr window,out WinRect rect);
    // A drag that ends low on the screen flips the anchor, and the present that
    // follows must still land where the geometry says. Reading the cached window
    // position instead put the card above the top of the screen, which is the
    // "it vanished on a fast drag" report.
    internal void ExerciseFloatAnchor(){
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        using var fw=new FloatWindow(()=>{},()=>{});
        var cardField=typeof(FloatWindow).GetField("card",flags)!;
        var bottomField=typeof(FloatWindow).GetField("alignBottom",flags)!;
        try{
            fw.Show();Application.DoEvents();
            var area=Screen.PrimaryScreen?.WorkingArea??SystemInformation.WorkingArea;
            int cardPx=(int)typeof(FloatWindow).GetProperty("CardPx",flags)!.GetValue(fw)!;
            int reach=(int)typeof(FloatWindow).GetProperty("Reach",flags)!.GetValue(fw)!;
            // Park the card low on the screen, anchored to the bottom edge, the
            // way a drag that ends there leaves it.
            cardField.SetValue(fw,new Point(area.Left+area.Width/4,area.Bottom-cardPx-area.Height/10));
            bottomField.SetValue(fw,true);
            typeof(FloatWindow).GetMethod("Arrange",flags)!.Invoke(fw,null);
            // The drop re-anchors, then the release presents once more.
            typeof(FloatWindow).GetMethod("Reanchor",flags)!.Invoke(fw,null);
            typeof(FloatWindow).GetMethod("Present",flags)!.Invoke(fw,[null]);
            GetWindowRect(fw.Handle,out var real);
            var card=(Point)cardField.GetValue(fw)!;
            bool bottom=(bool)bottomField.GetValue(fw)!;
            var expected=bottom?new Point(card.X,card.Y-reach):card;
            DesktopTests.Check(new Point(real.left,real.top)==expected,
                "the release presents the card where the geometry says, not where the cached window position claims");
        }finally{fw.Hide();}
    }
}