using CliWrap;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
namespace Luma;

sealed class PlaybackAnalysis(string cache,Action<string,object?> send) : IDisposable
{
    CancellationTokenSource? session,hover;
    string path="",key="";
    readonly string folder=Directory.CreateDirectory(Path.Combine(cache,"previews")).FullName;

    public void Start(string file,string id,Film? film,Film? peer)
    {
        Stop();
        path=file;key=Library.Hash(id+film?.Stamp);
        session=new();
        if(film!=null&&peer!=null&&film.Duration>=600&&peer.Duration>=600)
            _=Find(film,peer,session.Token);
    }
    public void Stop()
    {
        hover?.Cancel();hover?.Dispose();hover=null;
        session?.Cancel();session?.Dispose();session=null;
    }
    public void Dispose()=>Stop();
    public void Preview(double seconds)
    {
        hover?.Cancel();hover?.Dispose();hover=null;
        if(seconds<0||session==null)return;
        hover=CancellationTokenSource.CreateLinkedTokenSource(session.Token);
        _=Thumbnail(path,key,(int)seconds,hover.Token);
    }
    async Task Thumbnail(string file,string hash,int at,CancellationToken ct)
    {
        var name=hash+"-"+at+".jpg";
        var dest=Path.Combine(folder,name);
        var temp=dest+Guid.NewGuid().ToString("N")+".jpg";
        try
        {
            if(!File.Exists(dest))
            {
                await Task.Delay(140,ct);
                var result=await Scanner.InspectFile("ffmpeg",["-nostdin","-v","error","-ss",at.ToString(CultureInfo.InvariantCulture),"-threads","2","-i",file,"-map","0:V:0","-frames:v","1","-vf","scale=320:-2","-q:v","4",temp],ct);
                ct.ThrowIfCancellationRequested();
                if(result==null||!File.Exists(temp))return;
                File.Move(temp,dest,true);
                _=Task.Run(Trim);
            }
            if(!ct.IsCancellationRequested)send("thumbnail",new{at,url="https://art.local/previews/"+name});
        }
        catch(Exception e) when(e is IOException or OperationCanceledException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception){}
        finally{try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    void Trim()
    {
        try
        {
            foreach(var f in new DirectoryInfo(folder).EnumerateFiles("*.jpg").OrderByDescending(x=>x.LastWriteTimeUtc).Skip(1200))f.Delete();
        }
        catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static int Offset(Film f,bool end)=>end?Math.Max(0,(int)f.Duration-210):0;
    async Task<uint[]> Print(Film f,bool end,CancellationToken ct)
    {
        var dest=Path.Combine(folder,Library.Hash(f.Id+f.Stamp+end)+".fp");
        byte[] bytes;
        if(File.Exists(dest))bytes=await File.ReadAllBytesAsync(dest,ct);
        else
        {
            using var data=new MemoryStream();
            var exe=Path.Combine(AppContext.BaseDirectory,"tools","ffmpeg.exe");
            var result=await Cli.Wrap(exe).WithArguments(new[]{"-nostdin","-v","error","-ss",Offset(f,end).ToString(),"-i",f.Path,"-t","210","-map","0:a:0","-ac","1","-ar","11025","-f","chromaprint","-fp_format","raw","pipe:1"})
                .WithStandardOutputPipe(PipeTarget.ToStream(data)).WithValidation(CommandResultValidation.None).ExecuteAsync(ct);
            if(result.ExitCode!=0)return [];
            bytes=data.ToArray();
            if(bytes.Length>0)await File.WriteAllBytesAsync(dest,bytes,ct);
        }
        var hashes=new uint[bytes.Length/4];Buffer.BlockCopy(bytes,0,hashes,0,hashes.Length*4);return hashes;
    }
    // Chromaprint emits a 32-bit fingerprint every 1365 samples at 11025 Hz.
    // Require a long, varied match and leave a small margin before dialogue resumes.
    internal static Segment? Compare(uint[] a,uint[] b,int offset,bool end)
    {
        const double hop=1365d/11025;
        int first=0,best=0;
        for(int delta=240-a.Length;delta<=b.Length-240;delta++)
        {
            int start=Math.Max(0,-delta),limit=Math.Min(a.Length,b.Length-delta),bad=0;
            for(int i=start;i<limit;i++)
            {
                if(BitOperations.PopCount(a[i]^b[i+delta])>8)bad++;else bad=Math.Max(0,bad-1);
                if(bad>=6){start=i+1;bad=0;continue;}
                if(i-start>best){first=start;best=i-start;}
            }
        }
        if(best*hop is <32 or >175||a.Skip(first).Take(best).Distinct().Count()<best*.65)return null;
        return new(end?"outro":"intro",offset+first*hop+2,offset+(first+best)*hop+1);
    }
    async Task Find(Film film,Film peer,CancellationToken ct)
    {
        try
        {
            await Task.Delay(1200,ct);
            foreach(var end in new[]{false,true})
            {
                if(film.Chapters.Any(c=>c.Kind==(end?"outro":"intro")))continue;
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(25));
                var a=await Print(film,end,timeout.Token);var b=await Print(peer,end,timeout.Token);
                var segment=await Task.Run(()=>Compare(a,b,Offset(film,end),end),ct);
                if(segment!=null&&!ct.IsCancellationRequested)send("segment",segment);
            }
        }
        catch(Exception e) when(e is IOException or OperationCanceledException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception){}
    }
}
