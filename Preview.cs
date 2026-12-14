#if PREVIEW
using Microsoft.Web.WebView2.Core;
namespace Luma;

sealed partial class Shell
{
    async Task Preview()
    {
        var output=Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,"artifacts","LumaBuild")).FullName;
        var log=Path.Combine(output,"run.txt");
        void Log(string value)=>File.AppendAllText(log,value+Environment.NewLine);
        var browser=web.CoreWebView2;
        Task<string> JS(string code)=>(cinema.Active?layer.View.CoreWebView2:browser).ExecuteScriptAsync(code);
        async Task Snap(string name,string code="")
        {
            if(code.Length>0)await JS(code);
            await Task.Delay(950);
            Log(name+": "+await JS("[innerWidth,innerHeight,document.body.innerText.slice(0,105),document.querySelectorAll('.card').length,document.querySelector('main')?.scrollWidth]"));
            using var file=File.Create(Path.Combine(output,name+".png"));
            await (cinema.Active?layer.View.CoreWebView2:browser).CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,file);
        }
        try
        {
            File.WriteAllText(log,"Luma UI checks\n");
            if(launchCheck)
            {
                await LaunchCheck(output,JS,Log);Log("finished");return;
            }
            if(Environment.GetEnvironmentVariable("LUMA_RESPONSE_TEST")=="1")
            {
                await ResponseCheck(JS,Log);Log("finished");return;
            }
            if(Environment.GetEnvironmentVariable("LUMA_WATCH_TEST")=="1")
            {
                await WatchCheck(JS,Log);Log("finished");return;
            }
            if(Environment.GetEnvironmentVariable("LUMA_PLAYER_TEST")=="1")
            {
                await PlayerCheck(output,JS,Log);Log("finished");return;
            }
            if(Environment.GetEnvironmentVariable("LUMA_PREVIEW_LIBRARY")=="1")
            {
                using var actual=new Library(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LumaCinema"));
                Send("library",actual.Snapshot());
                await Task.Delay(600);
                await Snap("movies-home","go('home')");
                await Snap("home-arrange","editLayout()");
                if(await JS("(()=>{const a=$('#arrange'),g=$('.grip'),d=new DataTransfer();for(const t of ['dragstart','dragover','drop','dragend'])g.dispatchEvent(new DragEvent(t,{bubbles:true,cancelable:true,dataTransfer:d,clientY:a.getBoundingClientRect().bottom-1}));return a.lastElementChild.dataset.key==='feature'})()")!="true")throw new Exception("layout drag");
                await JS("$('.arranger [data-do=resetHome]').click()");
                await JS("$('.part [data-do=down]').click();$('.part[data-key=feature] .switch').click();$('.arranger [data-do=dismiss]').click()");
                if(await JS("!!$('.homeSections>.hero:first-child')")!="true")throw new Exception("layout cancel");
                await JS("editLayout();$('.part [data-do=down]').click();$('.part[data-key=feature] .switch').click();$('.part[data-key=series] .switch').click();$('.arranger [data-do=saveHome]').click()");
                await Task.Delay(500);
                using(var check=new Library(home))if(check.Get("homeLayout")!="resume,-feature,latest,liked,-movie,series")throw new Exception("layout persistence");
                var snapshot=System.Text.Json.JsonSerializer.SerializeToNode(actual.Snapshot(),Library.Json)!;
                snapshot["options"]!["homeLayout"]=db.Get("homeLayout");Send("library",snapshot);
                await Snap("home-custom");
                if(await JS("!$('.hero')&&$$('.row h2').at(-1).textContent==='剧集'")!="true")throw new Exception("layout apply");
                await JS("editLayout();$('.arranger [data-do=resetHome]').click();$('.arranger [data-do=saveHome]').click()");await Task.Delay(450);
                if(await JS("state.options.homeLayout===defaultLayout")!="true")throw new Exception("layout reset");
                Send("library",actual.Snapshot());await Task.Delay(500);Log("Layout cancel, save, reopen and reset passed");
                await Snap("movies-gaps","go('detail',all.find(f=>f.episode===11).id);$('.seasonList').scrollIntoView()");
                if(await JS("$('.gaps')?.textContent.includes('1–10')")!="true")throw new Exception("local gaps");
                await Snap("movies-season","go('detail',all.find(f=>episodes(f).some(e=>e.season===2)).id);season=1;render();$('.seasonList').scrollIntoView()");
                if(await JS("byId.get($('.actions [data-do=play]').dataset.id).season===1")!="true")throw new Exception("season play");
                await Snap("movies-wall","go('series')");
                await Snap("movies-all","go('films')");
                Log("posters="+await JS("$$('.card img').map(x=>x.naturalWidth)"));
                await Snap("movies-film","go('movie')");
                await Snap("movies-feature","go('detail',all.find(x=>!x.episode).id)");
                Log("movie="+await JS("[$('h1').textContent,$('.backdrop').naturalWidth]"));
                await Snap("movies-search","go('search');query='冬城猎凶';render()");
                Log("search="+await JS("[$$('.card').length,$('.caption b')?.textContent]"));
                foreach(var (name,selector) in new[]{("movies-show","episodes(x).some(e=>e.season===2)"),("movies-solo","x.episode===11"),("movies-rain","episodes(x).length===3"),("movies-new","episodes(x).length===4"),("movies-winter","x.title==='冬城猎凶'")})
                {
                    await Snap(name,$"go('detail',all.find(x=>{selector}).id)");
                    Log("actual="+await JS("[all.length,season,$$('.ep').length,$('.backdrop').naturalWidth,$('.epstill img').naturalWidth]"));
                    if(await JS("$('.backdrop').naturalWidth>0&&$('.epstill img').naturalWidth>0")!="true")throw new Exception("image loading failed");
                }
                await Snap("movies-art","go('detail',all.find(f=>album(f).logo).id)");
                await Snap("movies-people","go('detail',all.find(f=>album(f).people.length>5).id);page.scrollTop=$('.actor').getBoundingClientRect().top-165");
                await Snap("movies-gallery","$('.scene').click()");
                if(await JS("$('.lightbox img').naturalWidth>0")!="true")throw new Exception("gallery");
                await Snap("movies-posters","dismiss();posters(all.find(f=>album(f).posters.length>1))");
                if(await JS("$$('.picker img').every(x=>x.naturalWidth>0)&&!!$('.picker')")!="true")throw new Exception("poster choices");
                await Snap("movies-actor-search","dismiss();$('.actor').click()");
                if(await JS("$$('.card').length>0&&view==='search'")!="true")throw new Exception("cast search");
                Size=new Size(970,710);
                await Snap("movies-compact","go('detail',all.find(f=>album(f).logo).id)");
                Log("finished");return;
            }
            db.Set("volume","0");
            await Snap("home");
            await Snap("detail","go('detail','demo')");
            await Snap("settings","go('settings')");
            await JS("$('[data-do=maintenance]').click()");await Task.Delay(350);
            await JS("$('[data-do=savePoint]').click();$('.maintenance form').requestSubmit()");await Task.Delay(500);
            if(await JS("!!$('[data-do=restorePoint]')")!="true")throw new Exception("maintenance panel");
            await Snap("maintenance","$('[data-do=restorePoint]').click()");
            await JS("$('.maintenance form').requestSubmit()");await Task.Delay(600);
            if(await JS("!!$('[data-do=undoRestore]')")!="true")throw new Exception("restore dialog");
            await JS("dismiss();$('[data-id=hardware]').click()");await Task.Delay(400);
            await JS("go('home');document.querySelector('.scene').click()");
            for(int attempt=0;attempt<32;attempt++)
            {
                await Task.Delay(250);
                if(await JS("pstate?.stats?.shown>0")=="true")break;
            }
            Log("Software check "+await JS("[pstate?.stats,pstate?.pos,pstate?.playing,pstate?.video]"));
            if(await JS("pstate?.stats?.decoder==='软件解码'&&pstate.stats.shown>0")!="true")throw new Exception("software decode");
            Log("Maintenance confirmations and software playback passed");
            Log("play "+await JS("[pstate?.pos,pstate?.playing,pstate?.volume,pstate?.video]"));
            await Snap("controls","control('pause');tracks('rate')");
            await cinema.Stop();
            db.Set("hardware","on");
            Log("position "+db.Last("demo"));
            var root=Directory.CreateDirectory(Path.Combine(home,"影片")).FullName;
            var show=Directory.CreateDirectory(Path.Combine(root,"群山之间 (2021)","Season 01")).FullName;
            var original=Path.Combine(AppContext.BaseDirectory,"www","assets","Sintel.mp4");
            File.Copy(original,Path.Combine(show,"S01E02.mp4"));
            File.Copy(original,Path.Combine(show,"S01E01.mp4"));
            File.WriteAllText(Path.Combine(show,"S01E01.srt"),"1\n00:00:01,000 --> 00:00:50,000\n映屿 · 字幕测试\n");
            File.WriteAllText(Path.Combine(show,"S01E01.nfo"),"<episodedetails><title>雪线</title><plot>山谷迎来了第一场雪。</plot></episodedetails>");
            var names=new[]{"远山","星间旅行","寂静之地","逐浪","极夜","夏日来信"};
            for(var i=0;i<names.Length;i++)
            {
                var stem=Path.Combine(root,names[i]+"."+(2012+i));
                File.Copy(original,stem+".mp4");
                var img=Path.Combine(Environment.CurrentDirectory,"artifacts","film"+i+".jpg");
                if(File.Exists(img)) { File.Copy(img,stem+"-poster.jpg");File.Copy(img,stem+"-fanart.jpg"); }
                File.WriteAllText(stem+".nfo",$"<movie><title>{names[i]}</title><year>{2012+i}</year><rating>{7.1+i*.4:F1}</rating><genre>剧情</genre><actor><name>程一</name></actor><plot>为了寻找失踪的好友，三位故人时隔多年再次踏上旅途。</plot></movie>");
            }
            db.Add(root); Sync(); await worker!;
            var films=db.Films();var first=films.First(x=>x.Episode==1);
            Log($"films={films.Count} duration={first.Duration} still={first.Still} season={first.Season} ep={first.EpisodeTitle} groups={films.Select(x=>x.Group).Distinct().Count()}");
            if(films.Count!=8||first.Still.Length==0||first.EpisodeTitle!="雪线")throw new InvalidOperationException("scan regression");
            var nfo=Path.Combine(show,"S01E01.nfo");
            File.Move(nfo,nfo+".bak");
            var absent=Path.Combine(show,"S01E02.mp4");
            File.Move(absent,absent+".bak");
            Sync();await worker!;
            if(db.Find(first.Id)?.EpisodeTitle!="雪线"||db.Films().Count(f=>f.Missing)!=1)throw new InvalidOperationException("offline regression");
            File.Move(absent+".bak",absent);
            Sync();await worker!;
            Log("missing after remount="+db.Films().Count(f=>f.Missing));
            await Snap("wall","go('movie')");
            await Snap("search","go('search');query='程一';render()");
            Log("filter="+await JS("filter.rating='8 分以上';results();document.querySelectorAll('.card').length"));
            await Snap("series","go('detail','"+first.Id+"')");
            await JS("document.querySelector('.actions .heart').click()");
            await Snap("favorites","go('favorites')");
            db.Set("subtitleStyle","3");
            cinema.Play(first.Id,12);
            await Task.Delay(1600);
            if(await JS("pstate.subs?.length>0")!="true")throw new Exception("external subtitle detection");
            Log("warm subtitle preset and local SRT track loaded");
            await Task.Delay(2300);await cinema.Stop();
            using(var reopened=new Library(home)) Log("reopen "+reopened.Last(first.Id)+" films="+reopened.Films().Count);
            cinema.Play(first.Id,-1);await Task.Delay(2200);
            Log("resumed "+await JS("pstate?.pos"));
            FullScreen(true);await Task.Delay(500);Log("full="+await JS("[full,innerWidth,innerHeight]"));
            await JS("playerAction(null,'next')");await Task.Delay(1900);
            Log("next "+await JS("[pstate?.f?.episode,pstate?.video,pstate?.playing,full]"));
            if(!full||await JS("pstate?.f?.episode===2&&pstate.video>0&&full")!="true")throw new Exception("fullscreen next episode");
            await JS("playerAction(null,'sub')");await Task.Delay(350);
            if(await JS("vidMenu==='sub'&&$('#trackmenu').childElementCount>=3")!="true")throw new Exception("subtitle list");
            await JS("playerKeys(new KeyboardEvent('keydown',{key:'Escape'}))");
            if(await JS("vidMenu===''&&full")!="true")throw new Exception("escape menu");
            WindowState=FormWindowState.Minimized;await Task.Delay(500);
            WindowState=FormWindowState.Normal;await Task.Delay(700);
            Log($"restored: overlay={layer.Visible} size={layer.Bounds==RectangleToScreen(ClientRectangle)}");
            if(!layer.Visible||layer.Bounds!=RectangleToScreen(ClientRectangle))throw new Exception("restore");
            cinema.Play(first.Id,first.Duration-4);
            await Task.Delay(2100);
            if(await JS("!$('#cue').hidden&&$('#cue').dataset.kind==='next'")!="true")throw new Exception("countdown");
            await Task.Delay(5200);
            if(!full||await JS("pstate?.f?.episode===2&&pstate.video>0&&full")!="true"||db.Last(first.Id)?.Watched!=true)throw new Exception("autoplay failed");
            Log("autoplay, countdown, watched and fullscreen passed");
            cinema.Play(first.Id,first.Duration-3);
            await Task.Delay(1600);
            await JS("$('#cue [data-id=cancelNext]').click()");
            await Task.Delay(3400);
            if(cinema.Active||full||layer.Visible)throw new Exception("cancel autoplay failed");
            Log("cancel autoplay passed");
            FullScreen(false);await cinema.Stop();
            Size=new Size(960,625);
            await Snap("compact","go('home')");
            await Snap("filter","go('movie');document.querySelector('.select').click()");
            await VerifyMetadata(first,Log);
            await VerifyNumbered(root,original,Log);
            Log("finished");
        }
        catch(Exception e){Log(e.ToString());}
        finally{Close();}
    }
    async Task VerifyNumbered(string root,string original,Action<string> log)
    {
        var folder=Directory.CreateDirectory(Path.Combine(root,"新剧")).FullName;
        var path=Path.Combine(folder,"09 4K.mp4");
        File.Copy(original,path);
        var scanner=new Scanner(db,(_,_,_)=>{});
        await scanner.Run(default);
        var old=db.Films().Single(x=>x.Path==path);
        if(old is not {Title:"新剧",Episode:9,Season:1})throw new Exception("single number misclassified");
        db.Record(old.Id,14,52,false);db.Star(old.Group,true);
        File.Copy(original,Path.Combine(folder,"10-4K.mp4"));
        await scanner.Run(default);
        var first=db.Find(old.Id)!;
        if(first.Title!="新剧"||first.Episode!=9||first.Season!=1||first.Added!=old.Added||db.Last(first.Id)?.Position!=14||
            !System.Text.Json.JsonSerializer.Serialize(db.Snapshot()).Contains(first.Group)||db.Films().Count(x=>x.Group==first.Group)!=2)
            throw new Exception("numbered migration failed");
        var favorites=System.Text.Json.JsonSerializer.SerializeToElement(db.Snapshot()).GetProperty("favorites").EnumerateArray().Select(x=>x.GetString()).ToArray();
        if(!favorites.Contains(first.Group)||first.Group!=old.Group)throw new Exception("favorite migration failed");
        db.SetFolderSeason(folder,2);
        await scanner.Run(default);await scanner.Run(default);
        if(db.Films().Count(x=>x.Group==first.Group&&x.Season==2)!=2||
            Scanner.Parse(root,Path.Combine(folder,"第二季","01 4K.mp4")) is not {Title:"新剧",Season:2,Episode:1}||
            Scanner.Parse(root,Path.Combine(root,"新剧 第二季","10-4K.mp4")) is not {Title:"新剧",Season:2,Episode:10}||
            Scanner.Parse(root,Path.Combine(folder,"S01E11.2025.2160p.WEB-DL.mkv")) is not {Title:"新剧",Season:1,Episode:11}||
            Scanner.Parse(root,Path.Combine(root,"1917.2019.4K.mp4"),true) is not {Title:"1917",Episode:0})throw new Exception("season parsing failed");
        log("Numbered files, migration, favorites, resume, season override and rescan passed");
    }
    async Task VerifyMetadata(Film first,Action<string> log)
    {
        db.SetKey("fixture");
        using var client=new HttpClient(new Fixture());
        await new Metadata(db,(_,_,_)=>{},client).Run(true,CancellationToken.None);
        using var reopened=new Library(home);
        var f=reopened.Find(first.Id)!;
        if(f.Title!="群山之间" || f.Rating!=8.6 || f.Cast!="江晓" || f.EpisodePlot!="山谷迎来了第一场雪。" ||
            !File.Exists(Path.Combine(db.Cache,Path.GetFileName(f.Poster))) || !File.Exists(Path.Combine(db.Cache,Path.GetFileName(f.Back))) ||
            reopened.Films().First(x=>x.Episode==2).EpisodeTitle!="山口")throw new InvalidOperationException("metadata regression");
        log("TMDB fixture: search, cast, rating, artwork cache, episode merge and reopen passed");
    }
    sealed class Fixture:HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            var uri=request.RequestUri!;
            var data=uri.AbsolutePath switch
            {
                "/3/search/tv"=>"""{"results":[{"id":37,"name":"群山之间","first_air_date":"2021-01-10"}]}""",
                "/3/tv/37"=>"""{"id":37,"name":"群山之间","vote_average":8.6,"credits":{"cast":[{"name":"江晓"}]},"poster_path":"/a.jpg","backdrop_path":"/b.jpg"}""",
                "/3/tv/37/season/1"=>"""{"episodes":[{"episode_number":1,"overview":"单集介绍"},{"episode_number":2,"name":"山口"}]}""",
                _=>"""{"results":[]}"""
            };
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=uri.Host=="image.tmdb.org"?
                new ByteArrayContent(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"www","assets","poster.jpg"))):new StringContent(data)});
        }
    }
}
#endif
