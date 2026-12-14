using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
namespace Luma;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var instance=new Mutex(true,@"Local\LumaCinemaDesktop",out var first);
        if(!first) return;
        try
        {
            Application.Run(new Shell());
        }
        catch(Exception e) { MessageBox.Show(e.Message,"映屿 · 启动失败"); }
    }
}

sealed partial class Shell : Form
{
    readonly string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LumaCinema");
    readonly WebView2 web = new(){ Dock=DockStyle.Fill,DefaultBackgroundColor=Color.FromArgb(13,14,18) };
    readonly Panel surface=new(){BackColor=Color.Black,Visible=false,Dock=DockStyle.Fill};
    readonly PlaybackLayer layer=new();
    LaunchCover? cover;
    bool layerReady;
    string? pendingPlay;
    readonly System.Windows.Forms.Timer pulse=new(){Interval=250};
    readonly CancellationTokenSource lifetime=new();
    readonly Library db;
    readonly Cinema cinema;
    readonly LibraryWatch watch=new();
    void WatchRoots()=>watch.Reset(db.Get("scan")=="off"?[]:db.Roots());
    Task? worker;
    bool closing,ready,full;
    Rectangle normal;
    FormWindowState prior;
    bool mini;
    Rectangle beforeMini;
    Size minimum;
    FormWindowState miniPrior;
    DateTime next=DateTime.UtcNow.AddMinutes(10);
    long checkRoots;
    bool checkingRoots;
    async void CheckRoots()
    {
        checkingRoots=true;
        try
        {
            if(await Task.Run(db.RefreshAvailability)&&!closing)
            {
                WatchRoots();Snapshot();
                if(db.Get("scan")!="off")watch.Retry();
            }
        }
        catch(Exception) when(closing){}
        finally{checkingRoots=false;checkRoots=Environment.TickCount64+10000;}
    }

    public Shell()
    {
#if PREVIEW
        home=Directory.CreateTempSubdirectory("Luma-QA-").FullName;
        ShowInTaskbar=false;
        if(launchCheck)TopMost=true;else Opacity=0;
#endif
        Text="映屿";
        FormBorderStyle=FormBorderStyle.None;
        BackColor=web.DefaultBackgroundColor;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
        var scale=DeviceDpi/96d;
        MinimumSize=new Size(Math.Min(screen.Width,(int)(690*scale)),Math.Min(screen.Height,(int)(495*scale)));
        Size=new Size(Math.Min((int)(screen.Width*.91),(int)(1360*scale)),Math.Min((int)(screen.Height*.91),(int)(864*scale)));
        StartPosition=FormStartPosition.CenterScreen;
        Controls.Add(web); Controls.Add(surface); surface.BringToFront();
        db=Library.OpenDesktop(home,()=>MessageBox.Show("本地数据库无法打开。要从已验证的恢复点恢复吗？原文件将单独保留。","映屿 · 片库恢复",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes);
        cinema=new Cinema(db,surface,Send);
#if PREVIEW
        if(launchCheck)PrepareLaunchCheck();
#endif
        cover=new LaunchCover(db.Get("motion")!="off");
        Controls.Add(cover);cover.BringToFront();
        Shown+=async (_,_)=>
        {
            try { cover?.Update();cinema.WarmUp();await Initialize(); }
            catch(Exception e) {
                if(closing)return;
#if PREVIEW
                File.WriteAllText("failure.txt",e.ToString());
#else
                MessageBox.Show(e.Message,"映屿 · 界面启动失败");
#endif
                Close();
            }
        };
        Resize+=(_,_)=>LayoutVideo();
        LocationChanged+=(_,_)=>LayoutVideo();
        Activated+=(_,_)=>{if(layer.Visible&&cinema.Active)layer.View.Focus();};
        pulse.Tick+=(_,_)=>
        {
            if(cinema.Active)
            {
                cinema.Tick();
            }
            if(cinema.Busy||worker is {IsCompleted:false})return;
            if(!checkingRoots&&Environment.TickCount64>checkRoots)CheckRoots();
            if(DateTime.UtcNow>next)
            {
                next=DateTime.UtcNow.AddMinutes(10);
                WatchRoots();
                if(db.Get("scan")!="off") Sync();
                else if(db.Get("online")=="on") Sync(metadataOnly:true);
            }
            else if(watch.Take(out var reconnect))
            {
                if(reconnect)WatchRoots();
                Sync(automatic:true);
            }
        };
    }

    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
    {
        if(cover!=null&&(keyData&Keys.Alt)==0){cover.Skip();return true;}
        return base.ProcessCmdKey(ref msg,keyData);
    }
    void RevealHome()
    {
        var animated=cover?.Animated==true;
#if PREVIEW
        if(launchCheck)RecordHandoff();
#endif
        cover?.Dispose();cover=null;
        Send("reveal",animated);
    }
    internal void WindowEdge(int hit)
    {
        if(hit is <10 or >17 || full || WindowState!=FormWindowState.Normal)return;
        var msg=Message.Create(Handle,0xA1,hit,unchecked((Cursor.Position.Y<<16)|(Cursor.Position.X&0xffff)));
        DefWndProc(ref msg);
    }
    async Task Initialize()
    {
#if PREVIEW
        if(launchCheck&&int.TryParse(Environment.GetEnvironmentVariable("LUMA_BOOT_DELAY"),out var delay))
            await Task.Delay(delay,lifetime.Token);
#endif
        var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(home,"webview"));
        if(closing)return;
        await SetupView(web,env,false);
        if(closing)return;
        layer.Owner=this;
        layer.Bounds=RectangleToScreen(ClientRectangle);
        _=layer.Handle;
        await SetupView(layer.View,env,true);
    }
    async Task SetupView(WebView2 view,CoreWebView2Environment env,bool player)
    {
        await view.EnsureCoreWebView2Async(env);
        if(closing)return;
        var c=view.CoreWebView2;
        var address=player?"https://luma.local/playback.html":"https://luma.local/index.html";
        c.Settings.AreDefaultContextMenusEnabled=false;
        c.Settings.AreBrowserAcceleratorKeysEnabled=false;
        c.Settings.IsZoomControlEnabled=false;
        c.Settings.IsStatusBarEnabled=false;
        c.Settings.IsNonClientRegionSupportEnabled=!player;
        c.Settings.AreDevToolsEnabled=false;
        c.SetVirtualHostNameToFolderMapping("luma.local",Path.Combine(AppContext.BaseDirectory,"www"),CoreWebView2HostResourceAccessKind.Deny);
        var artwork=db.Cache;
#if PREVIEW
        if(Environment.GetEnvironmentVariable("LUMA_PREVIEW_LIBRARY")=="1")
            artwork=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LumaCinema","artwork");
#endif
        c.SetVirtualHostNameToFolderMapping("art.local",artwork,CoreWebView2HostResourceAccessKind.DenyCors);
        c.NavigationStarting+=(_,e)=>e.Cancel=e.Uri!=address;
        if(!player)c.NavigationCompleted+=(_,e)=>
        {
            var loaded=e.IsSuccess;
            if(!closing&&cover!=null)BeginInvoke(()=>CheckStartup(loaded));
        };
        c.NewWindowRequested+=(_,e)=>e.Handled=true;
        c.WebMessageReceived+=(_,e)=>
        {
            if(e.Source!=address)return;
            var payload=e.WebMessageAsJson;
            BeginInvoke(()=>
            {
                if(closing)return;
                try
                {
                    using var msg=JsonDocument.Parse(payload);
                    if(player)
                    {
                        var action=msg.RootElement.GetProperty("action").GetString();
                        if(action=="ready"){layerReady=true;ShowPlayback();return;}
                        if(!cinema.Active||action is not ("stop" or "play" or "control" or "mini" or "full" or "max" or "min" or "close" or "edge" or "drag"))return;
                    }
                    HandleMessage(msg.RootElement);
                }
                catch(Exception error){Send("error",error.Message);}
            });
        };
        c.Navigate(address);
    }
    async void CheckStartup(bool loaded)
    {
        // A missing script or a failed initial snapshot must not leave an endless cover.
        if(loaded)await Task.Delay(TimeSpan.FromSeconds(15));
        if(closing||cover==null)return;
        if(WindowState==FormWindowState.Minimized){Resize+=CheckRestored;return;}
        MessageBox.Show(this,"首页未能正常加载，请检查程序旁的 www 文件夹后重新打开。","映屿");
        Close();
        void CheckRestored(object? sender,EventArgs e)
        {
            if(WindowState==FormWindowState.Minimized)return;
            Resize-=CheckRestored;CheckStartup(true);
        }
    }
    void ShowPlayback()
    {
        if(!layerReady||pendingPlay==null||!cinema.Active||closing)return;
        LayoutVideo();
        var c=layer.View.CoreWebView2;
        c.PostWebMessageAsJson(cinema.LibraryMessage!);
        c.PostWebMessageAsJson(pendingPlay);
        c.PostWebMessageAsJson(JsonSerializer.Serialize(new{type="full",data=full}));
        c.PostWebMessageAsJson(JsonSerializer.Serialize(new{type="mini",data=mini}));
        pendingPlay=null;
        if(WindowState!=FormWindowState.Minimized&&!layer.Visible)layer.Show();
        layer.View.Focus();
    }
    void Send(string type,object? data)
    {
        if(closing || IsDisposed) return;
        if(InvokeRequired){ BeginInvoke(()=>Send(type,data));return; }
        if(type=="progressSaved"){Snapshot();return;}
        var json=JsonSerializer.Serialize(new{type,data},Library.Json);
        if(type=="opening")
        {
            web.CoreWebView2?.PostWebMessageAsJson(json);
            if(layerReady)layer.View.CoreWebView2.PostWebMessageAsJson(json);
            return;
        }
        if(type=="playing")
        {
            surface.Visible=true;surface.BringToFront();web.Visible=false;
            pendingPlay=json;ShowPlayback();return;
        }
        if(type=="stopped")
        {
            pendingPlay=null;
            layer.View.CoreWebView2?.PostWebMessageAsJson(json);
            layer.Hide();Mini(false);FullScreen(false);surface.Visible=false;web.Visible=true;web.Focus();
            if(data!=null)Snapshot();return;
        }
        if(type is "tick" or "diagnostics" or "full" or "mini" or "movement" or "thumbnail" or "segment" || cinema.Active&&type is "error" or "notice")
        {
            if(layerReady&&pendingPlay==null)layer.View.CoreWebView2.PostWebMessageAsJson(json);
            return;
        }
        web.CoreWebView2?.PostWebMessageAsJson(json);
    }
    void Snapshot()=>Send("library",db.Snapshot());
    void LayoutVideo()
    {
        if(closing||!surface.Visible||WindowState==FormWindowState.Minimized)return;
        var bounds=RectangleToScreen(ClientRectangle);
        if(layer.Bounds!=bounds)layer.Bounds=bounds;
    }
    void Mini(bool yes)
    {
        if(mini==yes)return;
        if(yes)
        {
            FullScreen(false);
            minimum=MinimumSize;miniPrior=WindowState;
            beforeMini=miniPrior==FormWindowState.Normal?Bounds:RestoreBounds;
            var area=Screen.FromControl(this).WorkingArea;
            var w=Math.Min(area.Width,420*DeviceDpi/96);
            WindowState=FormWindowState.Normal;
            MinimumSize=new Size(320*DeviceDpi/96,180*DeviceDpi/96);
            Bounds=new Rectangle(area.Right-w-18,area.Bottom-w*9/16-18,w,w*9/16);
        }
        else {MinimumSize=minimum;Bounds=beforeMini;WindowState=miniPrior;}
        TopMost=mini=yes;LayoutVideo();Send("mini",mini);
    }
    void FullScreen(bool yes)
    {
        if(yes==full)return;
        if(yes)Mini(false);
        full=yes;
        if(full)
        {
            prior=WindowState;
            normal=prior==FormWindowState.Normal?Bounds:RestoreBounds;
            var screen=Screen.FromControl(this);
            WindowState=FormWindowState.Normal;
            Bounds=screen.Bounds;
        }
        else {Bounds=normal; WindowState=prior;}
        LayoutVideo();Send("full",full);
    }
    bool drained;
    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        if(!drained)
        {
            e.Cancel=true;
            if(closing)return;
            closing=true; pulse.Stop(); watch.Dispose(); lifetime.Cancel();layer.Hide();Hide();
            var shutdown=cinema.CloseAsync();
            await Task.Yield();
            try{await Task.WhenAll(shutdown,worker??Task.CompletedTask);}
            catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex.GetType().Name);}
            drained=true;Close();return;
        }
        db.Dispose(); job?.Dispose(); lifetime.Dispose(); pulse.Dispose();
        base.OnFormClosing(e);
    }
}
