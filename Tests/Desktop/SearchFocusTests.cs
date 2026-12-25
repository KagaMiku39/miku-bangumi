using System.Runtime.InteropServices;

partial class Desk {
    [DllImport("user32.dll")]
    static extern bool PostMessageW(IntPtr window,int message,IntPtr value,IntPtr data);
    // A press outside a search field has to hand the caret back to the window.
    // The surfaces this window is built from never take focus on their own, so
    // the press has to travel through the real message queue to prove anything.
    internal void ExerciseSearchFocus(){
        ShowInTaskbar=false;Opacity=0;Show();Switch(true);Application.DoEvents();
        var field=(SearchField)search.Parent!;
        var filter=new SearchFocus();
        var plain=new Button{Text="探针",Left=600,Top=300,Width=80,Height=30};
        Application.AddMessageFilter(filter);
        try{
            Controls.Add(plain);Application.DoEvents();
            void Press(IntPtr window){
                IntPtr at=new(4|(4<<16));
                PostMessageW(window,0x0201,1,at);PostMessageW(window,0x0202,0,at);
                Application.DoEvents();
            }
            static bool Same(Bitmap a,Bitmap b){
                if(a.Width!=b.Width||a.Height!=b.Height)return false;
                for(int y=0;y<a.Height;y++)for(int x=0;x<a.Width;x++)if(a.GetPixel(x,y)!=b.GetPixel(x,y))return false;
                return true;
            }
            search.Clear();Application.DoEvents();
            using var idle=new Bitmap(field.Width,field.Height);
            field.DrawToBitmap(idle,field.ClientRectangle);
            search.Focus();Application.DoEvents();
            DesktopTests.Check(search.Focused,"the search field takes the caret");
            using var focused=new Bitmap(field.Width,field.Height);
            field.DrawToBitmap(focused,field.ClientRectangle);
            DesktopTests.Check(!Same(idle,focused),"a focused field shows its caret state instead of the placeholder");
            Press(field.Handle);
            DesktopTests.Check(search.Focused,"a press inside the field keeps the caret");
            Press(Handle);
            DesktopTests.Check(!search.Focused&&ActiveControl==null,"a press on the window background returns focus to the window");
            using var blurred=new Bitmap(field.Width,field.Height);
            field.DrawToBitmap(blurred,field.ClientRectangle);
            DesktopTests.Check(Same(idle,blurred),"the placeholder comes back once the caret leaves");
            Press(plain.Handle);
            DesktopTests.Check(plain.Focused&&!search.Focused,"a press on a control that takes focus ends on that control");
            search.Focus();Application.DoEvents();
            Press(summary.Handle);
            DesktopTests.Check(!search.Focused,"a press on a label returns focus to the window");
            search.Focus();Application.DoEvents();
            using(var other=new Form{Opacity=0,ShowInTaskbar=false}){
                other.Show();Application.DoEvents();
                Press(other.Handle);
                other.Hide();Application.DoEvents();
                DesktopTests.Check(ActiveControl==search,"a press on another window leaves this window's focus alone");
            }
            CalendarView();Application.DoEvents();
            calendarQuery.Focus();Application.DoEvents();
            Press(Handle);
            DesktopTests.Check(!calendarQuery.Focused,"the calendar field gives the caret back the same way");
            Switch(true);
        }finally{
            Application.RemoveMessageFilter(filter);
            if(plain.Parent==this)Controls.Remove(plain);
            plain.Dispose();
            Hide();
        }
    }
}