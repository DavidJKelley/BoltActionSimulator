using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using BoltAction.Core;
using MfflManager.Theming;

namespace BoltAction.App;

/// <summary>The links from a unit to its history in Wikipedia and to its models in Warlord Games' store.</summary>
public static class UnitLinks
{
    private static readonly Lazy<Shop> Shop = new(() => Core.Shop.Load(Path.Combine(App.DataFolder, "Shop.xml")));
    private static readonly Lazy<Wiki> Wiki = new(() => Core.Wiki.Load(Path.Combine(App.DataFolder, "Wiki.xml")));

    /// <summary>Puts the links in a text block, or hides it if the unit has none.</summary>
    public static void Show(TextBlock text, string? entry)
    {
        var (article, product) = (Wiki.Value.Find(entry), Shop.Value.Find(entry));
        text.Visibility = article is null && product is null ? Visibility.Collapsed : Visibility.Visible;
        // The same links stay, so that a click is not lost when the box is written again
        if (Equals(text.Tag, (article, product))) return;
        text.Tag = (article, product);
        text.Inlines.Clear();
        if (article is not null) Add("History on Wikipedia: ", article.Title, article.Page);
        if (article is not null && product is not null) text.Inlines.Add(new LineBreak());
        if (product is not null) Add("Buy the models from Warlord Games: ", product.Title, product.Page);

        void Add(string words, string title, Uri page)
        {
            var link = new Hyperlink(new Run(title)) { Foreground = UnitRow.Theme("CyanBrush"), ToolTip = $"Opens {page.AbsoluteUri} in your browser" };
            link.Click += (_, _) => Open(page, Window.GetWindow(text));
            text.Inlines.Add(words);
            text.Inlines.Add(link);
        }
    }

    private static void Open(Uri page, Window? owner)
    {
        try { Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { HelmDialog.Show(owner, $"The browser did not open: {ex.Message}\n\n{page.AbsoluteUri}", "No browser", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
