using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Luma;

// A real sibling HWND above WebView2 from the very first WM_PAINT. Only the
// small central area changes while the browser and the player start up.
sealed class LaunchCover : Control
{
    [DllImport("user32.dll",EntryPoint="SystemParametersInfoW")]
    static extern bool SystemParametersInfo(uint action,uint param,out int enabled,uint flags);
    readonly Bitmap dawn=new(Path.Combine(AppContext.BaseDirectory,"www","assets","dawn.png"));
    readonly Bitmap mark=new(Path.Combine(AppContext.BaseDirectory,"www","assets","signature.png"));
    readonly System.Windows.Forms.Timer timer=new(){Interval=10};
    readonly Stopwatch clock=new();
#if PREVIEW
    internal int MaxGap,PaintCount;
    int lastPaint;
#endif
    Bitmap? sky;
    Rectangle area;
    public bool Animated {get;private set;}

    public LaunchCover(bool motion)
    {
        Animated=motion&&(!SystemParametersInfo(0x1042,0,out var enabled,0)||enabled!=0); // SPI_GETCLIENTAREAANIMATION
        SetStyle(ControlStyles.Opaque|ControlStyles.ResizeRedraw|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);
        Dock=DockStyle.Fill;
        AccessibleName="映屿 · 正在加载，点击跳过动画";
        timer.Tick+=(_,_)=>Invalidate(area);
        MouseDown+=(_,_)=>Skip();
    }
    public void Skip()
    {
        Animated=false;
        timer.Stop();Invalidate(area);
    }
    protected override void OnSizeChanged(EventArgs e)
    {
        sky?.Dispose();sky=null;
        base.OnSizeChanged(e);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Width<1||Height<1)return;
        if(sky==null)
        {
            sky=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
            using var background=Graphics.FromImage(sky);
            background.DrawImage(dawn,ClientRectangle);
        }
        var g=e.Graphics;
        g.DrawImage(sky,e.ClipRectangle,e.ClipRectangle,GraphicsUnit.Pixel);
        if(!clock.IsRunning){clock.Start();if(Animated)timer.Start();}
        // signature.png is the original glass wordmark in a 400 x 256 CSS box.
        var dpi=DeviceDpi/96f;
        var scale=Math.Clamp(Width/1360f,36*dpi/58,dpi);
        area=Rectangle.Ceiling(new RectangleF(Width*.5f-205*scale,Height*.5f-135*scale,410*scale,270*scale));
        var ms=(float)clock.Elapsed.TotalMilliseconds;
#if PREVIEW
        MaxGap=Math.Max(MaxGap,(int)ms-lastPaint);lastPaint=(int)ms;PaintCount++;
#endif
        var intro=Animated?MathF.Pow(Math.Max(0,1-ms/640),4):0;
        var breath=Animated?MathF.Sin(Math.Max(0,ms-640)/570):0;
        g.TranslateTransform(Width*.5f,Height*.5f+scale*(10*intro-2*breath));
        scale*=1-.16f*intro+.012f*breath;
        g.ScaleTransform(scale,scale);
        using var attrs=new ImageAttributes();
        attrs.SetColorMatrix(new ColorMatrix{Matrix33=1-.32f*intro});
        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode=PixelOffsetMode.Half;
        g.DrawImage(mark,new Rectangle(-200,-128,400,256),0,0,mark.Width,mark.Height,GraphicsUnit.Pixel,attrs);
        var sweep=(ms%2600-90)/790;
        if(!Animated||sweep is <=0 or >=1)return;
        // Clip the moving reflection to the same rounded triangle as logo.png.
        g.TranslateTransform(-118.42f,-48.72f);g.ScaleTransform(97.44f/256,97.44f/256);
        using var path=new GraphicsPath();
        path.AddBezier(47,60,47,25,76,14,106,31);path.AddLine(106,31,216,98);
        path.AddBezier(216,98,244,116,244,141,215,159);path.AddLine(215,159,102,224);
        path.AddBezier(102,224,69,243,47,220,47,193);path.CloseFigure();
        var x=-160+590*sweep;
        using var shine=new LinearGradientBrush(new PointF(-124,0),new PointF(124,0),Color.Transparent,Color.Transparent);
        shine.InterpolationColors=new ColorBlend{Colors=[Color.Transparent,Color.FromArgb(185,247,255,254),Color.Transparent],Positions=[0,.5f,1]};
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.SetClip(path);
        g.TranslateTransform(x,128);g.RotateTransform(-21.8f);
        g.FillRectangle(shine,-123,-220,246,440);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){timer.Dispose();sky?.Dispose();mark.Dispose();dawn.Dispose();}
        base.Dispose(disposing);
    }
}
