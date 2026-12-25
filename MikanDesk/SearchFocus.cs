using System.Runtime.InteropServices;

// A press has to be able to take the caret out of a search field. WinForms only
// moves focus on a mouse press for the controls that implement it themselves —
// Button, ListView, ComboBox — while a Control that merely carries the
// Selectable style does not, and neither does a Panel, a Label or the form's
// own background. Those are exactly the surfaces this window is built from, so
// once a search field had the caret nothing ever gave it back. The filter
// watches the press that reaches the main window and hands focus to the form
// when it lands outside the field that holds it.
sealed class SearchFocus:IMessageFilter {
    const int LButtonDown=0x0201,RButtonDown=0x0204,MButtonDown=0x0207;
    [DllImport("user32.dll")]
    static extern IntPtr GetAncestor(IntPtr window,uint flags);
    public bool PreFilterMessage(ref Message m){
        if(m.Msg is not (LButtonDown or RButtonDown or MButtonDown)||m.HWnd==IntPtr.Zero)return false;
        var target=Control.FromHandle(m.HWnd);
        IntPtr root;
        // A native child window — a list header, a scroll bar — has no WinForms
        // wrapper, so its root window is what says which form the press hit.
        if(target is null)root=GetAncestor(m.HWnd,2);
        else root=target.FindForm()?.Handle??IntPtr.Zero;
        if(root==IntPtr.Zero||Control.FromHandle(root) is not Desk desk)return false;
        if(desk.ActiveControl is not TextBox box||box.Parent is not SearchField)return false;
        if(target==box||target==box.Parent)return false;
        // The press itself still runs. A control that takes focus on a press
        // takes it right after this, so only the surfaces that never would
        // are left without the caret.
        desk.ActiveControl=null;
        return false;
    }
}