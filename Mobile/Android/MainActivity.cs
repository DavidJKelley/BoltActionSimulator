using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using Android.Views;
using Android.Webkit;
using BoltAction.Mobile;
using Uri = Android.Net.Uri;

namespace BoltAction.Android;

/// <summary>The only screen of the app: a web view that shows the page of the game. The game itself runs beside it in this process.</summary>
[Activity(Label = "@string/app_name", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask, WindowSoftInputMode = SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.UiMode | ConfigChanges.Density | ConfigChanges.FontScale)]
public sealed class MainActivity : Activity, IPhone
{
    private const string Page = "file:///android_asset/web/index.html";
    private const int Choosing = 1;
    private FrameLayout _room = null!;
    private WebView _web = null!;
    private WebMessagePort? _port;
    private IValueCallback? _chosen;

    protected override void OnCreate(Bundle? saved)
    {
        base.OnCreate(saved);
        _room = new FrameLayout(this);
        _room.SetBackgroundColor(global::Android.Graphics.Color.ParseColor("#07090D"));
        SetContentView(_room);
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            // The page stays clear of the bars of the phone, its camera and the keyboard
#pragma warning disable CA1422 // from Android 15 on it is always so
            Window!.SetDecorFitsSystemWindows(false);
#pragma warning restore CA1422
            _room.SetOnApplyWindowInsetsListener(new Edges());
        }
        if (OperatingSystem.IsAndroidVersionAtLeast(33)) OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(0, new BackGesture(Back));
        Bridge.Start(this, FilesDir!.AbsolutePath);
        ShowPage();
    }

    private void ShowPage()
    {
        _port = null;
        _room.RemoveAllViews();
        _web = new WebView(this);
        _web.SetBackgroundColor(global::Android.Graphics.Color.ParseColor("#07090D"));
        var s = _web.Settings;
        (s.JavaScriptEnabled, s.AllowFileAccess, s.AllowContentAccess, s.MediaPlaybackRequiresUserGesture, s.TextZoom) = (true, false, true, false, 100);
        _web.OverScrollMode = OverScrollMode.Never;
        _web.SetWebViewClient(new Client(this));
        _web.SetWebChromeClient(new Chrome(this));
        _room.AddView(_web, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        _web.LoadUrl(Page);
    }

    // ==================================================================== The page

    private sealed class Client(MainActivity owner) : WebViewClient
    {
        /// <summary>The page is there: it gets a line to the game.</summary>
        public override void OnPageFinished(WebView? view, string? url)
        {
            if (view != owner._web || url != Page) return;
            var ends = view!.CreateWebMessageChannel();
            ends[0].SetWebMessageCallback(new Ear());
            owner._port = ends[0];
            view.PostWebMessage(new WebMessage("port", [ends[1]]), Uri.Parse("*")!);
        }

        public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request) => true;

        /// <summary>Android took the page away to save memory. The game still runs, and fills a new one.</summary>
        public override bool OnRenderProcessGone(WebView? view, RenderProcessGoneDetail? detail)
        {
            view?.Destroy();
            if (view == owner._web && !owner.IsDestroyed) owner.ShowPage();
            return true;
        }
    }

    private sealed class Ear : WebMessagePort.WebMessageCallback
    {
        public override void OnMessage(WebMessagePort? port, WebMessage? message) { if (message?.Data is { } text) Bridge.Receive(text); }
    }

    private sealed class Chrome(MainActivity owner) : WebChromeClient
    {
        public override bool OnShowFileChooser(WebView? view, IValueCallback? chosen, FileChooserParams? what)
        {
            owner._chosen?.OnReceiveValue(null);
            owner._chosen = chosen;
            var ask = new Intent(Intent.ActionOpenDocument);
            ask.AddCategory(Intent.CategoryOpenable);
            ask.SetType("*/*");
            try { owner.StartActivityForResult(ask, Choosing); return true; }
            catch (ActivityNotFoundException) { owner._chosen = null; return false; }
        }
    }

    protected override void OnActivityResult(int request, Result result, Intent? data)
    {
        base.OnActivityResult(request, result, data);
        if (request != Choosing) return;
        _chosen?.OnReceiveValue(result == Result.Ok && data?.Data is { } file ? new[] { file } : null);
        _chosen = null;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android30.0")]
    private sealed class Edges : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
        {
            var i = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime());
            v.SetPadding(i.Left, i.Top, i.Right, i.Bottom);
            return WindowInsets.Consumed;
        }
    }

    // ==================================================================== The phone

    [System.Runtime.Versioning.SupportedOSPlatform("android33.0")]
    private sealed class BackGesture(Action back) : Java.Lang.Object, global::Android.Window.IOnBackInvokedCallback { public void OnBackInvoked() => back(); }

    private static void Back() => Bridge.Receive("{\"k\":\"back\"}");

#pragma warning disable CS0672, CA1422 // phones before Android 13 know only this way
    public override void OnBackPressed() => Back();
#pragma warning restore CS0672, CA1422

    protected override void OnPause() { base.OnPause(); _web.OnPause(); }
    protected override void OnResume() { base.OnResume(); _web.OnResume(); }
    protected override void OnDestroy() { _port = null; _web.Destroy(); base.OnDestroy(); }

    public void Post(string json) => RunOnUiThread(() =>
    {
        try { _port?.PostMessage(new WebMessage(json)); }
        catch (Java.Lang.IllegalStateException) { } // the page is just going away
    });

    public void Share(string path) => RunOnUiThread(() =>
    {
        var file = Uri.Parse($"content://{PackageName}.files/{Uri.Encode(FileLender.Lend(path))}")!;
        var send = new Intent(Intent.ActionSend);
        send.SetType(FileLender.TypeOf(path));
        send.PutExtra(Intent.ExtraStream, file);
        send.ClipData = ClipData.NewRawUri(System.IO.Path.GetFileName(path), file);
        send.AddFlags(ActivityFlags.GrantReadUriPermission);
        StartActivity(Intent.CreateChooser(send, System.IO.Path.GetFileName(path)));
    });

    public void OpenLink(string address) => RunOnUiThread(() =>
    {
        if (!address.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
        try { StartActivity(new Intent(Intent.ActionView, Uri.Parse(address))); }
        catch (ActivityNotFoundException) { }
    });

    public void Copy(string text) => RunOnUiThread(() => ((ClipboardManager)GetSystemService(ClipboardService)!).PrimaryClip = ClipData.NewPlainText("Bolt Action", text));
    public void KeepAwake(bool on) => RunOnUiThread(() => { if (on) Window!.AddFlags(WindowManagerFlags.KeepScreenOn); else Window!.ClearFlags(WindowManagerFlags.KeepScreenOn); });
    /// <summary>The app goes to the background, and the game stays as it is.</summary>
    public void Leave() => RunOnUiThread(() => MoveTaskToBack(true));
}
