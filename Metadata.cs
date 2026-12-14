using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
namespace Luma;

sealed partial class Metadata
{
    string imageError="";
    bool pauseImages;
    async Task<string> Art(string path,string size,CancellationToken ct)
    {
        if(pauseImages)return "";
        try {return await Picture(path,size,ct);}
        catch(Failure e){imageError=e.Message;pauseImages=e.Stop;}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){imageError="无法写入本地图片缓存";pauseImages=true;}
        return "";
    }

    async Task<string> Complete(List<Film> files,Film[] members,CancellationToken ct)
    {
        var film=members.FirstOrDefault(f=>f.Tmdb.Length>0)??files[0];
        var lastEpisode=members.Max(x=>x.Episode);
        var completeRun=lastEpisode>=3 && members.Length==lastEpisode && members.Select(x=>x.Episode).Distinct().Count()==lastEpisode;
        var tv=film.Episode>0;
        var result=await Match(film,lastEpisode,completeRun,ct);
        if(result==null)throw new Failure($"《{film.Title}》未唯一匹配，请在编辑资料中指定 TMDB 编号");
        var data=result.Data;
        var id=S(data,"id");
        if(!long.TryParse(id,out var tmdb)||tmdb<=0)throw new Failure("TMDB 条目缺少编号");
        var title=tv?"name":"title";
        var season=tv?SeasonInfo(data,result.Season):null;
        var date=S(data,tv?"first_air_date":"release_date");
        var plot=S(data,"overview");
        if(result.Named){plot=Fill(S(season,"overview"),plot);date=Fill(S(season,"air_date"),date);}
        var cast=Fill(Join(data["credits"]?["cast"]),Join(data["aggregate_credits"]?["cast"]));
        static string Directors(JsonNode? credits)=>string.Join("、",(credits?["crew"]?.AsArray()??[])
            .Where(c=>S(c,"job")=="Director").Select(c=>S(c,"name")).Distinct().Take(8));
        var director=Directors(data["credits"]);
        var posterPath=Fill(S(season,"poster_path"),S(data,"poster_path"));
        var backPath=S(data,"backdrop_path");
        if(film.AutoSeason && !result.Named && result.Season!=film.Season)
        {
            db.SetAutoSeason(film.Group,result.Season);
            files=members.ToList();
            foreach(var f in files)
            {
                f.Season=result.Season;f.AutoSeason=false;
                if(f.Edited||f.FromNfo)continue;
                f.EpisodeTitle=f.EpisodePlot="";
                if(!f.PosterLocked)f.Poster="";
                var local=f.Id+f.Stamp+".jpg";
                f.Still=File.Exists(Path.Combine(db.Cache,local))?"https://art.local/"+local:"";
                f.Source="";
            }
        }
        foreach(var f in files)
        {
            f.Tmdb=id;
            if(tv)f.RemoteSeason=result.Season;
            f.Original=Fill(f.Original,S(data,"original_"+title));
            if(!f.Edited&&!f.FromNfo&&f.Source!="NFO"&&!result.Named)f.Title=Fill(S(data,title),f.Title);
            if(f.Year==0&&int.TryParse(date.Split('-')[0],out var year))f.Year=year;
            f.Plot=Fill(f.Plot,plot);f.Genres=Fill(f.Genres,Join(data["genres"])).Replace("Sci-Fi & Fantasy","科幻奇幻");
            if(tv&&!f.Edited&&f.Source=="TMDB"&&f.Director==Join(data["created_by"]))f.Director="";
            f.Cast=Fill(f.Cast,cast);f.Director=Fill(f.Director,director);
            if(f.Rating==0&&double.TryParse(S(data,"vote_average"),CultureInfo.InvariantCulture,out var rating))f.Rating=rating;
            if(f.Source!="TMDB")f.Source="TMDB · 补全中";
            db.Save(f);
        }
        JsonArray episodes=[];
        Failure? lookupError=null;
        if(tv)
        {
            try
            {
                var detail=await Get($"tv/{tmdb}/season/{result.Season}?append_to_response=credits",ct);
                episodes=detail["episodes"]?.AsArray()??[];
                director=Directors(detail["credits"]);
                cast=Fill(cast,Join(detail["credits"]?["cast"]));
            }
            catch(Failure e){lookupError=e;}
        }
        var credits=members.FirstOrDefault(f=>f.Bangumi>0&&f.Tmdb==id&&f.Cast!="");
        var bgm=credits?.Bangumi??0;
        if(tv&&cast==""&&result.Season==1&&files.Any(f=>f.Cast==""&&f.Genres.Contains("动画"))&&
            S(data,"name") is { Length:>0 } showName && int.TryParse(date.Split('-')[0],out var showYear))
        {
            if(credits!=null){cast=credits.Cast;director=Fill(director,credits.Director);}
            else
            {
                var extra=await AnimationCredits(showName,showYear,lastEpisode,ct);
                bgm=extra.id;cast=extra.cast;director=Fill(director,extra.directors);
            }
        }
        var poster=await Art(posterPath,"w500",ct);
        var back=await Art(backPath,"w1280",ct);
        string problem="";
        int i=0;
        foreach(var f in files)
        {
            ct.ThrowIfCancellationRequested();
            if(files.Count>1)report("补全 · "+film.Title,i++,files.Count);
            var ep=episodes.FirstOrDefault(e=>S(e,"episode_number")==f.Episode.ToString());
            var still=S(ep,"still_path");
            f.Poster=Fill(f.Poster,poster);f.Back=Fill(f.Back,back);
            var missingArt=posterPath.Length>0&&f.Poster==""||backPath.Length>0&&f.Back=="";
            if(ep!=null)
            {
                if(bgm>0&&f.Cast==""&&cast!="")f.Bangumi=bgm;
                f.Cast=Fill(f.Cast,cast);
                f.Director=Fill(f.Director,Fill(director,Directors(ep)));
                var name=S(ep,"name");
                if(!Regex.IsMatch(name,@"^第\s*\d+\s*集$"))f.EpisodeTitle=Fill(f.EpisodeTitle,name);
                f.EpisodePlot=Fill(f.EpisodePlot,S(ep,"overview"));
                var url=await Art(still,"w780",ct);
                missingArt|=still.Length>0&&url.Length==0;
                f.Still=Fill(url,f.Still);
            }
            if(tv&&ep==null)problem=lookupError?.Message??$"《{f.Title}》未找到第 {result.Season} 季第 {f.Episode} 集";
            else if(missingArt)problem=imageError;
            f.Source=tv&&ep==null?"TMDB · 分集待补全":missingArt?"TMDB · 图片待补全":"TMDB";
            var incomplete=f.Cast==""||f.Plot==""||f.Poster==""||f.Back==""||tv&&(f.EpisodeTitle==""||f.EpisodePlot=="");
            f.Retry=f.Source!="TMDB"?DateTimeOffset.UtcNow.ToUnixTimeSeconds()+600:
                incomplete?DateTimeOffset.UtcNow.ToUnixTimeSeconds()+86400:0;
            db.Save(f);
        }
        if(lookupError!=null)throw lookupError;
        return problem;
    }

    public async Task<string> Run(bool force,CancellationToken ct)
    {
        using var owned=client==null?Connect():null;
        http=client??owned!;
        var now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        // Explicit season folders must not contaminate the episode count of a loose numbered run.
        var groups=db.Films().Where(x=>!x.Missing).GroupBy(x=>(x.Group,x.Season,x.AutoSeason)).ToList();
        var warning="";
        bool unavailable=false;
        int i=0;
        foreach(var group in groups)
        {
            ct.ThrowIfCancellationRequested();
            var files=group.Where(x=>force||(x.Source!="TMDB"||x.Retry>0)&&x.Retry<=now).ToList();
            if(files.Count==0)continue;
            report("补全资料",i++,groups.Count);
            try
            {
                var problem=await Complete(files,group.ToArray(),ct);
                if(problem!="")warning=problem;
            }
            catch(Failure e)
            {
                warning=e.Message;
                if(e.Stop){unavailable=true;break;}
                foreach(var f in files.Where(f=>f.Source!="TMDB")){f.Retry=now+600;db.Save(f);}
            }
        }
        if(i>0)db.Set("syncIssue",warning);
        if(!unavailable&&!pauseImages)await Galleries(force,ct);
        return warning;
    }
}
