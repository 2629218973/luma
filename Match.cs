using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
namespace Luma;

sealed partial class Metadata
{
    static string S(JsonNode? n,string field)=>n?[field]?.ToString().Trim()??"";
    static string Norm(string s)=>TitleMatch.Key(s);
    static string Fill(string text,string alt)=>text.Length>0?text:alt;
    static string Join(JsonNode? list,string field="name")=>string.Join("、",(list?.AsArray()??[]).Select(x=>S(x,field)).Where(x=>x.Length>0).Distinct().Take(18));
    record MatchResult(JsonNode Data,int Season,bool Named);
    static JsonNode? SeasonInfo(JsonNode data,int season)=>(data["seasons"]?.AsArray()??[]).FirstOrDefault(s=>S(s,"season_number")==season.ToString());
    async Task<MatchResult?> Match(Film film,int lastEpisode,bool completeRun,CancellationToken ct)
    {
        var tv=film.Episode>0;
        var kind=tv?"tv":"movie";
        var title=tv?"name":"title";
        var date=tv?"first_air_date":"release_date";
        var season=film.RemoteSeason??film.Season;
        int ResolveSeason(JsonNode data)
        {
            if(!film.AutoSeason||film.Edited||film.FromNfo||!completeRun||season!=1)return season;
            var current=SeasonInfo(data,season);
            if(!int.TryParse(S(current,"episode_count"),out var capacity)||capacity>=lastEpisode)return season;
            var alternatives=(data["seasons"]?.AsArray()??[]).Where(x=>S(x,"season_number")!="0"&&
                S(x,"episode_count")==lastEpisode.ToString()&&(film.ParsedYear==0||
                S(x,"air_date").StartsWith(film.ParsedYear.ToString())||S(data,date).StartsWith(film.ParsedYear.ToString()))).ToList();
            return alternatives.Count==1&&int.TryParse(S(alternatives[0],"season_number"),out var inferred)?inferred:season;
        }
        var details=new Dictionary<long,JsonNode>();
        async Task<JsonNode> Details(long id)
        {
            if(details.TryGetValue(id,out var item))return item;
            var append=tv?"credits,aggregate_credits,alternative_titles":"credits,alternative_titles";
            return details[id]=await Get($"{kind}/{id}?append_to_response={append}",ct);
        }
        if(long.TryParse(film.Tmdb,out var known)&&known>0)
        {
            var data=await Details(known);
            var named=tv&&Norm(film.Title)!=Norm(S(data,title));
            return new(data,named?season:ResolveSeason(data),named);
        }
        // Don't send an unexplained sequence number or release initial as a movie search.
        if(!tv&&!film.Edited&&!film.FromNfo && (Regex.IsMatch(film.Title,@"^0\d{1,2}$")||
            film.Year==0&&Regex.IsMatch(film.Title,@"^(?:[a-zA-Z]|\d{1,2})$")))return null;
        async Task<JsonArray> Search(string text)=>(await Get($"search/{kind}?query={Uri.EscapeDataString(text)}&include_adult=false",ct))["results"]?.AsArray()??[];
        var query=TitleMatch.Clean(film.Title);
        if(Norm(query).Length==0)return null;
        var results=await Search(query);
        bool Named(JsonNode? x,string name)=>Norm(S(x,title))==Norm(name)||Norm(S(x,"original_"+title))==Norm(name);
        // A subtitle can be a named season in the main series, even when local files start at S01.
        var parts=Regex.Split(film.Title,@"\s*[：:]\s*",RegexOptions.None);
        if(tv && film.RemoteSeason==null && parts.Length==2 && parts.All(p=>p.Length>0))
        {
            var parents=results.Where(x=>Named(x,parts[0])).ToList();
            if(parents.Count==0)parents=(await Search(parts[0])).Where(x=>Named(x,parts[0])).ToList();
            if(parents.Count==1 && long.TryParse(S(parents[0],"id"),out var parent))
            {
                var show=await Details(parent);
                var matches=(show["seasons"]?.AsArray()??[]).Where(x=>
                    Norm(S(x,"name"))==Norm(parts[1]) && int.TryParse(S(x,"episode_count"),out var count)&&count>=lastEpisode &&
                    (film.Year==0||S(x,"air_date").StartsWith(film.Year.ToString()))).ToList();
                if(matches.Count==1&&int.TryParse(S(matches[0],"season_number"),out var remote))return new(show,remote,true);
            }
        }
        bool SameYear(string value)=>film.Year==0||value.StartsWith(film.Year.ToString(),StringComparison.Ordinal);
        var keys=new HashSet<string>{Norm(query)};
        if(tv&&parts.Length==2)keys.Add(Norm(string.Join("之",parts)));
        IEnumerable<string> Names(JsonNode? x)=>new[]{Norm(S(x,title)),Norm(S(x,"original_"+title))}.Where(n=>n.Length>0);
        var pool=results.ToList();
        List<JsonNode?> Exact()=>pool.Where(x=>Names(x).Any(keys.Contains)).DistinctBy(x=>S(x,"id")).ToList();
        var candidates=Exact();
        if(candidates.Count==0)
        {
            foreach(var alternate in TitleMatch.Alternatives(query).Distinct().Take(2))
            {
                keys.Add(Norm(alternate));
                pool.AddRange(await Search(alternate));
                candidates=Exact();
                if(candidates.Count>0)break;
            }
        }
        bool fuzzy=false;
        if(candidates.Count==0)
        {
            var possible=pool.Where(x=>SameYear(S(x,date))).DistinctBy(x=>S(x,"id")).ToList();
            // Some searches return a translated title without exposing the matched alias.
            if(possible.Count<=3)
            foreach(var item in possible)
            {
                if(!long.TryParse(S(item,"id"),out var aliasId))continue;
                var aliases=(await Details(aliasId))["alternative_titles"]?[tv?"results":"titles"] as JsonArray;
                if(aliases?.Any(a=>keys.Contains(Norm(S(a,"title"))))==true)candidates.Add(item);
            }
            if(candidates.Count==0&&film.Year>0&&!film.Edited&&!film.FromNfo)
            {
                fuzzy=true;
                candidates=possible.Where(x=>Names(x).Any(n=>keys.Any(k=>TitleMatch.Near(n,k)))).ToList();
                if(candidates.Count!=1)return null;
            }
        }
        if(!tv)candidates=candidates.Where(x=>SameYear(S(x,date))).ToList();
        if(candidates.Count is 0 or >5)return null;
        List<MatchResult> viable=[];
        foreach(var candidate in candidates)
        {
            if(!long.TryParse(S(candidate,"id"),out var id))continue;
            var data=await Details(id);
            if(!tv)
            {
                var runtime=int.TryParse(S(data,"runtime"),out var minutes)?minutes:0;
                var localMinutes=film.Duration/60;
                if(fuzzy&&(runtime<=0||localMinutes<=0||Math.Abs(runtime-localMinutes)>Math.Max(5,runtime*.07)))continue;
                if(runtime>0 && localMinutes>0 && Math.Abs(runtime-localMinutes)>Math.Max(12,runtime*.18))continue;
                if(candidates.Count>1 && (runtime<=0||localMinutes<=0))return null;
                viable.Add(new(data,season,false));
                continue;
            }
            var target=ResolveSeason(data);
            var info=SeasonInfo(data,target);
            bool Fits(JsonNode? s)=>int.TryParse(S(s,"episode_count"),out var count)&&count>=lastEpisode;
            if(fuzzy&&(!Fits(info)||lastEpisode<2))continue;
            if(!SameYear(S(candidate,date)) && !SameYear(S(info,"air_date")))continue;
            if((candidates.Count>1 || data["seasons"]!=null)&&!Fits(info))continue;
            viable.Add(new(data,target,false));
        }
        return viable.Count==1?viable[0]:null;
    }
}
