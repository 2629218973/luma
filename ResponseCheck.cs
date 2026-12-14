#if PREVIEW
using System.Diagnostics;
namespace Luma;

sealed partial class Shell
{
    async Task ResponseCheck(Func<string,Task<string>> js,Action<string> log)
    {
        db.Set("volume","0");
        using(var actual=new Library(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LumaCinema")))
        {
            foreach(var r in actual.Roots())db.Add(r);
            foreach(var f in actual.Films())db.Save(f);
        }
        var items=db.Films().Where(x=>x.Title=="剑来"&&x.Season==2).OrderBy(x=>x.Episode).Take(3).ToList();
        items.Insert(0,db.Films().First(x=>x.Title=="火旺"));
        Snapshot();await Task.Delay(2300);
        if(cover!=null||await js("!$('#launch')")!="true")throw new Exception("launch remained visible");
        using var timer=new System.Windows.Forms.Timer{Interval=20};
        var watch=Stopwatch.StartNew();long last=0,max=0;
        timer.Tick+=(_,_)=>{var now=watch.ElapsedMilliseconds;max=Math.Max(max,now-last);last=now;};
        timer.Start();
        foreach(var f in items)
        {
            var start=watch.ElapsedMilliseconds;max=0;
            cinema.Play(f.Id,30);
            var call=watch.ElapsedMilliseconds-start;
            var ok=false;
            for(int i=0;i<600;i++)
            {
                await Task.Delay(100);
                if(await js($"pstate?.id==='{f.Id}'&&pstate?.video>0&&pstate?.pos>29")=="true"){ok=true;break;}
            }
            log($"{f.Title} E{f.Episode} call={call}ms playing={watch.ElapsedMilliseconds-start}ms max UI gap={max}ms ready={ok}");
            if(!ok||max>1500)throw new Exception("playback response regression");
        }
        await cinema.Stop();await Task.Delay(500);
        log($"exit max UI gap={max}ms, background warmup={cinema.WarmupMs}ms");
        max=0;
        var slow=cinema.SimulateSlowOpen();
        await js("$('.actions [data-do=play]').click()");await Task.Delay(750);
        if(!cinema.Busy||await js("!!$('#opening')")!="true")throw new Exception("no loading feedback");
        await js("$('#opening button').click();go('settings')");await Task.Delay(250);
        if(cinema.Busy||await js("!$('#opening')&&view==='settings'")!="true")throw new Exception("cancel failed");
        await slow;await Task.Delay(500);
        if(cinema.Active||layer.Visible||max>1000)throw new Exception("slow open blocked UI or started after cancellation");
        log($"Simulated 5500ms stall, cancellation and navigation passed. Max UI gap={max}ms");
        cinema.Play(items[1].Id,0);cinema.Play(items[1].Id,0);cinema.Play(items[2].Id,0);
        await Task.Delay(1800);
        if(await js($"pstate?.id==='{items[2].Id}'&&pstate.video>0")!="true")throw new Exception("superseded play");
        log("Rapid switches passed");
        await cinema.Stop();
        cinema.Play("missing",0);await Task.Delay(650);
        if(cinema.Busy||layer.Visible||await js("$('#toast').textContent.includes('不可用')")!="true")throw new Exception("missing video");
        log("Missing video returned to library");
    }
}
#endif
