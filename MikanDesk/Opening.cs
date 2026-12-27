using System.Runtime.InteropServices;

partial class Desk {
    // DWMWA_CLOAK keeps native child windows out of the compositor until
    // their first paint. Unlike Opacity it leaves the DWM frame intact.
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    static bool Cloak(IntPtr window,bool hide){
        int value=hide?1:0;
        return DwmSetWindowAttribute(window,13,ref value,sizeof(int))>=0;
    }
    const uint RdwErase=0x0004;
    bool opening,frameReady;
    IntPtr cloaked;
    void PrepareFrame(){
        if(OperatingSystem.IsWindowsVersionAtLeast(6,2)&&Cloak(Handle,true))cloaked=Handle;
    }
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        frameReady=false;
        if(opening)PrepareFrame();
    }
    void PrepareLayout(){
        if(frameReady||WindowState==FormWindowState.Minimized)return;
        Glass.Material(this);
        FitWindow();
        frameReady=true;
    }
    protected override void SetVisibleCore(bool value){
        if(!value||Visible||opening||Opacity!=1||WindowState==FormWindowState.Minimized){
            base.SetVisibleCore(value);
            return;
        }
        ShowPainted(()=>base.SetVisibleCore(true));
    }
    void ShowPainted(Action show){
        opening=true;
        try{
            if(IsHandleCreated)PrepareFrame();
            show();
            if(Visible&&IsHandleCreated){
                PrepareLayout();
                RedrawWindow(Handle,IntPtr.Zero,IntPtr.Zero,RdwInvalidate|RdwAllChildren|RdwUpdateNow|RdwFrame|RdwErase);
            }
        }finally{
            opening=false;
            var window=cloaked;cloaked=IntPtr.Zero;
            // Never leave a hidden main window behind on a failed DWM call.
            if(window!=IntPtr.Zero&&IsHandleCreated&&Handle==window&&!Cloak(window,false))
                RecreateHandle();
        }
    }
}
