using System.Runtime.InteropServices;

// One place for "may the UI animate at all?". Windows exposes two switches and
// the 减少动态效果 setting writes the client-area one, so honour both. Reading
// them per transition keeps a live setting change effective without a restart.
static class Motion {
    const int SpiGetClientAreaAnimation=0x1042;
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool SystemParametersInfo(int action,int param,ref int value,int winIni);
    // Only the tests pin this, through reflection; production always reads the
    // system. The explicit null keeps the never-assigned warning away.
    static bool? forced=null;
    static bool ClientAreaAnimation(){
        int enabled=1;
        try{ if(!SystemParametersInfo(SpiGetClientAreaAnimation,0,ref enabled,0))enabled=1; }
        catch(Exception ex) when(ex is EntryPointNotFoundException or DllNotFoundException){}
        return enabled!=0;
    }
    internal static bool Reduced()=>forced??(!SystemInformation.IsMenuAnimationEnabled||!ClientAreaAnimation());
}
