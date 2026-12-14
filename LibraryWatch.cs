namespace Luma;

// Watcher callbacks only schedule work. The shell consumes requests on its UI
// thread after playback and any previous metadata job have finished.
sealed class LibraryWatch : IDisposable
{
    readonly List<FileSystemWatcher> watchers=[];
    readonly object gate=new();
    long due,first;
    bool restart,enabled;
    int generation;
    public void Reset(IEnumerable<string> roots)
    {
        Dispose();
        var epoch=generation;
        foreach(var root in roots)
        {
            try
            {
                if(!Directory.Exists(root))continue;
                var watcher=new FileSystemWatcher(root){IncludeSubdirectories=true,
                    NotifyFilter=NotifyFilters.DirectoryName|NotifyFilters.FileName|NotifyFilters.Size|NotifyFilters.LastWrite};
                watchers.Add(watcher);
                void Queue(bool error)
                {
                    lock(gate)
                    {
                        if(epoch!=generation)return;
                        restart|=error;
                        var now=Environment.TickCount64;
                        if(first==0)first=now;
                        due=Math.Min(now+3500,first+20000);
                    }
                }
                watcher.Created+=(_,_)=>Queue(false);
                watcher.Deleted+=(_,_)=>Queue(false);
                watcher.Renamed+=(_,_)=>Queue(false);
                watcher.Changed+=(_,e)=>{if(Scanner.IsVideo(e.FullPath)||Path.GetExtension(e.FullPath).ToLowerInvariant() is ".nfo" or ".jpg" or ".png" or ".webp" or ".jpeg")Queue(false);};
                watcher.Error+=(_,_)=>Queue(true);
                watcher.EnableRaisingEvents=true;
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception){ /* periodic scan remains available */ }
        }
        lock(gate)enabled=watchers.Count>0;
    }
    public void Retry()
    {
        lock(gate)if(enabled&&due==0)due=Environment.TickCount64+15000;
    }
    public bool Take(out bool reconnect)
    {
        lock(gate)
        {
            reconnect=false;
            if(due==0||Environment.TickCount64<due)return false;
            reconnect=restart;restart=false;first=due=0;return true;
        }
    }
    public void Dispose()
    {
        lock(gate){generation++;enabled=restart=false;due=first=0;}
        foreach(var watcher in watchers)watcher.Dispose();
        watchers.Clear();
    }
}
