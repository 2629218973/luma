#if PREVIEW
using System.Runtime.InteropServices;
namespace Luma;

sealed partial class Shell
{
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr hwnd,int flags);
    async Task PlayerCheck(string output,Func<string,Task<string>> js,Action<string> log)
    {
        db.Set("volume","0");
        for(int i=0;i<80&&!layerReady;i++)await Task.Delay(100);
        if(!layerReady)throw new Exception("Overlay not ready");
        Size=new Size(1240,780);
        CenterToScreen();
        Opacity=1;Show();TopMost=true;Activate();
        var media=Environment.GetEnvironmentVariable("LUMA_TEST_EPISODE");
        if(media!=null&&File.Exists(media))
        {
            var root=Path.GetDirectoryName(media)!;
            db.Add(root);
            using var real=new Library(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LumaCinema"));
            var sibling=real.Films().FirstOrDefault(x=>x.Path==media);
            var f=Scanner.Parse(root,media,true);db.Save(f);
            if(sibling!=null)foreach(var x in real.Films().Where(x=>x.Group==sibling.Group))
            {
                if(x.Still!="")File.Copy(Path.Combine(real.Cache,Path.GetFileName(x.Still)),Path.Combine(db.Cache,Path.GetFileName(x.Still)),true);
                db.Save(new Film{Id=x.Id,Root=root,Path=x.Path,Title=x.Title,Group=x.Group,Episode=x.Episode,Season=x.Season,Still=x.Still,EpisodeTitle=x.EpisodeTitle,Duration=x.Duration,Stamp=x.Stamp,Width=x.Width,Height=x.Height,Audio=x.Audio,Codec=x.Codec,Range=x.Range});
            }
            cinema.Play(f.Id,56);
        }
        else cinema.Play("demo",18);
        await Task.Delay(2300);
        async Task Frame(string name)
        {
            await Task.Delay(550);
            var region=RectangleToScreen(ClientRectangle);
            log($"{name}: bounds={region} layer={layer.Bounds} video={surface.Bounds} "+await js("[pstate?.pos,pstate?.playing,pstate?.video,pstate?.volume,full,getComputedStyle($('.dock')).opacity,innerWidth,innerHeight]"));
            if(surface.Bounds!=ClientRectangle||layer.Bounds!=region||!layer.Visible)throw new Exception("geometry mismatch");
            using(var png=File.Create(Path.Combine(output,"layer-"+name+".png")))
                await layer.View.CoreWebView2.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png,png);
            var top=GetAncestor(WindowFromPoint(new Point(region.Left+region.Width/2,region.Top+region.Height/2)),2);
            log($"front={GetForegroundWindow()==layer.Handle}, layerOnTop={top==layer.Handle}, ownerOnTop={top==Handle}");
            if(top!=layer.Handle&&top!=Handle){log("background: capture skipped");return;}
            using var image=new Bitmap(region.Width,region.Height);
            using(var g=Graphics.FromImage(image))g.CopyFromScreen(region.Location,Point.Empty,region.Size);
            image.Save(Path.Combine(output,"player-"+name+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
        await js("control('pause');wake()");await Task.Delay(600);await Frame("shown");
        await js("playerAction(null,'stats')");await Frame("stats");log("diagnostics="+await js("pstate.stats"));
        if(await js("pstate.stats?.shown>0&&!!$('.statsPanel dl')")!="true")throw new Exception("play diagnostics");
        await js("tracks('stats')");
        await js("stage.classList.add('immersive')");await Frame("hidden");
        await js("wake();previewAt({clientX:innerWidth*.45})");
        for(int i=0;i<50&&await js("$('#preview img').naturalWidth>0")!="true";i++)await Task.Delay(100);
        await Frame("thumbnail");
        if(await js("$('#preview img').naturalWidth>0")!="true")throw new Exception("thumbnail missing");
        await js("clearPreview();tracks('episodes')");await Frame("queue");
        log("episodes="+await js("[$$('.queue button').length,pstate.segments]"));
        if(media!=null&&await js("$$('.queue img').some(im=>im.naturalWidth>0)&&!$$('.queue img').some(im=>im.complete&&!im.naturalWidth)")!="true")throw new Exception("queue thumbnails");
        await js("tracks('episodes');playerAction(null,'mini')");await Frame("mini");
        if(!mini||!TopMost)throw new Exception("mini");
        await js("playerAction(null,'mini')");await Frame("restored");
        if(mini||Size!=new Size(1240,780))throw new Exception("mini restore");
        await js("control('pause');control('rate',1.25)");await Task.Delay(800);
        await js("holdBoost('key')");await Task.Delay(1000);
        if(await js("pstate.rate===3")!="true")throw new Exception("boost");
        await js("releaseBoost()");await Task.Delay(700);
        if(await js("pstate.rate===1.25")!="true")throw new Exception("rate restore");
        await js("control('pause');control('aspect',1)");await Frame("ratio");
        await js("control('aspect',0)");
        await js("stage.dispatchEvent(new PointerEvent('pointermove',{bubbles:true}));tracks('rate')");await Frame("rate");
        await js("tracks('rate');control('pause');post('full')");await Task.Delay(4100);await Frame("full-hidden");
        await js("stage.dispatchEvent(new PointerEvent('pointermove',{bubbles:true}))");await Frame("full-shown");
        await js("post('full')");await Task.Delay(600);
        Size=new Size(970,710);await Frame("small");
        await cinema.Stop();await Task.Delay(500);
        if(layer.Visible||!web.Visible||full)throw new Exception("player cleanup");
    }
}
#endif
