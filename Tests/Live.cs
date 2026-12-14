using Luma;
using System.Text.Json;

static class Live
{
    public static async Task<int> Run(string[] args)
    {
        if(args.Length==2&&args[0]=="--index-samples"&&Directory.Exists(args[1]))
        {
            using var library=new Library(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LumaCinema"));
            var root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(args[1]));
            var items=library.Films().Where(x=>!x.Missing&&x.Root.Equals(root,StringComparison.OrdinalIgnoreCase)).ToList();
            if(items.Count==0)return 2;
            foreach(var item in items.Where(x=>x.Fingerprint==""))
            {
                using var input=File.OpenRead(item.Path);
                if(input.Length!=item.Size)return 1;
                item.Fingerprint=Scanner.Fingerprint(input);
                library.Save(item);
            }
            Console.WriteLine($"Indexed: {items.Count}, unique hashes: {items.Select(x=>x.Fingerprint).Distinct().Count()}");
            return 0;
        }
        if(args.Length==2&&args[0]=="--upgrade-art"&&File.Exists(Path.Combine(args[1],"library.db")))
        {
            using var target=new Library(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LumaCinema"));
            using var source=new Library(args[1]);
            var before=target.Films();
            var checkedFiles=source.Films().ToDictionary(x=>x.Id);
            foreach(var file in before)
                if(!checkedFiles.TryGetValue(file.Id,out var match)||file.Tmdb!=match.Tmdb||file.Episode!=match.Episode||file.Season!=match.Season||file.Stamp!=match.Stamp||match.Width==0)
                    throw new InvalidOperationException("Unverified file: "+file.Title);
            foreach(var id in before.Select(x=>(x.Episode>0?"tv/":"movie/")+x.Tmdb).Distinct())
            {
                var gallery=source.Album(id)!;
                foreach(var url in gallery.Backs.Concat(gallery.Posters).Concat(gallery.People.Select(x=>x.Photo)).Append(gallery.Logo).Where(x=>x!=""))
                {
                    var dest=Path.Combine(target.Cache,Path.GetFileName(url));
                    if(!File.Exists(dest))File.Copy(Path.Combine(source.Cache,Path.GetFileName(url)),dest);
                }
                target.Save(id,gallery);
            }
            foreach(var f in before)
            {
                var media=checkedFiles[f.Id];
                f.Width=media.Width;f.Height=media.Height;f.Audio=media.Audio;f.Range=media.Range;f.Chapters=media.Chapters;
                target.Save(f);
            }
            Console.WriteLine("Verified upgrade: "+before.Count);return 0;
        }
        if(args.Length!=2||args[0] is not ("--fresh" or "--single")||!Directory.Exists(args[1]))return 2;
        using var settings=new Library(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LumaCinema"));
        if(settings.Get("online")!="on"||settings.Key()=="")return 2;
        var home=Directory.CreateTempSubdirectory("Luma-Fresh-").FullName;
        string state;
        using(var test=new Library(home))
        {
            test.Add(args[1]);
            var skipped=await new Scanner(test,(_,_,_)=>{}).Run(default);
            Console.WriteLine($"Local: {test.Films().Count} files, skipped={skipped}");
            foreach(var g in test.Films().GroupBy(x=>x.Group))Console.WriteLine($"{g.First().Title} {g.First().Year} {g.Count()} files");
            var warning=await new Metadata(test,(s,i,n)=>Console.WriteLine($"{s} {i+1}/{n}"),settings:settings).Run(false,default);
            Console.WriteLine(warning);
            state=JsonSerializer.Serialize(test.Films().OrderBy(x=>x.Id));
        }
        using var reopened=new Library(home);
        await new Scanner(reopened,(_,_,_)=>{}).Run(default);
        var films=reopened.Films();
        bool cached(string url)=>url.StartsWith("https://art.local/")&&File.Exists(Path.Combine(reopened.Cache,Path.GetFileName(url)));
        var stable=state==JsonSerializer.Serialize(films.OrderBy(x=>x.Id));
        foreach(var g in films.GroupBy(x=>x.Group))
        {
            var f=g.First();
            Console.WriteLine($"{f.Title} {f.Year} {f.Tmdb} {f.Source} S{f.Season} Remote={f.RemoteSeason} count={g.Count()} cast={f.Cast.Length} plot={f.Plot.Length} {f.EpisodeTitle} epPlots={g.Count(x=>x.EpisodePlot!="")} poster={cached(f.Poster)} back={cached(f.Back)}");
        }
        if(args[0]=="--single")
        {
            var only=films.Single();
            return stable && only is {Title:"冬城猎凶",Year:2026,Episode:1,Season:1,Source:"TMDB",Edited:false}&&
                only.EpisodeTitle.Length>0&&only.EpisodePlot.Length>0&&cached(only.Poster)&&cached(only.Back)&&cached(only.Still)?0:1;
        }
        foreach(var g in films.GroupBy(x=>(x.Episode>0?"tv/":"movie/")+x.Tmdb))
            if(reopened.Album(g.Key) is {} a)Console.WriteLine($"{g.First().Title} logo={cached(a.Logo)} posters={a.Posters.Count(cached)} gallery={a.Backs.Count(cached)} portraits={a.People.Count(x=>cached(x.Photo))}");
        var ok=films.Count(f=>f.Episode==0)>=1&&films.Count>=37&&films.Select(f=>f.Group).Distinct().Count()>=6&&
            films.All(f=>f.Source=="TMDB"&&cached(f.Poster)&&cached(f.Back)&&f.Cast!=""&&f.Plot!=""&&f.Duration>0&&
                (f.Episode==0||cached(f.Still)&&f.EpisodeTitle!=""&&f.EpisodePlot!=""))&&
            films.Count(f=>f.Title=="剑来"&&f.Season==2&&f.RemoteSeason==2)==27&&
            films.Count(f=>f.Title=="唐朝诡事录：长安"&&f.Episode==11&&f.RemoteSeason==3)==1&&
            films.Count(f=>f.Title=="空枪"&&f.Episode==0&&f.Year==2026)==1&&
            films.Count(f=>f.Title=="冬城猎凶"&&f.Episode==1&&f.Season==1&&f.Year==2026)==1&&
            films.Where(f=>f.Title=="火旺"&&f.Year==2026).Select(f=>f.Episode).Order().SequenceEqual([1,2,3,4])&&
            films.Where(f=>f.Title=="雨霖铃"&&f.Year==2026).Select(f=>f.Episode).Order().SequenceEqual([1,2,3]);
        Console.WriteLine($"metadata={ok} stable={stable}");
        return ok&&stable?0:1;
    }
}
