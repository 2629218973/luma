using System.Text.Json.Nodes;
namespace Luma;

sealed record Performer(string Name,string Role,string Photo);
sealed record Gallery(string Logo,string[] Posters,string[] Backs,Performer[] People,long Refresh);

sealed partial class Metadata
{
    async Task Galleries(bool force,CancellationToken ct)
    {
        var now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var groups=db.Films().Where(x=>!x.Missing&&long.TryParse(x.Tmdb,out var n)&&n>0)
            .GroupBy(x=>(x.Episode>0?"tv/":"movie/")+x.Tmdb).ToList();
        int i=0;
        foreach(var group in groups)
        {
            ct.ThrowIfCancellationRequested();
            var old=db.Album(group.Key);
            if(!force&&old?.Refresh>now)continue;
            if(pauseImages)return;
            report("收藏剧照 · "+group.First().Title,i++,groups.Count);
            try
            {
                var extra=group.First().Episode>0?",aggregate_credits":"";
                var data=await Get($"{group.Key}?append_to_response=images,credits{extra}&include_image_language=zh,null,en",ct);
                if(S(data,"id")!=group.First().Tmdb)continue;
                var images=data["images"];
                IEnumerable<string> Paths(string field)=> (images?[field]?.AsArray()??[])
                    .OfType<JsonObject>().OrderBy(x=>S(x,"iso_639_1")== (field=="backdrops"?"":"zh")?0:1)
                    .Select(x=>S(x,"file_path")).Distinct();
                imageError="";
                async Task<string[]> Photos(string field,string size,int max)
                {
                    List<string> urls=[];
                    foreach(var path in Paths(field).Take(max))
                    {
                        var url=await Art(path,size,ct);
                        if(url!="")urls.Add(url);
                    }
                    return urls.ToArray();
                }
                var logo=(await Photos("logos","w500",1)).FirstOrDefault();
                var posters=await Photos("posters","w500",6);
                var backs=await Photos("backdrops","w1280",6);
                List<Performer> people=[];
                foreach(var actor in (data["credits"]?["cast"]?.AsArray()??[]).Concat(data["aggregate_credits"]?["cast"]?.AsArray()??[])
                    .OfType<JsonObject>().Where(x=>S(x,"name")!="").DistinctBy(x=>S(x,"name")).Take(12))
                {
                    var name=S(actor,"name");
                    var photo=await Art(S(actor,"profile_path"),"w185",ct);
                    var role=Fill(S(actor,"character"),S(actor["roles"]?.AsArray().FirstOrDefault(),"character"));
                    people.Add(new(name,role,Fill(photo,old?.People.FirstOrDefault(x=>x.Name==name)?.Photo??"")));
                }
                db.Save(group.Key,new Gallery(logo??old?.Logo??"",posters.Concat(old?.Posters??[]).Distinct().Take(6).ToArray(),
                    backs.Concat(old?.Backs??[]).Distinct().Take(6).ToArray(),people.Count>0?people.ToArray():old?.People??[],
                    now+(imageError==""?604800:3600)));
            }
            catch(Failure e){if(e.Stop)return;}
            catch(InvalidOperationException){ /* Unexpected optional payload; keep the last good gallery. */ }
        }
    }
}
