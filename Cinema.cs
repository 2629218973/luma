using LibVLCSharp.Shared;
using System.Text.Json;
namespace Luma;

// UI owns the window handle and presentation. Native calls share one serial
// background queue, including polling and disposal, so they never race Stop.
sealed class Cinema(Library db,Panel surface, Action<string,object?> notify)
{
    Task tail=Task.CompletedTask;
    PlaybackCore? core;
    int request;
    bool polling,closing;
    string? opening;
    public bool Active {get;private set;}
    public bool Busy=>Active||opening!=null;
    public string? LibraryMessage {get;private set;}
    internal static Film? Following(Film f,IEnumerable<Film> films)=>f.Episode==0?null:films.FirstOrDefault(x=>
        !x.Missing&&x.Group==f.Group&&x.Season==f.Season&&x.Episode==f.Episode+1);

    Task Queue(Action work)=>tail=tail.ContinueWith(_=>work(),CancellationToken.None,TaskContinuationOptions.None,TaskScheduler.Default);
#if PREVIEW
    internal Task SimulateSlowOpen()=>Queue(()=>Thread.Sleep(5500));
    internal long WarmupMs=-1;
#endif
    public async void WarmUp()
    {
        var ui=SynchronizationContext.Current!;
        core=new PlaybackCore(db,(epoch,type,data)=>ui.Post(_=>Receive(epoch,type,data),null));
#if PREVIEW
        var started=Environment.TickCount64;
#endif
        try{await Queue(core.Prepare);}catch(Exception){ /* Play retries with a visible error. */ }
#if PREVIEW
        WarmupMs=Environment.TickCount64-started;
#endif
    }
    void Receive(int epoch,string type,object? data)
    {
        if(closing||epoch!=request)return;
        if(type=="playing")
        {
            var loaded=(PlaybackStart)data!;
            LibraryMessage=loaded.Library;
            data=loaded.Info;
            Active=true;opening=null;
            notify("opening",false);
        }
        if(type=="stopped")
        {
            Active=false;opening=null;LibraryMessage=null;
            notify("opening",false);
        }
        notify(type,data);
    }
    public async void Play(string key,double start)
    {
        if(closing||opening==key)return;
        if(core==null)WarmUp();
        var handle=surface.Handle;
        var epoch=Interlocked.Increment(ref request);
        opening=key;
        notify("opening",true);
        try
        {
            await Queue(()=>{
                if(epoch!=Volatile.Read(ref request))return;
                core!.Play(key,start,handle,epoch,()=>epoch==Volatile.Read(ref request));
            });
        }
        catch(Exception e)
        {
            if(epoch!=request||closing)return;
            await Stop();
            if(!Busy&&!closing)notify("error",e is FileNotFoundException?"视频文件不可用，请检查所在磁盘":"视频打开失败，请检查文件和解码设置");
        }
    }
    public async void Tick()
    {
        if(polling||!Active||opening!=null||closing)return;
        polling=true;
        var epoch=request;
        try{await Queue(()=>{if(epoch==Volatile.Read(ref request))core!.Tick();});}
        catch(Exception){if(epoch==request){await Stop();if(!closing&&!Busy)notify("error","播放中断，请重新打开视频");}}
        finally{polling=false;}
    }
    public async void Control(string action,double value)
    {
        if(!Active||opening!=null||closing)return;
        var epoch=request;
        string? subtitle=null;
        if(action=="subtitle")
        {
            using var file=new OpenFileDialog{Filter="字幕|*.srt;*.ass;*.ssa;*.vtt;*.sub"};
            if(file.ShowDialog(surface)!=DialogResult.OK||closing)return;
            subtitle=new Uri(file.FileName).AbsoluteUri;
        }
        try{await Queue(()=>{if(epoch==Volatile.Read(ref request))core!.Control(action,value,subtitle);});}
        catch(Exception){if(epoch==request&&!closing)notify("error","播放操作未完成");}
    }
    public async Task Stop()
    {
        if(closing||!Busy)return;
        var epoch=Interlocked.Increment(ref request);
        var visible=Active;
        Active=false;opening=null;LibraryMessage=null;
        notify("opening",false);
        if(visible)notify("stopped",null);
        try{await Queue(()=>core!.Stop(switching:true,reset:true));}
        catch(Exception){if(epoch==request&&!closing)notify("error","未能保存播放进度");}
        if(visible&&epoch==request&&!closing)notify("progressSaved",null);
    }
    public Task CloseAsync()
    {
        closing=true;Interlocked.Increment(ref request);
        return Queue(()=>core?.Dispose());
    }
}

sealed record PlaybackStart(string Library,object Info);

sealed class PlaybackCore(Library db,Action<int,string,object?> dispatch) : IDisposable
{
    int epoch;
    IntPtr handle;
    Func<bool> current=()=>false;
    void send(string type,object? data)=>dispatch(epoch,type,data);
    LibVLC? engine;
    MediaPlayer? player;
    string id="";
    double duration, target;
    int elapsed, attempts;
    PlaybackAnalysis? analysis;
    string? next;
    bool autoplay;
    int aspect;
    string style="";
    volatile string decoder="";
    bool software;
    void DecodeLog(object? sender,LogEventArgs args)
    {
        if(software||args.Module!="avcodec"||!args.Message.Contains("hardware decoding",StringComparison.OrdinalIgnoreCase))return;
        var line=args.Message;
        if(!line.StartsWith("Using ",StringComparison.OrdinalIgnoreCase))return;
        decoder=line.Contains("D3D11",StringComparison.OrdinalIgnoreCase)?"D3D11VA · 硬件":
            line.Contains("DXVA2",StringComparison.OrdinalIgnoreCase)?"DXVA2 · 硬件":"硬件解码";
    }
    static readonly string[] Ratios=["","16:9","4:3","239:100"];
    public void Prepare()
    {
        var selected=db.Get("subtitleStyle","0");
        var cpu=db.Get("hardware")=="off";
        if(style!=selected||software!=cpu){engine?.Dispose();engine=null;style=selected;software=cpu;}
        decoder=software?"软件解码":"自动 · 尚未确认";
        var size=style switch {"1"=>20,"2"=>12,_=>16};
        if(engine==null)
        {
            var folder=Path.Combine(AppContext.BaseDirectory,"libvlc","win-x64");
            Core.Initialize(folder);
            var cache=Path.Combine(folder,"plugins","plugins.dat");
            engine=new LibVLC(File.Exists(cache)?"--plugins-cache":"--reset-plugins-cache","--no-video-title-show","--no-metadata-network-access","--stats",software?"--avcodec-hw=none":"--avcodec-hw=any",
                "--freetype-rel-fontsize="+size,"--freetype-color="+(style=="3"?16771230:16777215),
                "--freetype-background-opacity="+(style=="4"?150:0));
            engine.Log+=DecodeLog;
        }
    }
    public void Play(string key,double start,IntPtr window,int token,Func<bool> valid)
    {
        Stop(switching:true);
        epoch=token;handle=window;current=valid;
        if(!valid())return;
        var film=db.Find(key);
        var path=key=="demo"?Path.Combine(AppContext.BaseDirectory,"www","assets","Sintel.mp4"):film?.Path;
        if(!File.Exists(path)) throw new FileNotFoundException("视频文件不可用，请检查所在磁盘");
        Prepare();
        if(!valid())return;
        id=key;
        var siblings=film is {Episode:>0}?db.Series(film.Group).Where(x=>x.Season==film.Season&&!x.Missing).ToList():[];
        var following=film!=null?Cinema.Following(film,siblings):null;
        next=following?.Id;
        autoplay=next!=null&&db.Get("autoplay")!="off";
        var detect=db.Get("segments")!="off";
        var peer=detect&&film!=null?following??siblings.Where(x=>x.Episode!=film.Episode).MinBy(x=>Math.Abs(x.Episode-film.Episode)):null;
        duration=film?.Duration??52.2;
        var prev=db.Last(key);
        target=start>=0 ? start : db.Get("resume")!="off" && prev is {Watched:false} ? prev.Position : 0;
        elapsed=attempts=0;
        var library=JsonSerializer.Serialize(new{type="library",data=db.PlaybackSnapshot(key)},Library.Json);
        using var media=new Media(engine!,new Uri(path));
        var p=new MediaPlayer(engine!){Hwnd=handle,EnableKeyInput=false,EnableMouseInput=false,EnableHardwareDecoding=!software};
        player=p;
        if(!valid())return;
        if(!p.Play(media))throw new IOException("无法播放此视频");
        if(!valid())return;
        p.Volume=int.TryParse(db.Get("volume"),out var volume)?volume:60;
        analysis=new PlaybackAnalysis(db.Cache,(kind,data)=>dispatch(token,kind,data));
        analysis.Start(path,key,film,peer);
        send("playing",new PlaybackStart(library,new {id,duration,target,next,autoplay,aspect,segments=detect?film?.Chapters:[]}));
    }
    public void Tick()
    {
        if(player is not {} p) return;
        if(p.State is VLCState.Error or VLCState.Ended)
        {
            if(p.State==VLCState.Error){Stop();send("error","无法解码此视频");return;}
            else if(autoplay && next!=null && db.Find(next) is {Missing:false} upcoming && File.Exists(upcoming.Path))
            {
                Stop(true,true);
                try{Play(upcoming.Id,-1,handle,epoch,current);return;}
                catch(Exception){Stop(switching:true);send("stopped",new{id,ended=true});send("error","下一集暂时无法播放");return;}
            }
            Stop(p.State==VLCState.Ended); return;
        }
        if(p.Length>0) duration=p.Length/1000d;
        if(aspect!=0&&p.VoutCount>0&&p.AspectRatio!=Ratios[aspect])p.AspectRatio=Ratios[aspect];
        if(target>0 && p.IsSeekable && p.IsPlaying)
        {
            p.Time=(long)(target*1000); target=0;
        }
        if(++elapsed%16==0) Save();
        if(elapsed%4==0)
        {
            using var source=p.Media;
            if(source!=null){var stats=source.Statistics;send("diagnostics",new {decoder,shown=stats.DisplayedPictures,lost=stats.LostPictures});}
        }
        var pos=Math.Max(0,p.Time/1000d);
        if(pos<=0 && !p.IsPlaying && p.State!=VLCState.Paused && ++attempts>=100)
        { Stop();send("error","视频打开超时");return; }
        send("tick",new {pos,duration,playing=p.IsPlaying,video=p.VoutCount,rate=p.Rate,volume=p.Volume,audio=p.AudioTrack,sub=p.Spu,
            tracks=p.AudioTrackDescription?.Where(x=>x.Id>=0).Select(x=>new {x.Id,x.Name}).ToArray(),
            subs=p.SpuDescription?.Where(x=>x.Id>=0).Select(x=>new {x.Id,x.Name}).ToArray()});
    }
    public void Control(string action,double value,string? subtitle)
    {
        if(player is not {} p) return;
        switch(action)
        {
            case "preview": analysis?.Preview(value);break;
            case "cancelNext": autoplay=false;break;
            case "aspect": aspect=Math.Clamp((int)value,0,Ratios.Length-1);p.AspectRatio=Ratios[aspect];break;
            case "pause": p.Pause(); Save(); break;
            case "seek": target=0; p.Time=(long)(Math.Clamp(value,0,duration)*1000); break;
            case "rate": p.SetRate((float)value); break;
            case "volume": p.Volume=(int)value; db.Set("volume",((int)value).ToString()); break;
            case "audio": p.SetAudioTrack((int)value); break;
            case "sub": p.SetSpu((int)value); break;
            case "subtitle" when subtitle!=null:p.AddSlave(MediaSlaveType.Subtitle,subtitle,true);break;
        }
    }
    void Save(bool ended=false)
    {
        if(player is not {} p) return;
        var time=p.Time/1000d;
        if(!ended && (time<.2 || target>0)) return;
        db.Record(id,ended?duration:time,duration,ended || (duration>0 && time>=duration*.97));
    }
    public void Stop(bool ended=false,bool switching=false,bool reset=false)
    {
        if(reset)aspect=0;
        if(player is not {} p) return;
        try{analysis?.Dispose();analysis=null;Save(ended);}
        finally{player=null;try{p.Stop();}finally{p.Dispose();}}
        if(!switching)aspect=0;
        if(!switching)send("stopped",new {id,ended});
    }
    public void Dispose() { Stop(); engine?.Dispose(); }
}
