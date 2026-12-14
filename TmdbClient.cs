using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
namespace Luma;

sealed partial class Metadata(Library db,Action<string,int,int> report,HttpClient? client=null,Library? settings=null)
{
    readonly string key=(settings??db).Key().Trim();
    HttpClient http=null!;
    static HttpClient Connect()=>new(new HttpClientHandler {
        Proxy=WebRequest.GetSystemWebProxy(), AutomaticDecompression=DecompressionMethods.All,
        AllowAutoRedirect=false
    }){ Timeout=TimeSpan.FromSeconds(20), MaxResponseContentBufferSize=24000000 };

    sealed class Failure(string reason,bool stop=false):Exception(reason)
    {
        public bool Stop=>stop;
    }
    async Task<byte[]> Fetch(string url,bool image,CancellationToken ct)
    {
        string label=image?"TMDB 图片":"TMDB";
        var bearer=key.Contains('.');
        if(!image && !bearer)url+="&api_key="+Uri.EscapeDataString(key);
        for(var attempt=0;;attempt++)
        {
            try
            {
                using var request=new HttpRequestMessage(HttpMethod.Get,url);
                if(!image && bearer)request.Headers.Authorization=new("Bearer",Regex.Replace(key,"(?i)^Bearer +",""));
                using var response=await http.SendAsync(request,ct);
                if(!response.IsSuccessStatusCode)
                {
                    var code=(int)response.StatusCode;
                    if(attempt==0&&code is 502 or 503 or 504){await Task.Delay(700,ct);continue;}
                    throw code switch {
                        401 when !image=>new Failure("TMDB 密钥无效或已过期 (401)",true),
                        403=>new Failure(label+" 拒绝访问 (403)，请检查代理线路",true),
                        407=>new Failure("系统代理需要身份验证 (407)",true),
                        429=>new Failure(label+" 请求过于频繁 (429)，请稍后重试",true),
                        404=>new Failure(label+" 未找到对应资料 (404)"),
                        _=>new Failure($"{label} 服务异常 ({code})")
                    };
                }
                return await response.Content.ReadAsByteArrayAsync(ct);
            }
            catch(OperationCanceledException) when(!ct.IsCancellationRequested)
            {
                if(attempt==0){await Task.Delay(700,ct);continue;}
                throw new Failure(label+" 连接超时，请检查系统代理",true);
            }
            catch(HttpRequestException e)
            {
                if(attempt==0 && e.HttpRequestError is HttpRequestError.ResponseEnded or HttpRequestError.ConnectionError)
                {await Task.Delay(700,ct);continue;}
                throw new Failure(label+(e.HttpRequestError switch {
                    HttpRequestError.NameResolutionError=>" 域名解析失败，请检查 DNS 或代理",
                    HttpRequestError.SecureConnectionError=>" HTTPS 验证失败，请检查证书与系统时间",
                    HttpRequestError.ProxyTunnelError=>" 系统代理无法建立连接",
                    _=>" 连接失败，请检查网络和系统代理"
                }),true);
            }
        }
    }
    async Task<JsonNode> Get(string path,CancellationToken ct)
    {
        var url="https://api.themoviedb.org/3/"+path+(path.Contains('?')?"&":"?")+"language=zh-CN";
        var bytes=await Fetch(url,false,ct);
        try {if(JsonNode.Parse(bytes) is JsonObject obj)return obj;}
        catch(JsonException) { }
        throw new Failure("TMDB 返回的资料格式异常，请检查代理线路");
    }
    async Task<string> Picture(string remote,string size,CancellationToken ct)
    {
        if(!Regex.IsMatch(remote,@"^/[\w-]+\.(jpg|png|webp)$"))return "";
        var name=Library.Hash(size+remote)+Path.GetExtension(remote);
        var path=Path.Combine(db.Cache,name);
        if(!File.Exists(path))
        {
            var bytes=await Fetch("https://image.tmdb.org/t/p/"+size+remote,true,ct);
            if(bytes.Length<100 || !(bytes[0]==255&&bytes[1]==216 || bytes[0]==137&&bytes[1]==80 || bytes.AsSpan().StartsWith("RIFF"u8)))
                throw new Failure("TMDB 图片格式异常，请检查代理线路");
            var temp=path+".part";
            try
            {
                await File.WriteAllBytesAsync(temp,bytes,ct);
                File.Move(temp,path,true);
            }
            finally{File.Delete(temp);}
        }
        return "https://art.local/"+name;
    }
}
