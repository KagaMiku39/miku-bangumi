using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

sealed partial class FloatWindow {
    // The card is a separate layer. Only one fully opaque face is ever drawn.
    readonly record struct Pose(float Card,float Details);
    Pose from,to,current;
    bool morphing,alignBottom;
    long morphStart;
    double duration;
    readonly System.Windows.Forms.Timer morph=new(){Interval=10};
    Bitmap? cardLayer;
    readonly ImageAttributes fade=new();
    readonly ColorMatrix opacity=new();
    Pose CurrentPose()=>morphing?current:new(mini?0:1,expanded&&!mini?1:0);
    int DetailHeight=>ListTop+Row*Math.Min(capacity,Math.Max(1,active.Length))+Footer;

    void StopMorph(){
        Trace("stop-morph");
        morph.Stop();morphing=false;
        cardLayer?.Dispose();cardLayer=null;
    }
    void ChangeGeometry(Pose before){
        Trace($"change-geometry from={before.Card}/{before.Details}");
        if(!Visible||!IsHandleCreated||dragging){Arrange();return;}
        StopMorph();
        from=current=before;to=CurrentPose();
        float distance=Math.Max(Math.Abs(to.Card-from.Card),Math.Abs(to.Details-from.Details));
        if(distance<.001f){Arrange();return;}
        var screen=Screen.FromRectangle(new Rectangle(card,new Size(Width,CardPx)));
        capacity=Rows(screen.WorkingArea.Height);
        page=Math.Clamp(page,0,Pages-1);
        bool details=from.Details>0||to.Details>0;
        int height=details?DetailHeight:CardHeight;
        var canvas=LogicalToDeviceUnits(new Size(W,height));
        // Anchor before deciding to skip, so a reduced-motion jump lands where
        // the animated transition would have ended instead of growing away
        // from the nearest screen edge.
        if(Motion.Reduced()){Arrange();return;}
        // Cache the largest frame once and present only the visible rows.
        cardLayer=new Bitmap(canvas.Width,canvas.Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(cardLayer)){
            Prepare(g,canvas,height);
            DrawCard(g,height,details);
        }
        duration=Math.Max(85,310*distance);
        morphStart=Stopwatch.GetTimestamp();
        morphing=true;
        PresentMotion();morph.Start();
    }
    void MorphTick(){
        if(!morphing||IsDisposed||Disposing||!Visible){StopMorph();return;}
        float t=(float)(Stopwatch.GetElapsedTime(morphStart).TotalMilliseconds/duration);
        if(t>=1){Trace("morph-end");Arrange();return;}
        float p=t*t*(3-2*t);
        current=new(from.Card+(to.Card-from.Card)*p,from.Details+(to.Details-from.Details)*p);
        PresentMotion();
    }
    void PresentMotion(){
        var layer=cardLayer!;
        if(surface?.Frame.Size!=layer.Size){
            surface?.Dispose();surface=new LayeredSurface(layer.Size);
        }
        int visible=CardPx+(int)Math.Round((layer.Height-CardPx)*current.Details);
        using(var g=Graphics.FromImage(surface.Frame)){
            g.Clear(Color.Transparent);
            DrawMotion(g,layer,current.Card,current.Details);
        }
        bool ok=surface.Present(Handle,WindowTop(card,visible),visible);
        Trace($"present-motion ok={ok}");
    }
    static void Prepare(Graphics g,Size canvas,int height){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform(canvas.Width/(float)CardWidth,canvas.Height/(float)height);
    }
    internal void DrawMotion(Graphics g,Bitmap layer,float card,float details){
        int header=LogicalToDeviceUnits(CardHeight);
        int visible=header+(int)Math.Round((layer.Height-header)*details);
        var state=g.Save();
        g.SetClip(new Rectangle(0,0,layer.Width,visible));
        if(card>0){
            // Matrix33 is alpha. Matrix44 is the homogeneous coordinate.
            opacity.Matrix33=card*card*(3-2*card);
            fade.SetColorMatrix(opacity);
            g.DrawImage(layer,new Rectangle(0,0,layer.Width,visible),0,0,layer.Width,visible,GraphicsUnit.Pixel,fade);
        }
        Prepare(g,new Size(layer.Width,header),CardHeight);
        DrawFace(g,card);
        g.Restore(state);
    }
    bool Alert=>activity is "下载失败" or "同步异常";
    void DrawFace(Graphics g,float card){
        float radius=BallSize/2f-5*card-(Pressing(Hit.Body)?2:0);
        float cx=W-BallMargin-BallSize/2f+(41-(W-BallMargin-BallSize/2f))*card;
        float x=cx-radius,y=CardHeight/2f-radius,d=2*radius;
        using var rim=new LinearGradientBrush(new PointF(x,y),new PointF(x+d,y+d),Skin.RimA,Skin.RimB);
        g.FillEllipse(rim,x+.5f,y+.5f,d-1,d-1);
        using var face=new SolidBrush(Skin.Face);
        g.FillEllipse(face,x+2,y+2,d-4,d-4);
        float inset=3-2*card;
        Avatar(g,x+inset,y+inset,d-2*inset);
        if(card==0&&activity!=""){
            string tag=activity switch{
                "正在同步"=>"同步","排队中"=>"排队","等待数据"=>"等待","下载中"=>"下载","已暂停"=>"暂停",
                "下载失败"=>"失败",_=>"异常"
            };
            Pill(g,cx-22,55,44,19,Skin.Face);
            Label(g,tag,title,Alert?pink:teal,cx-22,64,44,StringAlignment.Center);
        }
        if(card>.7f){
            int alpha=(int)Math.Clamp(255*(card-.7f)/.3f,0,255);
            using var edge=new SolidBrush(Color.FromArgb(alpha,Skin.Face));
            using var dot=new SolidBrush(Color.FromArgb(alpha,active.Length==0?muted:Skin.Dot));
            g.FillEllipse(edge,cx+14,60,14,14);g.FillEllipse(dot,cx+16,62,10,10);
        }
    }
    internal void DrawFrame(Graphics g,Size? surfaceSize=null){
        g.Clear(Color.Transparent);
        var size=surfaceSize??ClientSize;
        Prepare(g,new Size(size.Width,LogicalToDeviceUnits(H)),H);
        if(!mini)DrawCard(g,H,expanded);
        DrawFace(g,mini?0:1);
    }
}
