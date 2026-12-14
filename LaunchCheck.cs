#if PREVIEW
using System.Diagnostics;
namespace Luma;

sealed partial class Shell
{
    readonly bool launchCheck=Environment.GetEnvironmentVariable("LUMA_LAUNCH_TEST")=="1";
    readonly Stopwatch bootClock=new();
    readonly string? bootMode=Environment.GetEnvironmentVariable("LUMA_BOOT_MODE");
    Task<List<(long ms,Bitmap image)>>? samples;
    bool sampling;
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
    static extern nint SendMessage(nint hwnd,int message,nint wParam,nint lParam);
    long handoff;
    bool? animatedHandoff;
    string? paintStats;
    void RecordHandoff()
    {
        handoff=bootClock.ElapsedMilliseconds;animatedHandoff=cover?.Animated;
        paintStats=$"native paints={cover?.PaintCount}, max gap={cover?.MaxGap}ms";
    }
    void PrepareLaunchCheck()
    {
        if(bootMode=="compact")Size=MinimumSize;
        if(bootMode=="quiet")db.Set("motion","off");
        if(bootMode=="empty")db.Set("sample","off");
        Shown+=async (_,_)=>{
            await Task.Delay(220);
            if(bootMode=="exit"){Close();return;}
            if(bootMode=="skip"&&cover!=null)SendMessage(cover.Handle,0x201,1,0);
        };
        Load+=(_,_)=>{
            var region=RectangleToScreen(ClientRectangle);
            var handle=Handle;
            sampling=true;
            bootClock.Start();
            samples=Task.Run(()=>{
                var frames=new List<(long,Bitmap)>();
                using var screen=new Bitmap(region.Width,region.Height);
                using var g=Graphics.FromImage(screen);
                var center=new Point(region.Left+region.Width/2,region.Top+region.Height/2);
                while(Volatile.Read(ref sampling)&&bootClock.ElapsedMilliseconds<9000){
                    if(GetAncestor(WindowFromPoint(center),2)==handle){
                        g.CopyFromScreen(region.Location,Point.Empty,region.Size);
                        var small=new Bitmap(360,360*region.Height/region.Width);
                        using(var dst=Graphics.FromImage(small))dst.DrawImage(screen,0,0,small.Width,small.Height);
                        // WindowFromPoint can already point at the new HWND one DWM
                        // composition before it replaces the desktop on the screen.
                        if(frames.Count==0&&small.GetPixel(10,10).R>50)small.Dispose();
                        else frames.Add((bootClock.ElapsedMilliseconds,small));
                    }
                    Thread.Sleep(8);
                }
                return frames;
            });
        };
    }
    async Task LaunchCheck(string output,Func<string,Task<string>> js,Action<string> log)
    {
        log($"mode={bootMode} ready={bootClock.ElapsedMilliseconds}ms");
        await js("window.bootFrames=[];requestAnimationFrame(function frame(t){bootFrames.push([Math.round(t),Math.round(performance.now())]);if($('#launch'))requestAnimationFrame(frame)})");
        for(int i=0;i<120&&(cover!=null||await js("!!$('#launch')")=="true");i++)await Task.Delay(25);
        log($"handoff={handoff}ms, animated={animatedHandoff}, entered={bootClock.ElapsedMilliseconds}ms");
        log(paintStats??"no handoff");
        log(await js("[bootFrames.length,bootFrames.slice(0,12),performance.getEntriesByType('paint').map(p=>[p.name,Math.round(p.startTime)])]"));
        await Task.Delay(250);
        Volatile.Write(ref sampling,false);
        var frames=await samples!;
        if(frames.Count<5)throw new Exception("window not visible");
        var h=frames[0].image.Height;
        int blanks=0,firstLogo=-1;
        using var sheet=new Bitmap(360*3,(h+20)*4);
        using var g=Graphics.FromImage(sheet);
        int tile=0;
        for(int i=0;i<frames.Count;i++){
            var (ms,img)=frames[i];
            using(img){
                bool blank=true;
                int logo=0;
                for(int y=4;y<h-4;y+=3)for(int x=4;x<356;x+=3){
                    var color=img.GetPixel(x,y);
                    if(color.B>95||color.R>90)blank=false;
                    if(Math.Abs(x-161)<16&&Math.Abs(y-h/2)<15&&color.B>125&&color.B>color.R+14)logo++;
                }
                if(blank)blanks++;
                if(logo>=6&&firstLogo<0)firstLogo=(int)ms;
                if(tile<12&&i==tile*(frames.Count-1)/11){
                    int x=tile%3*360,y=tile/3*(h+20);
                    g.DrawImageUnscaled(img,x,y);g.DrawString(ms+"ms",SystemFonts.DefaultFont,Brushes.White,x,y+h);tile++;
                }
            }
        }
        sheet.Save(Path.Combine(output,"boot.jpg"),System.Drawing.Imaging.ImageFormat.Jpeg);
        log($"screen samples={frames.Count}, first={frames[0].ms}ms, logo={firstLogo}ms, blank={blanks}");
        if(blanks>0||firstLogo!=frames[0].ms)throw new Exception("startup blank or missing logo");
        if(cover!=null||handoff==0||((bootMode is "skip" or "quiet")&&animatedHandoff!=false))throw new Exception("native handoff");
        if(await js("!$('#launch')&&!!$('.brand')&&!!page.firstElementChild")!="true")throw new Exception("launch transition");
        Snapshot();await Task.Delay(100);
        if(await js("!$('#launch')&&!!$('.brand')")!="true")throw new Exception("intro repeated on refresh");
    }
}
#endif
