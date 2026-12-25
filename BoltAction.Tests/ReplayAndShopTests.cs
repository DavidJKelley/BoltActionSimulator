using System.Xml.Linq;
using BoltAction.Core;

namespace BoltAction.Tests;

public class ReplayAndShopTests
{
    private static readonly string Data = Path.Combine(AppContext.BaseDirectory, "Data");

    [Fact]
    public async Task ReplayRemembersEveryEventAndTurn()
    {
        Replay? replay = null;
        var events = 0;
        var seen = new List<(int Turn, int Kills0, int Kills1)>();
        Game game = null!;
        game = new Game(Battlefield.Load(Path.Combine(Data, "Battlefields", "1-Crossroads.xml")), ArmyFile.Load(Path.Combine(Data, "Armies", "US-Infantry.xml")), ArmyFile.Load(Path.Combine(Data, "Armies", "German-Grenadiers.xml")),
            new ComputerPlayer(3), new ComputerPlayer(5), RuleSettings.Load(Path.Combine(Data, "RuleSettings.xml")), new Dice(3), e =>
            {
                events++;
                replay!.Add(e);
                seen.Add((game.Turn, game.KillPoints(0), game.KillPoints(1)));
                return Task.CompletedTask;
            });
        replay = new Replay(game);
        await game.PlayAsync();

        Assert.Equal(events, replay.Moments.Count);
        Assert.Equal(game.Turn, replay.TurnsDone);
        // What was remembered is what was true then, not what is true now
        Assert.Equal(seen, replay.Moments.Select(m => (m.Turn, m.Scores[1], m.Scores[4])));
        Assert.All(replay.Moments, m => Assert.Equal(game.Units.Count, m.Units.Length));
        Assert.Contains(replay.Moments, m => m.Units.Where((u, i) => u.At != game.Units[i].Position).Any());
        var last = replay.Moments[^1];
        for (var i = 0; i < game.Units.Count; i++) Assert.Equal(game.Units[i].Destroyed, last.Units[i].Destroyed);
    }

    [Fact]
    public void EveryShopLinkBelongsToAUnitOfTheBooksAndToTheStore()
    {
        var books = Book.LoadAll(Path.Combine(Data, "Books"));
        var shop = Shop.Load(Path.Combine(Data, "Shop.xml"));
        Assert.Equal(XElement.Load(Path.Combine(Data, "Shop.xml")).Elements("Unit").Count(), shop.Products.Count);
        Assert.True(shop.Products.Count > 600);
        Assert.All(shop.Products, p =>
        {
            Assert.NotNull(Book.Find(books, p.Key));
            Assert.StartsWith(Shop.Site, p.Value.Page.AbsoluteUri);
        });
        var squad = ArmyFile.Load(Path.Combine(Data, "Armies", "German-Grenadiers.xml")).Units.First(u => u.Entry == "germany/heer-grenadier-squad");
        Assert.Equal("https://store.warlordgames.com/products/", Shop.Site);
        Assert.NotNull(shop.Find(squad.Entry));
        Assert.Null(shop.Find("germany/mule-team"));
        Assert.Null(shop.Find(null));
    }

    [Theory]
    [InlineData("../../evil")]
    [InlineData("x@evil.example")]
    [InlineData("https://evil.example/")]
    public void AShopLinkCannotLeaveTheStore(string product) =>
        Assert.Empty(Shop.Read(new XElement("Shop", new XElement("Unit", new XAttribute("entry", "germany/tiger-i"), new XAttribute("product", product)))).Products);

    [Fact]
    public void EveryWikipediaLinkBelongsToAUnitOfTheBooks()
    {
        var books = Book.LoadAll(Path.Combine(Data, "Books"));
        var wiki = Wiki.Load(Path.Combine(Data, "Wiki.xml"));
        Assert.True(wiki.Articles.Count > 1100);
        Assert.All(wiki.Articles, a =>
        {
            Assert.NotNull(Book.Find(books, a.Key));
            Assert.StartsWith(Wiki.Site, a.Value.Page.AbsoluteUri);
        });
        Assert.Equal("https://en.wikipedia.org/wiki/Tiger_I", wiki.Find("germany/tiger-i")!.Page.AbsoluteUri);
        var odd = Wiki.Read(new XElement("Wiki", new XElement("Unit", new XAttribute("entry", "a/b"), new XAttribute("article", "../../x?y#z")))).Find("a/b")!;
        Assert.Equal("en.wikipedia.org", odd.Page.Host);
        Assert.Empty(odd.Page.Query);
    }
}
