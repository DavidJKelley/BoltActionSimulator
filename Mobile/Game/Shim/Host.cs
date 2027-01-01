using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Windows.Controls;
using System.Windows.Media;

namespace BoltAction.Mobile
{
    /// <summary>What the game needs from the phone it runs on. Android, iPhone and the preview each have their own.</summary>
    public interface IPhone
    {
        /// <summary>Hands a list of messages, as JSON, to the function "receive" of the page. Can be called from any thread.</summary>
        void Post(string json);
        /// <summary>Offers a file to other apps, or to be kept.</summary>
        void Share(string path);
        /// <summary>Opens a link in the browser.</summary>
        void OpenLink(string address);
        /// <summary>Copies a text.</summary>
        void Copy(string text);
        /// <summary>Keeps the screen on while there is something to watch.</summary>
        void KeepAwake(bool on);
        /// <summary>The player went back from the first screen.</summary>
        void Leave();
    }

    /// <summary>Carries messages between the game and the page that shows it.</summary>
    public static class Bridge
    {
        private static readonly List<string> Out = [];
        private static IPhone? _phone;

        /// <summary>The phone the game runs on.</summary>
        public static IPhone Phone => _phone ?? throw new InvalidOperationException("The game has not started.");
        /// <summary>Points of the screen for each point of the page.</summary>
        internal static double Dpi { get; private set; } = 2;
        /// <summary>Goes up when the page was loaded again and knows nothing any more, so that everything is sent anew.</summary>
        internal static int Epoch { get; private set; }

        /// <summary>To be called once, before the page is loaded.</summary>
        /// <param name="folder">Where the game may keep its files.</param>
        public static void Start(IPhone phone, string folder)
        {
            if (_phone is not null) { _phone = phone; return; }
            _phone = phone;
            App.App.Prepare(folder);
        }

        /// <summary>Puts a message in the queue. It leaves with the next Flush.</summary>
        internal static void Send(string message) { lock (Out) Out.Add(message); }

        /// <summary>Sends everything in the queue at once.</summary>
        internal static void Flush()
        {
            string all;
            lock (Out)
            {
                if (Out.Count == 0) return;
                all = "[" + string.Join(",", Out) + "]";
                Out.Clear();
            }
            Phone.Post(all);
        }

        private static bool _launched;

        /// <summary>A message from the page. Can be called from any thread.</summary>
        public static void Receive(string json)
        {
            var m = JsonDocument.Parse(json).RootElement.Clone();
            if (m.GetProperty("k").GetString() == "ready")
            {
                Dpi = m.GetProperty("dpr").GetDouble();
                App.Drift.Allowed = !m.GetProperty("still").GetBoolean();
                for (var bold = 0; bold < 2; bold++)
                {
                    var (letters, widths) = (m.GetProperty("letters").GetString()!, m.GetProperty("widths")[bold]);
                    lock (FormattedText.Letters) for (var i = 0; i < letters.Length; i++) FormattedText.Letters[bold][letters[i]] = widths[i].GetDouble();
                }
                lock (Out) Out.Clear();
                Epoch++;
                if (!_launched)
                {
                    _launched = true;
                    new Thread(() => System.Windows.Threading.Dispatcher.Begin(App.App.Launch), 16 * 1024 * 1024) { IsBackground = true, Name = "Game" }.Start();
                    return;
                }
            }
            System.Windows.Threading.Dispatcher.Main?.Post(() => Page.Handle(m));
        }
    }

    /// <summary>Keeps the page the same as the windows and controls here: after every step it is sent what changed.</summary>
    internal static class Page
    {
        private static readonly Dictionary<int, UIElement> Known = [];
        private static int _walk, _epoch, _idle;
        private static bool _asked;
        private static string _stack = "";
        /// <summary>The page that has been given the windows. What belongs to them can only be sent after that.</summary>
        internal static int Epoch => _epoch;
        /// <summary>Something in the tree of controls changed.</summary>
        internal static bool Dirty { get; set; }
        /// <summary>What has to be drawn again.</summary>
        internal static readonly HashSet<FrameworkElement> Invalid = [];

        /// <summary>Sends the page what changed since the last time: windows, controls and drawings.</summary>
        internal static void Flush(bool again = false)
        {
            if (_epoch != Bridge.Epoch)
            {
                (_epoch, Dirty, _stack, _asked) = (Bridge.Epoch, true, "", false);
                Known.Clear();
            }
            if (Dirty)
            {
                Dirty = false;
                _walk++;
                foreach (var w in System.Windows.Window.Stack) Visit(w);
                var gone = Known.Values.Where(e => e.Walk != _walk).ToList();
                foreach (var e in gone) { Known.Remove(e.Id); e.Sent = null; }
                var stack = "[" + string.Join(",", System.Windows.Window.Stack.Select(w => w.Id)) + "]";
                if (stack != _stack) Bridge.Send($"[\"w\",{_stack = stack}]");
                if (gone.Count > 0) Bridge.Send($"[\"x\",[{string.Join(",", gone.Select(e => e.Id))}]]");
            }
            foreach (var e in Invalid.ToList())
                if (!Known.ContainsKey(e.Id)) Invalid.Remove(e);
                else if (e.IsVisible && e.ActualWidth > 0) { Invalid.Remove(e); e.Paint(); }
            // Drawing can change words as well
            if (Dirty && !again) { Flush(true); return; }
            if (Drawing.Forget() is { } ids) Bridge.Send($"[\"dx\",[{ids}]]");
            if (!_asked && CompositionTarget.Wanted)
            {
                _asked = true;
                Bridge.Send($"[\"fr\",{(_idle < 4 ? 0 : 60)}]");
            }
            Bridge.Flush();
        }

        /// <summary>Walks through the tree and sends each control that is new or changed.</summary>
        private static void Visit(UIElement e)
        {
            var fresh = Known.TryAdd(e.Id, e);
            e.Walk = _walk;
            foreach (var kid in e.Kids) Visit(kid);
            if (fresh) (e.Sent, e.Stale) = (null, true);
            if (e.Stale)
            {
                e.Stale = false;
                var json = new Json();
                e.Describe(json);
                var text = json.ToString();
                if (text != e.Sent) Bridge.Send($"[\"e\",{e.Id},{e.Sent = text}]");
                if (fresh && e is FrameworkElement { Draws: true } f) Invalid.Add(f);
            }
            e.SendRows(fresh);
        }

        /// <summary>What the player did on the page, passed on to the control it belongs to.</summary>
        internal static void Handle(JsonElement m)
        {
            switch (m.GetProperty("k").GetString())
            {
                case "ready": break;
                case "frame":
                    _asked = false;
                    var before = Invalid.Count;
                    CompositionTarget.Raise();
                    _idle = Invalid.Count > before ? 0 : _idle + 1;
                    break;
                case "back":
                    if (System.Windows.Window.Stack.Count > 1) System.Windows.Window.Stack[^1].Close();
                    else if (System.Windows.Window.Stack.Count > 0 && !System.Windows.Window.Stack[0].Back()) Bridge.Phone.Leave();
                    break;
                case "help": App.Help.HelpWindow.Open(System.Windows.Window.Stack[^1]); break;
                case var kind when Known.TryGetValue(m.GetProperty("i").GetInt32(), out var e):
                    // A window behind another one gets no more input
                    if (kind is "size" || System.Windows.Window.GetWindow(e) == System.Windows.Window.Stack[^1]) e.Got(kind!, m);
                    break;
            }
        }
    }

    /// <summary>Puts an object together as JSON.</summary>
    internal sealed class Json
    {
        private readonly StringBuilder _b = new("{");
        public Json Raw(string name, string value) { if (_b.Length > 1) _b.Append(','); _b.Append('"').Append(name).Append("\":").Append(value); return this; }
        public Json Text(string name, string? value) => value is null ? this : Raw(name, Num.Quote(value));
        public Json Number(string name, double value) => Raw(name, Num.Text(value));
        public Json Flag(string name, bool value) => value ? Raw(name, "1") : this;
        public override string ToString() => _b + "}";
    }
}

namespace System.Windows.Threading
{
    /// <summary>Without a meaning here: everything runs in the order it came.</summary>
    public enum DispatcherPriority { Background, Normal }

    /// <summary>The thread the game and its windows run on. Dialogs run a loop inside the loop, as in Windows.</summary>
    public sealed class Dispatcher
    {
        internal static Dispatcher? Main { get; private set; }
        private readonly BlockingCollection<Action> _work = new(new ConcurrentQueue<Action>());

        /// <summary>Brings what follows an await back to the game's thread.</summary>
        private sealed class Context(Dispatcher d) : SynchronizationContext
        {
            public override void Post(SendOrPostCallback act, object? state) => d.Post(() => act(state));
            public override void Send(SendOrPostCallback act, object? state) => d.Post(() => act(state));
            public override SynchronizationContext CreateCopy() => this;
        }

        internal static void Begin(Action first)
        {
            var d = new Dispatcher();
            SynchronizationContext.SetSynchronizationContext(new Context(d));
            Main = d;
            d.Post(first);
            d.Run(() => true);
        }

        internal void Post(Action act) => _work.Add(act);

        /// <summary>Works through what is waiting on the game's thread, and tells the page after every step.</summary>
        internal void Run(Func<bool> goOn)
        {
            var flushed = Stopwatch.StartNew();
            while (goOn())
            {
                if (!_work.TryTake(out var act))
                {
                    Page();
                    act = _work.Take();
                }
                try { act(); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Problem(ex); }
                if (flushed.ElapsedMilliseconds > 30) { Page(); flushed.Restart(); }
            }

            void Page()
            {
                try { BoltAction.Mobile.Page.Flush(); }
                catch (Exception ex) { Problem(ex); }
            }
        }

        private static int _problems;
        private static void Problem(Exception ex)
        {
            Debug.WriteLine(ex);
            Console.Error.WriteLine(ex);
            if (_problems > 0) return;
            _problems++;
            try { MfflManager.Theming.HelmDialog.Show(null, ex.Message, "Something went wrong", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { _problems--; }
        }

        public void InvokeAsync(Action act) => Post(act);
        public Task InvokeAsync(Func<Task> act)
        {
            var done = new TaskCompletionSource();
            Post(async () =>
            {
                try { await act(); done.SetResult(); }
                catch (OperationCanceledException) { done.SetCanceled(); }
                catch (Exception ex) { done.SetResult(); Problem(ex); }
            });
            return done.Task;
        }
    }

    /// <summary>Calls a function again and again.</summary>
    public sealed class DispatcherTimer
    {
        private Timer? _timer;
        public TimeSpan Interval { get; set; }
        public event EventHandler? Tick;
        public bool IsEnabled
        {
            get => _timer is not null;
            set
            {
                if (value == IsEnabled) return;
                _timer?.Dispose();
                _timer = value ? new Timer(_ => Dispatcher.Main?.Post(() => { if (IsEnabled) Tick?.Invoke(this, EventArgs.Empty); }), null, Interval, Interval) : null;
            }
        }
    }
}
