using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
namespace Luma;

sealed partial class Metadata
{
    // Optional credits only. Never send a TMDB key, file path or local title to this host.
    async Task<(int id,string cast,string directors)> AnimationCredits(string name,int year,int last,CancellationToken ct)
    {
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        async Task<JsonNode?> Request(string path,object? body=null)
        {
            using var request=new HttpRequestMessage(body==null?HttpMethod.Get:HttpMethod.Post,"https://api.bgm.tv/v0/"+path);
            request.Headers.UserAgent.ParseAdd("LumaCinema/1.1 (Windows local library)");
            if(body!=null)request.Content=JsonContent.Create(body);
            using var response=await http.SendAsync(request,limit.Token);
            response.EnsureSuccessStatusCode();
            return JsonNode.Parse(await response.Content.ReadAsByteArrayAsync(limit.Token));
        }
        try
        {
            var results=await Request("search/subjects?limit=10",new{keyword=name,filter=new{type=new[]{2}}});
            if(results?["data"] is not JsonArray items || !int.TryParse(S(results,"total"),out var total)||total>items.Count)return (0,"","");
            var matches=items.Where(x=>S(x,"type")=="2"&&S(x,"date").StartsWith(year+"-",StringComparison.Ordinal)&&
                (Norm(S(x,"name_cn"))==Norm(name)||Norm(S(x,"name"))==Norm(name))&&
                (!int.TryParse(S(x,"eps"),out var count)||count==0||count>=last)).ToList();
            if(matches.Count!=1||!int.TryParse(S(matches[0],"id"),out var id)||id<=0)return (0,"","");
            var characters=await Request($"subjects/{id}/characters") as JsonArray;
            var cast=string.Join("、",(characters??[]).OrderByDescending(x=>S(x,"relation")=="主角")
                .SelectMany(x=>x?["actors"] as JsonArray??[]).Select(a=>S(a,"name")).Where(n=>n!="").Distinct().Take(18));
            var staff=await Request($"subjects/{id}/persons") as JsonArray;
            var directors=string.Join("、",(staff??[]).Where(x=>S(x,"relation") is "总导演" or "导演" or "監督")
                .Select(x=>S(x,"name")).Where(n=>n!="").Distinct().Take(5));
            return (id,cast,directors);
        }
        catch(Exception e) when(!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or IOException)
        {return (0,"","");}
    }
}
