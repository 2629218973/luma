using CliWrap;
using CliWrap.Buffered;
using System.Text.Json;
using System.Globalization;
namespace Luma;

sealed record Segment(string Kind,double Start,double End);

sealed partial class Scanner
{
    internal static async Task<string?> InspectFile(string tool,string[] arguments,CancellationToken ct)
    {
        var exe=Path.Combine(AppContext.BaseDirectory,"tools",tool+".exe");
        if(!File.Exists(exe)) throw new InvalidOperationException("缺少视频扫描组件："+tool);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            var result=await Cli.Wrap(exe).WithArguments(arguments).WithValidation(CommandResultValidation.None)
                .ExecuteBufferedAsync(timeout.Token);
            return result.ExitCode==0?result.StandardOutput:null;
        }
        catch(OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
    }
    async Task Inspect(Film f,CancellationToken ct)
    {
        var text=await InspectFile("ffprobe",["-v","error","-show_entries","format=duration:stream=codec_type,width,height,codec_name,color_transfer,channels,channel_layout:stream_disposition=attached_pic:chapter=start_time,end_time:chapter_tags=title","-of","json","-i",f.Path],ct);
        if(text==null)return;
        try
        {
            using var data=JsonDocument.Parse(text);
            var root=data.RootElement;
            if(root.TryGetProperty("format",out var format)&&format.TryGetProperty("duration",out var d)&&double.TryParse(d.ToString(),CultureInfo.InvariantCulture,out var seconds)&&double.IsFinite(seconds)) f.Duration=seconds;
            static string Field(JsonElement e,string key)=>e.TryGetProperty(key,out var val)?val.ToString():"";
            var streams=root.GetProperty("streams").EnumerateArray().ToList();
            foreach(var stream in streams.Where(s=>Field(s,"codec_type")=="video"&&(!s.TryGetProperty("disposition",out var disp)||Field(disp,"attached_pic")!="1")).Take(1))
            {
                f.Width=stream.TryGetProperty("width",out var w)?w.GetInt32():0;
                f.Range=Field(stream,"color_transfer") switch {"smpte2084"=>"HDR · PQ","arib-std-b67"=>"HDR · HLG","bt709"=>"SDR",_=>""};
                f.Height=stream.TryGetProperty("height",out var h)?h.GetInt32():0;
                f.Codec=stream.TryGetProperty("codec_name",out var codec)?codec.ToString().ToUpperInvariant():"";
            }
            f.Audio=string.Join(" / ",streams.Where(s=>Field(s,"codec_type")=="audio").Select(s=>{
                var layout=Field(s,"channel_layout").Split('(')[0];
                var channels=layout switch {"stereo"=>"2.0","mono"=>"1.0","" when Field(s,"channels")!=""=>Field(s,"channels")+" 声道",_=>layout};
                return (Field(s,"codec_name").ToUpperInvariant()+" "+channels).Trim();
            }).Distinct());
            List<Segment> chapters=[];
            if(root.TryGetProperty("chapters",out var ch))foreach(var chapter in ch.EnumerateArray())
            {
                if(!chapter.TryGetProperty("tags",out var tags)||!double.TryParse(Field(chapter,"start_time"),CultureInfo.InvariantCulture,out var start)||
                    !double.TryParse(Field(chapter,"end_time"),CultureInfo.InvariantCulture,out var end))continue;
                var kind=Field(tags,"title").Trim().ToLowerInvariant() switch {
                    "opening" or "op" or "intro" or "片头" or "片头曲" or "opening credits"=>"intro",
                    "ending" or "ed" or "outro" or "片尾" or "片尾曲" or "end credits" or "credits"=>"outro",_=>""};
                if(kind!=""&&start>=0&&end<=f.Duration+1&&end-start is >=5 and <=360)chapters.Add(new(kind,start,end));
            }
            f.Chapters=chapters.ToArray();
        }
        catch(Exception e) when(e is JsonException or KeyNotFoundException or InvalidOperationException) { return; }
        if(f.Still.Length>0 || (f.Episode==0 && f.Back.Length>0)) return;
        var name=f.Id+f.Stamp+".jpg";
        var image=Path.Combine(db.Cache,name);
        if(!File.Exists(image)) await InspectFile("ffmpeg",["-nostdin","-loglevel","error","-ss",(f.Duration*.48).ToString("F2",CultureInfo.InvariantCulture),"-i",f.Path,"-map","0:V:0","-frames:v","1","-vf","scale=1440:-2","-q:v","3","-y",image],ct);
        if(File.Exists(image)) f.Still="https://art.local/"+name;
    }
}
