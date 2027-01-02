using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using BoltAction.Core;
using BoltAction.Mobile;
using MfflManager.Theming;

namespace BoltAction.App
{
    /// <summary>The player's army and battlefield files: to send them to somebody, or to remove them. Windows has its Explorer for this.</summary>
    internal sealed class FilesWindow : Window
    {
        private readonly ListBox _armies = new() { Class = "grow" }, _fields = new() { Class = "grow" };
        private readonly TextBlock _status = Ui.Hint("Choose a file first. New files come in under NEW GAME, with Upload.");
        private readonly Tabs _tabs;

        /// <summary>Builds the screen.</summary>
        public FilesWindow()
        {
            Title = "Files";
            _tabs = Ui.Tabs("seg", Ui.Tab("Armies", "page", _armies), Ui.Tab("Battlefields", "page", _fields));
            Content = Ui.Box("page", _tabs, _status, Ui.Box("answers",
                Ui.Button("Send", (_, _) => { if (Chosen is { } f) Bridge.Phone.Share(f.FilePath); }, "main", "Send the file to another app, or keep a copy somewhere else"),
                Ui.Button("Remove", (_, _) => Remove())));
            Fill();
        }

        private FileRow? Chosen => (_tabs.Selected == 0 ? _armies : _fields).SelectedItem is OwnFile f ? f.Row : null;

        private void Fill()
        {
            foreach (var (list, folder) in new[] { (_armies, "Armies"), (_fields, "Battlefields") })
                list.ItemsSource = Directory.GetFiles(Path.Combine(App.DataFolder, folder), "*.xml").Order(FileRow.InOrder).Select(p => new OwnFile(new FileRow(p, folder == "Armies"))).ToList();
        }

        private void Remove()
        {
            if (Chosen is not { } f || HelmDialog.Show(this, $"{f.Name} is deleted from this phone. This cannot be undone.", "Remove the file?", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            try { File.Delete(f.FilePath); _status.Text = $"{f.Name} is removed."; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _status.Text = ex.Message; }
            Fill();
        }
    }

    /// <summary>A file with its name on the phone: two files can hold armies of the same name.</summary>
    internal sealed record OwnFile(FileRow Row);

    /// <summary>What this game is.</summary>
    internal sealed class AboutWindow : Window
    {
        /// <summary>Builds the screen.</summary>
        public AboutWindow()
        {
            Title = "About";
            static int Files(string folder) => Directory.GetFiles(Path.Combine(App.DataFolder, folder), "*.xml").Length;
            var books = ArmyWindow.Books;
            var facts = Ui.Box("facts");
            foreach (var (count, name) in new[] { (books.Count, "army books"), (books.Sum(b => b.Entries.Count), "units"), (Files("Armies"), "armies"), (Files("Battlefields"), "battlefields") })
                facts.Children.Add(Ui.Box("fact", new TextBlock { Text = $"{count:#,0}", Class = "big" }, Ui.Hint(name)));
            Content = Ui.Scroll(Ui.Box("page about", new Border { Class = "scene" },
                new TextBlock { Text = $"Version {typeof(App).Assembly.GetName().Version?.ToString(2)} for phones", Foreground = UnitRow.Theme("AmberBrush"), FontWeight = FontWeights.SemiBold },
                Ui.Body("Build an army, choose a battlefield and play against the computer or another person, or watch the computer play both sides."), facts,
                Ui.Hint("A personal project for testing army lists. It is not made or endorsed by Warlord Games. Bolt Action is their game, and you need their rulebook and army books to play it on a table.")));
        }
    }
}

namespace BoltAction.App.Help
{
    /// <summary>The help: the list of its pages, and over it the page that was chosen.</summary>
    public sealed class HelpWindow : Window
    {
        private readonly TextBox _find = new() { Tag = "Find a word" };
        private readonly StackPanel _list = Ui.Box("helplist"), _page = Ui.Box("helppage");
        private readonly ScrollViewer _scroll;
        private readonly Button _back, _all;
        private readonly Stack<string> _before = [];
        private readonly StackPanel _contents;
        private string? _now;

        /// <summary>The page of the help that fits a window.</summary>
        public static string TopicOf(Window? w) => w switch
        {
            MainWindow m => m.HelpTopic,
            NewGameWindow => "setup", OnlineWindow => "online", ArmyWindow => "army", FieldWindow => "scenario", Film.FilmWindow => "film", SymbolsWindow => "symbols", SettingsWindow => "settings", FilesWindow => "files", MatchWindow => "match", TotalsWindow => "sharing",
            { Owner: { } o } => TopicOf(o),
            _ => "start"
        };

        /// <summary>Shows the help at a topic.</summary>
        public static void Open(Window owner, string? topic = null)
        {
            var w = new HelpWindow { Owner = owner };
            w.Go(topic ?? TopicOf(owner));
            w.ShowDialog();
        }

        private HelpWindow()
        {
            Title = "Help";
            _find.TextChanged += (_, _) => Fill();
            _back = Ui.Button("Page before", (_, _) => { if (_before.TryPop(out var id)) { _now = null; Go(id); } });
            _all = Ui.Button("All pages", (_, _) => { _contents!.Visibility = Visibility.Visible; _scroll!.Visibility = _all!.Visibility = Visibility.Collapsed; });
            _contents = Ui.Box("page grow", _find, Ui.Scroll(_list, "grow"));
            _scroll = Ui.Scroll(_page, "grow");
            Content = Ui.Box("page flush", _contents, _scroll, Ui.Box("answers", _all, _back));
            Fill();
        }

        private void Fill()
        {
            _list.Children.Clear();
            string? group = null;
            foreach (var p in HelpBook.Pages.Where(p => p.Has(_find.Text)))
            {
                if (p.Group != group) _list.Children.Add(Ui.Label(group = p.Group));
                _list.Children.Add(Ui.Button(p.Title, (_, _) => Go(p.Id), "wide"));
            }
            if (_list.Children.Count == 0) _list.Children.Add(Ui.Hint("No page has these words."));
        }

        /// <summary>Turns to a page.</summary>
        private void Go(string id)
        {
            var page = HelpBook.Find(id);
            (_contents.Visibility, _scroll.Visibility, _all.Visibility) = (Visibility.Collapsed, Visibility.Visible, Visibility.Visible);
            if (page.Id == _now) return;
            if (_now is not null) _before.Push(_now);
            _now = page.Id;
            _back.IsEnabled = _before.Count > 0;
            _page.Children.Clear();
            _page.Children.Add(new TextBlock { Text = page.Title, Class = "title" });
            foreach (var l in page.Lines)
            {
                var text = new TextBlock { Class = l.Kind switch { LineKind.Header => "head", LineKind.Bullet => "bullet", LineKind.Number => "bullet", _ => "para" } };
                if (l.Kind is LineKind.Bullet or LineKind.Number) text.Inlines.Add(new Run(l.Kind == LineKind.Bullet ? "•  " : $"{l.Number}.  ") { Foreground = UnitRow.Theme("AmberBrush") });
                Write(text.Inlines, l.Text);
                _page.Children.Add(text);
            }
            _scroll.ScrollToTop();
        }

        /// <summary>Writes a line with its bold words and links.</summary>
        private void Write(InlineCollection to, string text)
        {
            var at = 0;
            foreach (System.Text.RegularExpressions.Match m in HelpBook.Marks().Matches(text))
            {
                if (m.Index > at) to.Add(new Run(text[at..m.Index]));
                at = m.Index + m.Length;
                if (m.Groups[1].Success)
                {
                    var id = m.Groups[1].Value;
                    var link = new Hyperlink(new Run(m.Groups[2].Value)) { Foreground = UnitRow.Theme("CyanBrush") };
                    link.Click += (_, _) => Go(id);
                    to.Add(link);
                }
                else if (m.Groups[3].Success) to.Add(new Run(m.Groups[3].Value) { FontWeight = FontWeights.SemiBold });
                else to.Add(new Run(m.Groups[4].Value) { Foreground = UnitRow.Theme("SandBrush") });
            }
            if (at < text.Length) to.Add(new Run(text[at..]));
        }
    }
}
