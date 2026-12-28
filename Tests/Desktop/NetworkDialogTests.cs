partial class Desk {
    internal void CheckNetworkDialog(){
        _=Handle;
        foreach(bool dark in new[]{false,true}){
            SetTheme(dark);
            prefs.StrictPause=dark;
            using var timer=new System.Windows.Forms.Timer{Interval=350};
            timer.Tick+=(_,_)=>{
                var dialog=Application.OpenForms.Cast<Form>().Single(f=>f.Modal);
                timer.Stop();
                try{
                    var buttons=dialog.Controls.OfType<SoftButton>().Where(b=>b.Visible).ToArray();
                    var network=buttons.Single(b=>b.Text.StartsWith("网络"));
                    DesktopTests.Check(dialog.ClientRectangle.Contains(network.Bounds)&&
                        buttons.Where(b=>b!=network).All(b=>!b.Bounds.IntersectsWith(network.Bounds)),
                        "network policy fits settings footer");
                    using var image=new Bitmap(dialog.Width,dialog.Height);
                    dialog.DrawToBitmap(image,dialog.ClientRectangle);
                    image.Save(dark?"dark.png":"light.png",System.Drawing.Imaging.ImageFormat.Png);
                }finally{dialog.Close();}
            };
            timer.Start();
            ConfigureMode();
        }
    }
}
