#if PREVIEW
namespace Luma;

sealed partial class Shell
{
    async Task WatchCheck(Func<string,Task<string>> js,Action<string> log)
    {
        var root=Directory.CreateDirectory(Path.Combine(home,"媒体")).FullName;
        db.Add(root);WatchRoots();db.Set("volume","0");
        var dir=Directory.CreateDirectory(Path.Combine(root,"远山")).FullName;
        var original=Path.Combine(AppContext.BaseDirectory,"www","assets","Sintel.mp4");
        var one=Path.Combine(dir,"S01E01.mp4");
        var two=Path.Combine(dir,"S01E02.mp4");
        async Task Scanned(Task? previous)
        {
            for(int i=0;i<120&&worker==previous;i++)await Task.Delay(100);
            if(worker==previous)throw new Exception("watch event lost");
            await worker!;await Task.Delay(350);
        }
        using(var writer=new FileStream(one,FileMode.CreateNew,FileAccess.Write,FileShare.ReadWrite))
        {
            using var input=File.OpenRead(original);
            await input.CopyToAsync(writer);await writer.FlushAsync();
            await Scanned(null);
            if(db.Films().Count!=0)throw new Exception("writer not deferred");
        }
        var last=worker;
        File.WriteAllBytes(one+".aria2",[0]);
        await Scanned(last);
        if(db.Films().Count!=0)throw new Exception("partial retained");
        last=worker;File.Delete(one+".aria2");await Scanned(last);
        var f=db.Films().Single();
        if(f.Width==0||f.Fingerprint.Length!=64)throw new Exception("media not probed");
        log("Writer deferred, sidecar removal detected and imported: "+f.Width);
        db.Record(f.Id,12,f.Duration,false);db.Star(f.Group,true);
        last=worker;File.Move(one,Path.Combine(dir,"远山.S01E01.1080p.mp4"));await Scanned(last);
        var moved=db.Films().Single();
        if(moved.Id==f.Id||db.Last(moved.Id)?.Position!=12||db.Last(f.Id)!=null)throw new Exception("progress migration");
        log("Rename detected with progress preserved");
        last=worker;cinema.Play(moved.Id,2);File.Copy(original,two);
        await Task.Delay(5000);
        if(worker!=last||db.Films().Count!=1)throw new Exception("scan during playback");
        await cinema.Stop();db.Record(moved.Id,moved.Duration,moved.Duration,true);await Scanned(last);
        if(db.Films().Count!=2||await js("$('.wide .caption span')?.textContent.includes('下一集')&&focusItem(all[0]).episode===2")!="true")throw new Exception("next episode");
        log("Playback deferral and next episode shelf passed");
        last=worker;File.Move(two,Path.Combine(dir,"S01E03.mp4"));await Scanned(last);
        if(await js("!$('.wide')&&seasonSummary(episodes(all[0])).gaps==='2'")!="true")throw new Exception("crossed gap");
        log("Gap stops continuation; episode number change does not inherit history");
        db.Set("scan","off");WatchRoots();last=worker;File.Copy(original,two);await Task.Delay(4500);
        if(worker!=last)throw new Exception("disabled monitor");
        log("Monitoring disabled successfully");
    }
}
#endif
