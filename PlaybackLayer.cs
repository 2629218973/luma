using Microsoft.Web.WebView2.WinForms;
namespace Luma;

// The video stays in the owner. A compositor-only window avoids a GDI caption or
// opaque WebView host being painted over the video through transparent pixels.
sealed class PlaybackLayer : Form
{
    public readonly WebView2 View=new(){Dock=DockStyle.Fill,DefaultBackgroundColor=Color.Transparent};
    public PlaybackLayer()
    {
        StartPosition=FormStartPosition.Manual;
        FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;
        AutoScaleMode=AutoScaleMode.None;
        Controls.Add(View);
    }
    protected override CreateParams CreateParams
    {
        get
        {
            var cp=base.CreateParams;
            cp.ExStyle|=0x00200000; // WS_EX_NOREDIRECTIONBITMAP
            return cp;
        }
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if(e.CloseReason==CloseReason.UserClosing && Owner is Shell owner)
        {
            e.Cancel=true;
            owner.BeginInvoke(owner.Close);
        }
        base.OnFormClosing(e);
    }
}
