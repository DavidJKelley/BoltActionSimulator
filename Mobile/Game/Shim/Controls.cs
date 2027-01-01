using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text.Json;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BoltAction.Mobile;

namespace System.Windows
{
    /// <summary>Whether a control is shown, or keeps its room without being seen, or takes none.</summary>
    public enum Visibility { Visible, Hidden, Collapsed }
    /// <summary>Where a control stands in the width it is given.</summary>
    public enum HorizontalAlignment { Stretch, Left, Center, Right }
    /// <summary>Where a control stands in the height it is given.</summary>
    public enum VerticalAlignment { Stretch, Top, Center, Bottom }
    /// <summary>Whether a width is fixed or a share of the free room.</summary>
    public enum GridUnitType { Pixel, Star }
    /// <summary>Without a meaning here: windows fill the screen.</summary>
    public enum ResizeMode { CanResize, NoResize }
    /// <summary>Whether a window is only as high as what is in it.</summary>
    public enum SizeToContent { Manual, Height }
    /// <summary>Without a meaning here: windows fill the screen.</summary>
    public enum WindowStartupLocation { CenterOwner, CenterScreen }

    /// <summary>The width of a column.</summary>
    public readonly record struct GridLength(double Value, GridUnitType Type) { public GridLength(double pixels) : this(pixels, GridUnitType.Pixel) { } }

    /// <summary>A style of the Windows theme: here the name of a class in the style sheet.</summary>
    public sealed record Style(string Name);

    /// <summary>What an event brings along.</summary>
    public class RoutedEventArgs : EventArgs { public bool Handled { get; set; } public RoutedEvent? RoutedEvent { get; set; } public object? OriginalSource { get; init; } }
    /// <summary>Stands for a kind of event.</summary>
    public sealed class RoutedEvent;
    public delegate void RoutedEventHandler(object sender, RoutedEventArgs e);
    /// <summary>The value of a slider before and after a change.</summary>
    public sealed class RoutedPropertyChangedEventArgs<T>(T old, T now) : RoutedEventArgs { public T OldValue { get; } = old; public T NewValue { get; } = now; }
    public delegate void RoutedPropertyChangedEventHandler<T>(object sender, RoutedPropertyChangedEventArgs<T> e);

    /// <summary>Holds the colours and styles that the windows look up by name.</summary>
    public sealed class Application
    {
        public static Application Current { get; } = new();
        private static readonly Dictionary<string, object> Theme = new()
        {
            ["IconFont"] = new FontFamily("icons"), ["DisplayFont"] = new FontFamily("system-ui"),
            ["VoidBrush"] = C("#07090D"), ["HullBrush"] = C("#0E121A"), ["Hull2Brush"] = C("#151B26"), ["Hull3Brush"] = C("#1C2432"), ["LineBrush"] = C("#263042"), ["LineBrightBrush"] = C("#38455C"),
            ["SelectionBrush"] = C("#1D3B4C"), ["TextBrush"] = C("#E7ECF5"), ["DimBrush"] = C("#8A94A8"), ["FaintBrush"] = C("#566074"), ["AmberBrush"] = C("#FFA94D"), ["CyanBrush"] = C("#5CCFEA"),
            ["VioletBrush"] = C("#A897FF"), ["RoseBrush"] = C("#FF7385"), ["MintBrush"] = C("#66E0A8"), ["SandBrush"] = C("#E8C48A")
        };
        private static SolidColorBrush C(string colour) => new((Color)ColorConverter.ConvertFromString(colour));
        public object FindResource(string key) => Theme.TryGetValue(key, out var known) ? known : Theme[key] = new Style(key);
    }

    /// <summary>A control. It has a number under which the page knows it, and describes itself to the page when it changed.</summary>
    public abstract class UIElement
    {
        private static int _last;
        internal int Id { get; } = Interlocked.Increment(ref _last);
        internal int Walk;
        internal string? Sent;
        internal bool Stale = true;
        public UIElement? Parent { get; internal set; }

        /// <summary>Something about it is different, so the page has to hear of it.</summary>
        protected void Touch() => Page.Dirty = Stale = true;
        protected void Set<T>(ref T field, T value) { if (EqualityComparer<T>.Default.Equals(field, value)) return; field = value; Touch(); }

        private Visibility _visibility;
        private bool _enabled = true;
        private double _opacity = 1;
        public Visibility Visibility { get => _visibility; set => Set(ref _visibility, value); }
        public bool IsEnabled { get => _enabled; set => Set(ref _enabled, value); }
        public double Opacity { get => _opacity; set => Set(ref _opacity, value); }
        public bool IsHitTestVisible { get; set; } = true;
        public bool ClipToBounds { get; set; }
        public bool Focusable { get; set; }
        public Dispatcher Dispatcher => Dispatcher.Main!;
        public object FindResource(string key) => Application.Current.FindResource(key);

        public static readonly RoutedEvent MouseWheelEvent = new();
        public event MouseWheelEventHandler? PreviewMouseWheel { add { } remove { } }
        public void RaiseEvent(RoutedEventArgs e) { }

        internal virtual IEnumerable<UIElement> Kids => [];
        internal abstract void Describe(Json to);
        internal virtual void SendRows(bool fresh) { }
        /// <summary>The player did something with it.</summary>
        internal virtual void Got(string what, JsonElement m) { }

        public bool IsVisible
        {
            get
            {
                var e = this;
                for (; ; e = e.Parent)
                {
                    if (e.Visibility != Visibility.Visible) return false;
                    if (e is Tab { Parent: Tabs t } tab && t.Children[t.Selected] != tab) return false;
                    if (e.Parent is null) return e is Window w && w.Uncovered;
                }
            }
        }
    }

    /// <summary>A control with a size, a place and events. One that overrides OnRender is drawn on a canvas in the page.</summary>
    public class FrameworkElement : UIElement
    {
        private Thickness? _margin, _padding;
        private double _width = double.NaN, _height = double.NaN, _minWidth, _minHeight, _maxWidth = double.PositiveInfinity;
        private HorizontalAlignment _across;
        private VerticalAlignment _down;
        private Style? _style;
        private object? _tip;
        private string? _class;
        private Brush? _background, _foreground;
        private double _fontSize;
        private FontWeight? _weight;

        public Thickness Margin { get => _margin ?? default; set => Set(ref _margin, value); }
        public Thickness Padding { get => _padding ?? default; set => Set(ref _padding, value); }
        public double Width { get => _width; set => Set(ref _width, value); }
        public double Height { get => _height; set => Set(ref _height, value); }
        public double MinWidth { get => _minWidth; set => Set(ref _minWidth, value); }
        public double MinHeight { get => _minHeight; set => Set(ref _minHeight, value); }
        public double MaxWidth { get => _maxWidth; set => Set(ref _maxWidth, value); }
        public HorizontalAlignment HorizontalAlignment { get => _across; set => Set(ref _across, value); }
        public VerticalAlignment VerticalAlignment { get => _down; set => Set(ref _down, value); }
        public Style? Style { get => _style; set => Set(ref _style, value); }
        /// <summary>What Windows shows under the mouse. Here a long press shows it.</summary>
        public object? ToolTip { get => _tip; set => Set(ref _tip, value); }
        /// <summary>Its classes in the style sheet.</summary>
        public string? Class { get => _class; set => Set(ref _class, value); }
        public Brush? Background { get => _background; set => Set(ref _background, value); }
        public Brush? Foreground { get => _foreground; set => Set(ref _foreground, value); }
        public double FontSize { get => _fontSize; set => Set(ref _fontSize, value); }
        public FontWeight FontWeight { get => _weight ?? FontWeights.Normal; set => Set(ref _weight, value); }
        public FontFamily? FontFamily { get; set; }
        private object? _tag;
        public object? Tag { get => _tag; set { _tag = value; if (this is TextBox) Touch(); } }
        public Cursor? Cursor { get; set; }
        public Style? FocusVisualStyle { get; set; }

        public event RoutedEventHandler? Loaded, Unloaded;
        internal void RaiseLoaded() { Loaded?.Invoke(this, new()); foreach (var k in Kids.OfType<FrameworkElement>().ToList()) k.RaiseLoaded(); }
        internal void RaiseUnloaded() { Unloaded?.Invoke(this, new()); foreach (var k in Kids.OfType<FrameworkElement>().ToList()) k.RaiseUnloaded(); }

        // ==================================================================== What it looks like

        /// <summary>The kind of thing it is on the page.</summary>
        internal virtual string PageKind => Draws ? "canvas" : "div";
        internal virtual string Classes => "";

        internal override void Describe(Json to)
        {
            to.Text("t", PageKind);
            var css = $"{Classes} {(_style is { } s ? "st-" + s.Name : "")} {_class}".Trim();
            if (css.Length > 0) to.Text("c", css);
            var style = StyleText();
            if (style.Length > 0) to.Text("s", style);
            to.Flag("h", Visibility == Visibility.Collapsed).Flag("v", Visibility == Visibility.Hidden).Flag("d", !IsEnabled);
            if (_tip is not null) to.Text("tip", Touch(_tip.ToString()!));
            if (Kids.Any()) to.Raw("k", "[" + string.Join(",", Kids.Select(k => k.Id)) + "]");
        }

        /// <summary>The words of the Windows game, for somebody without a mouse.</summary>
        protected static string Touch(string text) => TouchWords.Of(text);

        /// <summary>The control's look as CSS.</summary>
        internal virtual string StyleText()
        {
            var b = new Text.StringBuilder();
            static string Px(Thickness t) => $"{Num.Text(t.Top)}px {Num.Text(t.Right)}px {Num.Text(t.Bottom)}px {Num.Text(t.Left)}px";
            if (_margin is { } m) b.Append($"margin:{Px(m)};");
            if (_padding is { } p) b.Append($"padding:{Px(p)};");
            if (!double.IsNaN(_width)) b.Append($"width:{Num.Text(_width)}px;");
            if (!double.IsNaN(_height)) b.Append($"height:{Num.Text(_height)}px;");
            if (_minWidth > 0) b.Append($"min-width:{Num.Text(_minWidth)}px;");
            if (_background is not null) b.Append($"--back:{_background.Css};background:{_background.Css};");
            if (_foreground is not null) b.Append($"color:{_foreground.Css};");
            if (_fontSize > 0) b.Append($"font-size:{Num.Text(_fontSize)}px;");
            if (_weight is { } w) b.Append($"font-weight:{w.Css};");
            if (Opacity < 1) b.Append($"opacity:{Num.Text(Opacity)};");
            if (_across == HorizontalAlignment.Left) b.Append("align-self:flex-start;justify-self:start;");
            if (_across == HorizontalAlignment.Right) b.Append("align-self:flex-end;justify-self:end;");
            return b.ToString();
        }

        // ==================================================================== Drawing

        public double ActualWidth { get; private set; }
        public double ActualHeight { get; private set; }
        public Size RenderSize => new(ActualWidth, ActualHeight);
        internal virtual bool Draws => this is BoltAction.App.TableView;
        private object[] _uses = [];

        public void InvalidateVisual() => Page.Invalid.Add(this);
        protected virtual void OnRender(DrawingContext dc) { }
        /// <summary>What the page has to know with the picture.</summary>
        internal virtual string Extra => Fingers ?? "0";
        /// <summary>How fingers act on it, as JSON.</summary>
        internal string? Fingers;

        internal void Paint()
        {
            using var dc = new DrawingContext(d =>
            {
                Bridge.Send($"[\"cv\",{Id},[{d.Commands}],{Num.Text(ActualWidth)},{Num.Text(ActualHeight)},{Extra}]");
                _uses = d.Uses;
            });
            OnRender(dc);
        }

        // ==================================================================== Fingers, which act as a mouse

        protected virtual void OnMouseMove(MouseEventArgs e) { }
        protected virtual void OnMouseLeave(MouseEventArgs e) { }
        protected virtual void OnMouseLeftButtonDown(MouseButtonEventArgs e) { }
        protected virtual void OnMouseLeftButtonUp(MouseButtonEventArgs e) { }
        protected virtual void OnMouseRightButtonUp(MouseButtonEventArgs e) { }
        protected virtual void OnLostMouseCapture(MouseEventArgs e) { }
        protected virtual void OnKeyDown(KeyEventArgs e) { }
        public void CaptureMouse() { }
        public void ReleaseMouseCapture() { }
        public void Focus() { }

        internal override void Got(string what, JsonElement m)
        {
            switch (what)
            {
                case "size":
                    (ActualWidth, ActualHeight) = (m.GetProperty("w").GetDouble(), m.GetProperty("h").GetDouble());
                    InvalidateVisual();
                    break;
                case "touch": OnTouch(m.GetProperty("a").GetString()!, new(m.GetProperty("x").GetDouble(), m.GetProperty("y").GetDouble()), m.TryGetProperty("n", out var n) ? n.GetInt32() : 1); break;
            }
        }

        internal virtual void OnTouch(string what, Point at, int times)
        {
            var e = new MouseButtonEventArgs(at, times);
            switch (what)
            {
                case "down": OnMouseMove(e); OnMouseLeftButtonDown(e); break;
                case "move": OnMouseMove(e); break;
                case "up": OnMouseLeftButtonUp(e); break;
            }
        }
    }

    /// <summary>A screen of the game, or a question in a box over it.</summary>
    public class Window : ContentControl
    {
        internal static readonly List<Window> Stack = [];
        private string _title = "";
        private bool _closed;
        private bool? _result;

        public string Title { get => _title; set => Set(ref _title, value); }
        public Window? Owner { get; set; }
        public bool ShowInTaskbar { get; set; }
        public ResizeMode ResizeMode { get; set; }
        public SizeToContent SizeToContent { get; set; }
        public WindowStartupLocation WindowStartupLocation { get; set; }
        public bool IsLoaded => Stack.Contains(this);
        /// <summary>A box in the middle, with the screen behind it still to be seen.</summary>
        internal bool Box { get; init; }
        internal bool Uncovered => IsLoaded && Stack.Skip(Stack.IndexOf(this) + 1).All(w => w.Box);

        public event EventHandler? Closed;
        protected virtual void OnClosing(CancelEventArgs e) { }
        protected virtual void OnPreviewKeyDown(KeyEventArgs e) { }
        /// <summary>The back button of the phone on the first screen. False leaves the game.</summary>
        internal virtual bool Back() => false;

        public static Window? GetWindow(UIElement e) { UIElement? at = e; while (at is not null and not Window) at = at.Parent; return at as Window; }

        public bool? DialogResult { get => _result; set { _result = value; Close(); } }

        public void Show()
        {
            Stack.Add(this);
            Touch();
            RaiseLoaded();
        }

        public bool? ShowDialog()
        {
            Show();
            Dispatcher.Main!.Run(() => !_closed);
            return _result;
        }

        /// <summary>Closes the window and goes on with the one below it.</summary>
        public void Close()
        {
            if (_closed) return;
            var e = new CancelEventArgs();
            OnClosing(e);
            if (e.Cancel) { _result = null; return; }
            _closed = true;
            Stack.Remove(this);
            Page.Dirty = true;
            foreach (var w in Stack) w.Refresh();
            RaiseUnloaded();
            Closed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>What was changed under another window is drawn when it can be seen again.</summary>
        private void Refresh() { }

        internal override string PageKind => "window";
        internal override string StyleText() => "";
        internal override void Describe(Json to)
        {
            base.Describe(to);
            to.Text("title", Title).Flag("box", Box).Flag("first", Stack.Count > 0 && Stack[0] == this).Flag("nohelp", this is BoltAction.App.Help.HelpWindow || Box);
        }
    }
}

namespace System.Windows.Input
{
    /// <summary>The keys that the shared code asks for.</summary>
    public enum Key { None, S, Z, Escape, Enter, Delete, Left, Right, Up, Down, Space }
    [Flags] public enum ModifierKeys { None, Control }
    /// <summary>Whether the button, or here the finger, is down.</summary>
    public enum MouseButtonState { Released, Pressed }
    /// <summary>Without a meaning here: a finger has no cursor.</summary>
    public sealed class Cursor;
    /// <summary>The cursors that the shared code names.</summary>
    public static class Cursors { public static readonly Cursor Cross = new(), Wait = new(); }
    /// <summary>No key is ever held down on a phone.</summary>
    public static class Keyboard { public static ModifierKeys Modifiers => ModifierKeys.None; }
    /// <summary>The finger takes the place of the mouse.</summary>
    public static class Mouse
    {
        private static Cursor? _cursor;
        public static MouseButtonState LeftButton => MouseButtonState.Released;
        /// <summary>The waiting cursor of Windows is a turning wheel here.</summary>
        public static Cursor? OverrideCursor
        {
            get => _cursor;
            set { if (_cursor == value) return; _cursor = value; Bridge.Send($"[\"busy\",{(value is null ? 0 : 1)}]"); Bridge.Flush(); }
        }
    }
    /// <summary>Stands for the mouse.</summary>
    public sealed class MouseDevice;
    /// <summary>Where the finger is.</summary>
    public class MouseEventArgs(Point at) : RoutedEventArgs { public Point GetPosition(object by) => at; public MouseButtonState RightButton => MouseButtonState.Released; }
    /// <summary>A finger that touches or leaves the screen.</summary>
    public sealed class MouseButtonEventArgs(Point at, int times = 1) : MouseEventArgs(at) { public int ClickCount { get; } = times; }
    /// <summary>A turn of the wheel, which a phone does not have.</summary>
    public sealed class MouseWheelEventArgs(MouseDevice device, int time, int delta) : RoutedEventArgs { public int Delta { get; } = delta; public int Timestamp { get; } = time; public MouseDevice MouseDevice { get; } = device; }
    /// <summary>A key that was pressed.</summary>
    public sealed class KeyEventArgs(Key key) : RoutedEventArgs { public Key Key { get; } = key; }
    /// <summary>A field was entered or left.</summary>
    public sealed class KeyboardFocusChangedEventArgs : RoutedEventArgs;
    /// <summary>Letters that were typed.</summary>
    public sealed class TextCompositionEventArgs(string text) : RoutedEventArgs { public string Text { get; } = text; }
    public delegate void MouseWheelEventHandler(object sender, MouseWheelEventArgs e);
    public delegate void MouseButtonEventHandler(object sender, MouseButtonEventArgs e);
    public delegate void KeyboardFocusChangedEventHandler(object sender, KeyboardFocusChangedEventArgs e);
}

namespace System.Windows.Automation
{
    /// <summary>Names for screen readers.</summary>
    public static class AutomationProperties { public static void SetName(FrameworkElement e, string name) => e.ToolTip ??= name; }
}

namespace System.Windows.Documents
{
    /// <summary>A piece of a text with a look of its own.</summary>
    public abstract class Inline { public Brush? Foreground { get; init; } public FontWeight? FontWeight { get; init; } internal abstract string Words { get; } }
    public sealed class Run(string text) : Inline { internal override string Words => text; }
    public sealed class LineBreak : Inline { internal override string Words => "\n"; }
    /// <summary>A link inside a text.</summary>
    public sealed class Hyperlink(Run run) : Inline
    {
        public string? ToolTip { get; init; }
        public event RoutedEventHandler? Click;
        internal void Press() => Click?.Invoke(this, new());
        internal override string Words => run.Words;
    }
    /// <summary>The pieces of a text.</summary>
    public sealed class InlineCollection(Action changed) : IEnumerable<Inline>
    {
        private readonly List<Inline> _all = [];
        public void Add(Inline i) { _all.Add(i); changed(); }
        public void Add(string s) => Add(new Run(s));
        public void Clear() { if (_all.Count == 0) return; _all.Clear(); changed(); }
        public IEnumerator<Inline> GetEnumerator() => _all.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

namespace System.Windows.Controls.Primitives
{
    public sealed class UniformGrid : Panel { public int Columns { get; set; } internal override string Classes => "uniform"; }
}

namespace System.Windows.Controls
{
    /// <summary>Whether controls stand below or beside each other.</summary>
    public enum Orientation { Vertical, Horizontal }
    /// <summary>The side a control keeps to.</summary>
    public enum Dock { Left, Top, Right, Bottom }

    // ==================================================================== Panels

    /// <summary>The controls inside another one.</summary>
    public sealed class UIElementCollection(UIElement parent, Action changed) : IEnumerable
    {
        private readonly List<UIElement> _all = [];
        internal IReadOnlyList<UIElement> All => _all;
        public int Count => _all.Count;
        public UIElement this[int i] => _all[i];
        public void Add(UIElement e) { e.Parent = parent; _all.Add(e); changed(); }
        public void Clear() { if (_all.Count == 0) return; foreach (var e in _all) e.Parent = null; _all.Clear(); changed(); }
        public IEnumerator GetEnumerator() => _all.GetEnumerator();
    }

    /// <summary>A control that holds others. The style sheet of the page lays them out.</summary>
    public abstract class Panel : FrameworkElement
    {
        public UIElementCollection Children { get; }
        protected Panel() => Children = new(this, Touch);
        internal override IEnumerable<UIElement> Kids => Children.All;
    }

    public class StackPanel : Panel { public Orientation Orientation { get; set; } internal override string Classes => Orientation == Orientation.Horizontal ? "across" : "stack"; }

    public sealed class WrapPanel : Panel { public double ItemWidth { get; set; } internal override string Classes => ItemWidth > 0 ? "cells" : "wrap"; }

    /// <summary>In a line: what is docked left, then what fills the room, then what is docked right.</summary>
    public sealed class DockPanel : Panel
    {
        private static readonly Runtime.CompilerServices.ConditionalWeakTable<UIElement, object> Docks = [];
        public static void SetDock(UIElement e, Dock d) => Docks.AddOrUpdate(e, d);
        private static bool Right(UIElement e) => Docks.TryGetValue(e, out var d) && (Dock)d == Dock.Right;
        internal override string Classes => "dock";
        internal override IEnumerable<UIElement> Kids => Children.All.Where(e => !Right(e)).Concat(Children.All.Where(Right).Reverse());
    }

    /// <summary>A column of a grid.</summary>
    public sealed class ColumnDefinition { public GridLength Width { get; set; } = new(1, GridUnitType.Star); }

    /// <summary>Cells side by side. A row with too many of them for a phone is broken up, and every cell gets the heading of its column.</summary>
    public sealed class Grid : Panel
    {
        public List<ColumnDefinition> ColumnDefinitions { get; } = [];
        public static void SetColumn(UIElement e, int column) { }
        private bool Wide => ColumnDefinitions.Count > 3 && Kids.OfType<TextBlock>().Count() + ColumnDefinitions.Count(c => c.Width.Type == GridUnitType.Star) > 0 && Kids.Any(k => k is TextBox or ComboBox);
        private bool Heads => ColumnDefinitions.Count > 3 && Kids.All(k => k is TextBlock { Style.Name: "Label" });
        internal override string Classes => Heads ? "gone" : Wide ? "broken" : "columns";
        internal override string StyleText() => base.StyleText() + (Wide || Heads ? "" : "grid-template-columns:" + string.Join(" ", ColumnDefinitions.Select(c => c.Width.Type == GridUnitType.Star ? $"minmax(0,{Num.Text(c.Width.Value)}fr)" : $"{Num.Text(c.Width.Value)}px")) + ";");
        internal override void Describe(Json to)
        {
            base.Describe(to);
            if (!Wide || Parent is not Panel p) return;
            var heads = p.Children.All.TakeWhile(e => e != this).OfType<Grid>().LastOrDefault(g => g.Heads && g.Children.Count == Children.Count);
            to.Raw("cells", "[" + string.Join(",", ColumnDefinitions.Select((c, i) => $"[{Num.Quote((heads?.Children[i] as TextBlock)?.Text)},{(c.Width.Type == GridUnitType.Star ? 1 : 0)}]")) + "]");
        }
    }

    /// <summary>Pages behind a row of names; one is shown at a time.</summary>
    public sealed class Tabs : Panel
    {
        private int _selected;
        public int Selected { get => _selected; set { Set(ref _selected, value); Changing?.Invoke(value); foreach (var e in Children.All.OfType<Tab>()) e.Redraw(); } }
        public event Action<int>? Changing;
        internal override string PageKind => "tabs";
        internal override void Describe(Json to) { base.Describe(to); to.Number("on", _selected).Raw("names", "[" + string.Join(",", Children.All.Select(e => Num.Quote(((Tab)e).Title))) + "]"); }
        internal override void Got(string what, JsonElement m) { if (what == "pick") Selected = m.GetProperty("n").GetInt32(); }
        internal void Rename() => Touch();
    }

    /// <summary>A page behind a tab.</summary>
    public sealed class Tab : Panel
    {
        private string _title = "";
        public string Title { get => _title; set { _title = value; (Parent as Tabs)?.Rename(); } }
        internal override string Classes => "tab";
        internal void Redraw() => Touch();
    }

    /// <summary>A control that holds a text or one other control.</summary>
    public class ContentControl : FrameworkElement
    {
        private object? _content;
        public object? Content
        {
            get => _content;
            set { if (value is UIElement e) e.Parent = this; Set(ref _content, value); }
        }
        internal override IEnumerable<UIElement> Kids => _content is UIElement e ? [e] : [];
        internal override void Describe(Json to) { base.Describe(to); if (_content is not null and not UIElement) to.Text("x", Touch(_content.ToString()!)); }
    }

    /// <summary>Something that can be longer than the screen.</summary>
    public sealed class ScrollViewer : ContentControl
    {
        internal override string Classes => "scroll";
        public void ScrollToTop() => Bridge.Send($"[\"top\",{Id}]");
    }

    /// <summary>A frame around another control.</summary>
    public class Border : FrameworkElement
    {
        private UIElement? _child;
        public UIElement? Child { get => _child; set { if (value is not null) value.Parent = this; Set(ref _child, value); } }
        internal override IEnumerable<UIElement> Kids => _child is null ? [] : [_child];
    }

    /// <summary>A section that opens and closes.</summary>
    public sealed class Expander : ContentControl
    {
        public string Header { get; set; } = "";
        internal override string PageKind => "details";
        internal override void Describe(Json to) { base.Describe(to); to.Text("head", Header); }
    }

    // ==================================================================== Words and buttons

    /// <summary>A text to read.</summary>
    public sealed class TextBlock : FrameworkElement
    {
        private string _text = "";
        private readonly InlineCollection _inlines;
        public TextBlock() => _inlines = new(Touch);
        public string? Text { get => _text; set { _inlines.Clear(); Set(ref _text, value ?? ""); } }
        public InlineCollection Inlines => _inlines;
        public TextWrapping TextWrapping { get; set; }
        public TextTrimming TextTrimming { get; set; }
        public TextAlignment TextAlignment { get; set; }
        public double LineHeight { get; set; }
        internal override string PageKind => "text";
        internal override void Describe(Json to)
        {
            base.Describe(to);
            if (!_inlines.Any()) { to.Text("x", Touch(_text)); return; }
            to.Raw("r", "[" + string.Join(",", _inlines.Select(i => $"[{Num.Quote(Touch(i.Words))},{Num.Quote(i.Foreground?.Css)},{(i.FontWeight is { Css: >= 600 } ? 1 : 0)},{(i is Hyperlink ? 1 : 0)}]")) + "]");
        }
        internal override void Got(string what, JsonElement m) { if (what == "link" && _inlines.ElementAtOrDefault(m.GetProperty("n").GetInt32()) is Hyperlink h) h.Press(); }
    }

    /// <summary>A button.</summary>
    public class Button : ContentControl
    {
        public event RoutedEventHandler? Click;
        public bool IsDefault { get; set; }
        public bool IsCancel { get; set; }
        /// <summary>A small picture before the words, by its name in the page.</summary>
        public string? Icon { get; set; }
        internal override string PageKind => "button";
        internal override void Describe(Json to) { base.Describe(to); if (Icon is not null) to.Text("icon", Icon); }
        internal override void Got(string what, JsonElement m) { if (what == "click" && IsEnabled) Press(); }
        internal void Press() => Click?.Invoke(this, new());
    }

    /// <summary>Lets the player choose a file on the phone. Its bytes arrive here.</summary>
    public sealed class FileButton : ContentControl
    {
        public string Accept { get; set; } = "";
        public event Action<string, byte[]>? Chosen;
        internal override string PageKind => "file";
        internal override void Describe(Json to) { base.Describe(to); to.Text("accept", Accept); }
        internal override void Got(string what, JsonElement m) { if (what == "file") Chosen?.Invoke(m.GetProperty("name").GetString()!, Convert.FromBase64String(m.GetProperty("data").GetString()!)); }
    }

    /// <summary>A box to tick.</summary>
    public sealed class CheckBox : ContentControl
    {
        private bool? _on = false;
        public bool? IsChecked { get => _on; set => Set(ref _on, value); }
        public event RoutedEventHandler? Click;
        internal override string PageKind => "check";
        internal override void Describe(Json to) { base.Describe(to); to.Raw("on", _on == true ? "1" : "0"); }
        internal override void Got(string what, JsonElement m) { if (what == "set") { IsChecked = m.GetProperty("on").GetBoolean(); Click?.Invoke(this, new()); } }
    }

    /// <summary>A slider.</summary>
    public sealed class Slider : FrameworkElement
    {
        private double _value, _min, _max = 10;
        public double Minimum { get => _min; set => Set(ref _min, value); }
        public double Maximum { get => _max; set => Set(ref _max, value); }
        public double Value { get => _value; set { if (_value == value) return; var old = _value; Set(ref _value, value); ValueChanged?.Invoke(this, new(old, value)); } }
        public bool IsMoveToPointEnabled { get; set; }
        public double SmallChange { get; set; }
        public double LargeChange { get; set; }
        public event RoutedPropertyChangedEventHandler<double>? ValueChanged;
        internal override string PageKind => "range";
        internal override void Describe(Json to) { base.Describe(to); to.Number("min", _min).Number("max", _max).Number("n", _value); }
        internal override void Got(string what, JsonElement m) { if (what == "set") Value = m.GetProperty("n").GetDouble(); }
    }

    /// <summary>A bar that fills up.</summary>
    public sealed class ProgressBar : FrameworkElement
    {
        private double _value;
        public double Maximum { get; set; } = 1;
        public double Value { get => _value; set => Set(ref _value, value); }
        internal override string PageKind => "bar";
        internal override void Describe(Json to) { base.Describe(to); to.Number("n", Maximum > 0 ? Math.Clamp(_value / Maximum, 0, 1) : 0); }
    }

    /// <summary>A picture.</summary>
    public sealed class Image : FrameworkElement
    {
        private ImageSource? _source;
        public ImageSource? Source { get => _source; set => Set(ref _source, value); }
        internal override string PageKind => "image";
        internal override void Describe(Json to) { base.Describe(to); if (_source is DrawingImage d) { d.Send(); to.Number("n", d.Drawing.Id); } }
    }

    // ==================================================================== Fields

    /// <summary>A text was changed.</summary>
    public sealed class TextChangedEventArgs : RoutedEventArgs;
    public delegate void TextChangedEventHandler(object sender, TextChangedEventArgs e);

    /// <summary>A field to type in.</summary>
    public sealed class TextBox : FrameworkElement
    {
        private string _text = "";
        private int _version;
        private bool _lines, _fixed;
        public string Text
        {
            get => _text;
            set
            {
                value ??= "";
                if (_text == value) return;
                _version++; // the page takes over what was written here, but not its own echo
                Set(ref _text, value);
                TextChanged?.Invoke(this, new());
            }
        }
        public bool IsUndoEnabled { get; set; }
        public bool AcceptsReturn { get => _lines; set => Set(ref _lines, value); }
        public bool IsReadOnly { get => _fixed; set => Set(ref _fixed, value); }
        public TextWrapping TextWrapping { get; set; }
        public int MaxLength { get; set; }
        /// <summary>Shows the keys for numbers.</summary>
        public bool Digits { get; set; }
        public bool Capitals { get; set; }
        public bool IsKeyboardFocusWithin { get; private set; }
        public event TextChangedEventHandler? TextChanged;
        public event KeyboardFocusChangedEventHandler? LostKeyboardFocus;
        internal override string PageKind => _lines ? "area" : "input";
        internal override void Describe(Json to)
        {
            base.Describe(to);
            to.Text("x", _text).Number("ver", _version).Text("ph", Tag as string).Flag("digits", Digits).Flag("caps", Capitals).Flag("fixed", _fixed);
            if (MaxLength > 0) to.Number("most", MaxLength);
            // A number as the usual value means that a number is wanted
            if (Tag is string t && double.TryParse(t, out _)) to.Flag("number", true);
        }
        internal override void Got(string what, JsonElement m)
        {
            switch (what)
            {
                case "text":
                    IsKeyboardFocusWithin = true;
                    var now = m.GetProperty("x").GetString()!;
                    if (now == _text) break;
                    _text = now;
                    TextChanged?.Invoke(this, new());
                    break;
                case "blur": IsKeyboardFocusWithin = false; LostKeyboardFocus?.Invoke(this, new()); break;
            }
        }
    }

    // ==================================================================== Lists

    /// <summary>Another line was chosen.</summary>
    public sealed class SelectionChangedEventArgs : RoutedEventArgs;
    public delegate void SelectionChangedEventHandler(object sender, SelectionChangedEventArgs e);

    /// <summary>The lines of a list.</summary>
    public sealed class ItemCollection(Action changed) : IEnumerable
    {
        internal IList Source = new List<object>();
        public int Count => Source.Count;
        public object? this[int i] => i >= 0 && i < Source.Count ? Source[i] : null;
        public void Add(object o) { Source.Add(o); changed(); }
        public IEnumerator GetEnumerator() => Source.GetEnumerator();
    }

    /// <summary>A list with one line chosen.</summary>
    public abstract class ItemsControl : FrameworkElement
    {
        private object? _selected;
        private IEnumerable? _source;
        protected ItemsControl() => Items = new(Touch);
        public ItemCollection Items { get; }
        public event SelectionChangedEventHandler? SelectionChanged;

#nullable disable
        public IEnumerable ItemsSource
#nullable enable
        {
            get => _source;
            set
            {
                if (_source is INotifyCollectionChanged old) old.CollectionChanged -= Moved;
                _source = value;
                Items.Source = value as IList ?? value?.Cast<object>().ToList() ?? new List<object>();
                if (value is INotifyCollectionChanged now) now.CollectionChanged += Moved;
                Touch();
                if (_selected is not null && !Items.Source.Contains(_selected)) SelectedItem = null;
            }
        }
        private void Moved(object? sender, NotifyCollectionChangedEventArgs e)
        {
            Touch();
            if (_selected is not null && e.Action != NotifyCollectionChangedAction.Add && !Items.Source.Contains(_selected)) SelectedItem = null;
        }

#nullable disable
        public object SelectedItem
#nullable enable
        {
            get => _selected;
            set
            {
                if (value is not null && !Items.Source.Contains(value)) value = null;
                if (Equals(_selected, value)) { _selected = value; return; }
                _selected = value;
                Touch();
                SelectionChanged?.Invoke(this, new());
            }
        }
        public int SelectedIndex { get => _selected is null ? -1 : Items.Source.IndexOf(_selected); set => SelectedItem = Items[value]; }
        internal void Pick(int i) { if (i < Items.Count) SelectedItem = Items[i]; }
    }

    /// <summary>A line of a list that is written out in code.</summary>
    public sealed class ComboBoxItem { public object? Content { get; init; } public object? Tag { get; init; } public override string ToString() => Content?.ToString() ?? ""; }

    /// <summary>A list that opens to choose from.</summary>
    public sealed class ComboBox : ItemsControl
    {
        public bool IsDropDownOpen => false;
        internal override string PageKind => "select";
        internal override void Describe(Json to)
        {
            base.Describe(to);
            to.Raw("o", "[" + string.Join(",", Items.Cast<object>().Select(o => Num.Quote(o.ToString()))) + "]").Number("n", SelectedIndex);
        }
        internal override void Got(string what, JsonElement m) { if (what == "pick") { Stale = true; Pick(m.GetProperty("n").GetInt32()); } }
    }

    /// <summary>A list whose rows are always seen.</summary>
    public sealed class ListBox : ItemsControl
    {
        /// <summary>Says what a line looks like. The game sets it.</summary>
        internal static Func<object, string> Line = o => $"{{\"n\":{Num.Quote(o.ToString())}}}";
        private object[] _items = [];
        private string[] _lines = [];
        private int _show = -1, _chosen = -2;
        /// <summary>A tap does what a double click does in Windows.</summary>
        internal Func<bool>? TapIsDouble;
        public event MouseButtonEventHandler? MouseDoubleClick;
        /// <summary>A line was tapped, also when it was chosen already.</summary>
        internal event Action? Tapped;

        public void ScrollIntoView(object? item) { _show = item is null ? -1 : Items.Source.IndexOf(item); Touch(); }
        internal override string PageKind => "list";

        internal override void SendRows(bool fresh)
        {
            if (fresh) (_items, _lines, _chosen) = ([], [], -2);
            var (items, lines) = (new object[Items.Count], new string[Items.Count]);
            var changed = new List<string>();
            for (var i = 0; i < items.Length; i++)
            {
                items[i] = Items[i]!;
                var same = i < _items.Length && ReferenceEquals(_items[i], items[i]) && items[i] is not INotifyPropertyChanged;
                lines[i] = same ? _lines[i] : Line(items[i]);
                if (i >= _lines.Length || !same && lines[i] != _lines[i]) changed.Add($"{i},{lines[i]}");
            }
            var chosen = SelectedIndex;
            if (changed.Count > 0 || items.Length != _items.Length || chosen != _chosen || _show >= 0)
                Bridge.Send($"[\"l\",{Id},{items.Length},[{string.Join(",", changed)}],{chosen},{_show}]");
            (_items, _lines, _chosen, _show) = (items, lines, chosen, -1);
        }

        internal override void Got(string what, JsonElement m)
        {
            if (what != "pick") return;
            Pick(m.GetProperty("n").GetInt32());
            Tapped?.Invoke();
            if (TapIsDouble?.Invoke() == true) MouseDoubleClick?.Invoke(this, new(default));
        }
    }
}
