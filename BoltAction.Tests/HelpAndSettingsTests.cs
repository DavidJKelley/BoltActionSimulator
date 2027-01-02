using BoltAction.App;
using BoltAction.App.Help;
using BoltAction.App.Sound;
using BoltAction.Core;

namespace BoltAction.Tests;

/// <summary>The help pages, the settings and where they are kept.</summary>
[Collection("Settings file")]
public class HelpAndSettingsTests
{
    [Fact]
    public void EveryHelpPageHasTextAndEveryLinkAPage()
    {
        Assert.True(HelpBook.Pages.Count >= 20);
        Assert.Equal(HelpBook.Pages.Count, HelpBook.Pages.Select(p => p.Id).Distinct().Count());
        foreach (var page in HelpBook.Pages)
        {
            Assert.NotEmpty(page.Lines);
            foreach (var line in page.Lines)
                foreach (System.Text.RegularExpressions.Match m in HelpBook.Marks().Matches(line.Text))
                    if (m.Groups[1].Success) Assert.Contains(HelpBook.Pages, p => p.Id == m.Groups[1].Value);
        }
    }

    /// <summary>The pages that the windows open at, see HelpWindow.TopicOf and MainWindow.HelpTopic.</summary>
    [Theory, InlineData("start"), InlineData("setup"), InlineData("online"), InlineData("army"), InlineData("scenario"), InlineData("simulation"), InlineData("tournament"), InlineData("film"), InlineData("symbols"),
     InlineData("settings"), InlineData("sharing"), InlineData("match"), InlineData("orders"), InlineData("moving"), InlineData("firing"), InlineData("computer")]
    public void EveryWindowHasItsHelpPage(string id) => Assert.Contains(HelpBook.Pages, p => p.Id == id);

    [Fact]
    public void HelpNamesEveryGameTypeAndCanBeSearched()
    {
        var page = HelpBook.Find("scores");
        Assert.All(GameTypes.All, v => Assert.Contains(page.Lines, l => l.Text.Contains(GameTypes.Name(v))));
        Assert.True(HelpBook.Find("orders").Has("ambush rally"));
        Assert.False(HelpBook.Find("orders").Has("ambush submarine"));
    }

    [Fact]
    public void EverySoundCanBeHeardAndIsNotTooLoud()
    {
        foreach (var e in Enum.GetValues<Effect>())
        {
            var s = SoundBank.Of(e);
            Assert.InRange(s.Length / (double)SoundBank.Rate, 0.1, 4);
            Assert.All(s, v => Assert.InRange(v, -1f, 1f));
            Assert.True(s.Max(Math.Abs) > 0.2);
        }
    }

    [Fact]
    public void SettingsAreKeptAndABrokenFileIsNoTrouble()
    {
        var old = AppSettings.FilePath;
        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            AppSettings.FilePath = Path.Combine(folder, "new", "settings.json");
            Assert.True(AppSettings.Load().Sound);
            new AppSettings { Sound = false, Volume = 25, Skill = Skill.Easy, StopAfterTurns = false }.Save();
            var s = AppSettings.Load();
            Assert.Equal((false, 25.0, Skill.Easy, false), (s.Sound, s.Volume, s.Skill, s.StopAfterTurns));
            File.WriteAllText(AppSettings.FilePath, "{ nonsense");
            Assert.True(AppSettings.Load().Sound);
        }
        finally
        {
            AppSettings.FilePath = old;
            Directory.Delete(folder, true);
        }
    }
}
