using BoltAction.Mobile;
using CoreGraphics;
using Foundation;
using UIKit;
using WebKit;

namespace BoltAction.Apple;

/// <summary>Where the iPhone app starts.</summary>
internal static class Program { private static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate)); }

/// <summary>Tells iOS which class looks after the window.</summary>
[Register("AppDelegate")]
public sealed class AppDelegate : UIApplicationDelegate
{
    public override bool FinishedLaunching(UIApplication application, NSDictionary? options) => true;
}

/// <summary>Makes the window with the web view.</summary>
[Register("SceneDelegate")]
public sealed class SceneDelegate : UIResponder, IUIWindowSceneDelegate
{
    [Export("window")] public UIWindow? Window { get; set; }

    /// <summary>The app is opened.</summary>
    [Export("scene:willConnectToSession:options:")]
    public void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions options)
    {
        if (scene is not UIWindowScene s) return;
        Window = new UIWindow(s) { RootViewController = new GameController() };
        Window.MakeKeyAndVisible();
    }
}

/// <summary>The only screen of the app: a web view that shows the page of the game. The game itself runs beside it in this process.</summary>
public sealed class GameController : UIViewController, IPhone
{
    private static readonly UIColor Night = UIColor.FromRGB(0x07, 0x09, 0x0D);
    private WKWebView _web = null!;
    private NSObject? _keyboard;
    private nfloat _covered;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = Night;
        var how = new WKWebViewConfiguration { AllowsInlineMediaPlayback = true, MediaTypesRequiringUserActionForPlayback = WKAudiovisualMediaTypes.None };
        how.UserContentController.AddScriptMessageHandler(new Ear(), "game");
        _web = new WKWebView(View.Bounds, how) { Opaque = false, BackgroundColor = Night, NavigationDelegate = new Guide() };
        _web.ScrollView.ScrollEnabled = false;
        _web.ScrollView.Bounces = false;
        _web.ScrollView.ContentInsetAdjustmentBehavior = UIScrollViewContentInsetAdjustmentBehavior.Never;
        View.AddSubview(_web);
        // The page gets lower while the keyboard is there, so that the field stays in view
        _keyboard = UIKeyboard.Notifications.ObserveWillChangeFrame((_, e) =>
        {
            var part = View.ConvertRectFromView(e.FrameEnd, null);
            _covered = CGRect.Intersect(part, View.Bounds) is { IsEmpty: false } hidden && part.Bottom >= View.Bounds.Bottom ? hidden.Height : 0;
            View.SetNeedsLayout();
        });

        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "BoltAction");
        Directory.CreateDirectory(folder);
        Bridge.Start(this, folder);
        var page = NSBundle.MainBundle.GetUrlForResource("index", "html", "web")!;
        _web.LoadFileUrl(page, page.RemoveLastPathComponent());
    }

    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        var all = View!.Bounds;
        _web.Frame = new CGRect(0, 0, all.Width, all.Height - _covered);
    }

    public override UIStatusBarStyle PreferredStatusBarStyle() => UIStatusBarStyle.LightContent;

    /// <summary>Hears the messages of the page.</summary>
    private sealed class Ear : NSObject, IWKScriptMessageHandler
    {
        /// <summary>Passes a message on to the game.</summary>
        [Export("userContentController:didReceiveScriptMessage:")]
        public void DidReceiveScriptMessage(WKUserContentController all, WKScriptMessage message) => Bridge.Receive(message.Body.ToString()!);
    }

    /// <summary>Keeps the web view on the game's own page.</summary>
    private sealed class Guide : WKNavigationDelegate
    {
        /// <summary>The page is the only one that is ever shown.</summary>
        public override void DecidePolicy(WKWebView web, WKNavigationAction action, Action<WKNavigationActionPolicy> decide) =>
            decide(action.Request.Url.IsFileUrl ? WKNavigationActionPolicy.Allow : WKNavigationActionPolicy.Cancel);

        /// <summary>The phone took the page away to save memory. The game still runs, and fills a new one.</summary>
        public override void ContentProcessDidTerminate(WKWebView web) => web.Reload();
    }

    // ==================================================================== The phone

    /// <summary>Passes messages to the page.</summary>
    public void Post(string json) => BeginInvokeOnMainThread(() => _web.EvaluateJavaScript($"receive({json})", null!));

    /// <summary>Opens the phone's list of apps to send a file to.</summary>
    public void Share(string path) => BeginInvokeOnMainThread(() =>
    {
        var sheet = new UIActivityViewController([NSUrl.FromFilename(path)], null!);
        // An iPad shows it beside something
        if (sheet.PopoverPresentationController is { } beside)
        {
            beside.SourceView = View!;
            beside.SourceRect = new CGRect(View!.Bounds.GetMidX(), View.Bounds.GetMidY(), 1, 1);
            beside.PermittedArrowDirections = 0;
        }
        (PresentedViewController ?? this).PresentViewController(sheet, true, null);
    });

    /// <summary>Opens a link in the browser.</summary>
    public void OpenLink(string address) => BeginInvokeOnMainThread(() =>
    {
        if (address.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && NSUrl.FromString(address) is { } url)
            UIApplication.SharedApplication.OpenUrl(url, new UIApplicationOpenUrlOptions(), null);
    });

    /// <summary>Copies a text.</summary>
    public void Copy(string text) => BeginInvokeOnMainThread(() => UIPasteboard.General.String = text);
    /// <summary>Keeps the screen on, or lets it go dark again.</summary>
    public void KeepAwake(bool on) => BeginInvokeOnMainThread(() => UIApplication.SharedApplication.IdleTimerDisabled = on);
    /// <summary>An iPhone has no back button, and apps there do not close themselves.</summary>
    public void Leave() { }
}
