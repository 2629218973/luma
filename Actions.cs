using System.Text.Json;
namespace Luma;

sealed partial class Shell
{
    CancellationTokenSource? job;
    void HandleMessage(JsonElement msg)
    {
        string Read(string key)=>msg.TryGetProperty(key,out var value)?value.ToString():"";
        var action=Read("action"); var id=Read("id"); var text=Read("text");
        var number=msg.TryGetProperty("value",out var v) && v.TryGetDouble(out var val)?val:0;
        switch(action)
        {
            case "painted": RevealHome();return;
            case "ready":
                Snapshot();
                if(!ready)
                {
                    ready=true; pulse.Start();
#if PREVIEW
                    _=Preview();
#else
                    WatchRoots();
                    if(db.Roots().Count>0) Sync(metadataOnly:db.Get("scan")=="off");
#endif
                }
                return;
            case "close": Close();return;
            case "min": WindowState=FormWindowState.Minimized;return;
            case "edge":WindowEdge((int)number);return;
            case "max":
                if(mini){Mini(false);return;}
                if(full){FullScreen(false);return;}
                MaximizedBounds=new Rectangle(Point.Empty,Screen.FromControl(this).WorkingArea.Size);
                WindowState=WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized;return;
            case "full": FullScreen(!full);return;
            case "mini": if(cinema.Active)Mini(!mini);return;
            case "drag":
                if(!full&&WindowState==FormWindowState.Normal)
                {
                    var drag=Message.Create(Handle,0xA1,2,unchecked((Cursor.Position.Y<<16)|(Cursor.Position.X&0xffff)));
                    DefWndProc(ref drag);
                }
                return;
            case "play": cinema.Play(id,number);return;
            case "stop": _=cinema.Stop();return;
            case "control": cinema.Control(text,number);return;
            case "maintenance": case "savePoint": case "restorePoint": case "undoRestore": case "clearCache":
                if(action!="maintenance"&&(cinema.Busy||worker is {IsCompleted:false})){Send("error","请在播放和扫描结束后重试");return;}
                try
                {
                    if(action=="savePoint"){db.CreatePoint();Send("notice","已创建并校验恢复点");}
                    if(action=="clearCache"){db.ClearPreviews();Send("notice","播放缓存已清理");}
                    if(action is "restorePoint" or "undoRestore")
                    {
                        db.RestorePoint(action=="undoRestore");WatchRoots();db.RefreshAvailability();Snapshot();Send("notice","片库已恢复");
                    }
                    Send("maintenance",db.Maintenance());
                }
                catch(Exception){Send("error","维护未完成，请检查磁盘空间、文件权限和恢复点完整性");}
                return;
            case "star": db.Star(id,number==1);Send("favorite",new{id,on=number==1});return;
            case "forget": db.Forget(id);break;
            case "watched":
                if(number==0) db.Forget(id);
                else { var len=db.Find(id)?.Duration??52.2; db.Record(id,len,len,true); }
                break;
            case "option":
                if(id=="homeLayout"&&text.Length<=100)db.Set(id,text);
                if(id is "resume" or "scan" or "motion" or "online" or "scale" or "contrast" or "sample" or "autoplay" or "rotate" or "segments" or "subtitleStyle" or "hardware") db.Set(id,text);
                if(id=="online"){if(text=="on")Sync(metadataOnly:true,force:true);else job?.Cancel();}
                if(id=="scan"){WatchRoots();if(text=="on"){if(worker is {IsCompleted:false})watch.Retry();else Sync();}}
                break;
            case "key":
                if(worker is {IsCompleted:false}) {Send("error","请先完成或取消扫描");return;}
                db.SetKey(text.Trim()); db.Set("online",text.Trim().Length>0?"on":"off"); db.Set("syncIssue","");
                if(text.Trim().Length>0)Sync(metadataOnly:true,force:true);
                break;
            case "cancel": job?.Cancel();return;
            case "scan": Sync();return;
            case "retry": Sync(metadataOnly:true,force:true);return;
            case "add":
                if(worker is {IsCompleted:false}) { Send("error","请等待当前扫描完成或先取消");return; }
                using(var pick=new FolderBrowserDialog{Description="选择影视目录",UseDescriptionForTitle=true,ShowNewFolderButton=false})
                {
                    if(pick.ShowDialog(this)!=DialogResult.OK) return;
                    db.Add(pick.SelectedPath);WatchRoots();
                    Send("added",null); Sync();
                }
                break;
            case "remove": db.Remove(text);WatchRoots();break;
            case "edit":
                if(worker is {IsCompleted:false}) { Send("error","请先完成或取消扫描");return; }
                if(db.Find(id) is {} edit && !string.IsNullOrWhiteSpace(text))
                {
                    var seasonChanged=int.TryParse(Read("season"),out var local) && edit.Numbered && local is >=0 and <=999 && local!=edit.Season;
                    if(seasonChanged)db.SetFolderSeason(Path.GetDirectoryName(edit.Path)!,local);
                    var remote=int.TryParse(Read("remote"),out var rs)&&rs is >=0 and <=999?rs:edit.RemoteSeason;
                    foreach(var f in db.Films().Where(x=>x.Group==edit.Group))
                    {
                        var changed=f.Tmdb!=Read("tmdb");
                        if(changed)
                        {
                            if(!f.PosterLocked)f.Poster="";
                            f.Back=f.Original="";
                            f.Bangumi=0;
                            f.RemoteSeason=null;
                        }
                        if(changed||f.Season==edit.Season && remote!=edit.RemoteSeason)
                        {
                            f.EpisodeTitle=f.EpisodePlot="";
                            if(!f.PosterLocked)f.Poster="";
                            if(f.Episode>0&&File.Exists(Path.Combine(db.Cache,f.Id+f.Stamp+".jpg")))f.Still="https://art.local/"+f.Id+f.Stamp+".jpg";
                            if(f.Season==edit.Season && remote!=edit.RemoteSeason)f.RemoteSeason=remote;
                        }
                        f.Title=text.Trim(); f.Year=(int)number; f.Tmdb=Read("tmdb"); f.Retry=0; f.Edited=true;
                        f.Genres=Read("genres"); f.Plot=Read("plot"); f.Cast=Read("cast"); f.Director=Read("director");
                        f.Rating=msg.GetProperty("rating").GetDouble(); f.Source="本地编辑"; db.Save(f);
                    }
                    Sync(metadataOnly:!seasonChanged);
                }
                break;
            case "choosePoster":
                if(worker is {IsCompleted:false}){Send("error","请先完成或取消扫描");return;}
                if(db.Find(id) is {} subject && db.Album((subject.Episode>0?"tv/":"movie/")+subject.Tmdb) is {} album && album.Posters.Contains(text))
                    foreach(var item in db.Films().Where(x=>x.Group==subject.Group)){item.Poster=text; item.PosterLocked=true;db.Save(item);}
                break;
            case "poster":
                if(worker is {IsCompleted:false}) { Send("error","请先完成或取消扫描");return; }
                using(var file=new OpenFileDialog{Filter="海报|*.png;*.jpg;*.jpeg;*.webp"})
                {
                    if(file.ShowDialog(this)!=DialogResult.OK || db.Find(id) is not {} selected) return;
                    var scan=new Scanner(db,(_,_,_)=>{});
                    var image=scan.CacheFile(file.FileName);
                    if(image.Length==0)throw new IOException("图片无法读取或大于 24 MB");
                    foreach(var item in db.Films().Where(x=>x.Group==selected.Group)){item.Poster=image; item.PosterLocked=true;db.Save(item);}
                }
                break;
        }
        Snapshot();
    }
    void Sync(bool metadataOnly=false,bool force=false,bool automatic=false)
    {
        if(worker is {IsCompleted:false}){if(force)Send("notice","正在扫描或补全资料");return;}
        job?.Dispose();
        job=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var ct=job.Token;
        bool unchanged=false;
        void Report(string phase,int count,int total)
        {
            if(automatic&&phase=="检查目录")return;
            if(phase=="更新片库") Snapshot();
            Send("status",new{phase,count,total});
        }
        worker=Task.Run(async ()=>
        {
            try
            {
                if(!metadataOnly)
                {
                    Report("检查目录",0,0);
                    var scan=new Scanner(db,Report);
                    var skipped=await scan.Run(ct);
                    if(scan.Pending)watch.Retry();
                    if(automatic&&!scan.Changed){unchanged=true;return;}
                    Snapshot();
                    if(skipped>0)Send("error",$"{skipped} 个目录或文件暂不可用");
                }
                if(db.Get("online")=="on" && db.Key().Length>0)
                {
                    var warning=await new Metadata(db,Report).Run(force,ct);
                    if(warning.Length>0)Send("error",warning);
                    else if(force)Send("notice",db.Films().Count>0?"在线资料已更新":"等待添加影视目录");
                }
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested) { Send("notice","已取消，保留已入库的影片"); }
            catch(Exception e) { Send("error",e is IOException or UnauthorizedAccessException ? "无法读写本地片库或图片缓存" : "更新未完成，请检查目录和资料设置"); }
            finally { if(!unchanged)Snapshot(); Send("status",null); }
        });
    }
}
