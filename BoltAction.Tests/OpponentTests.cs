using BoltAction.Core;

namespace BoltAction.Tests;

/// <summary>How strong the computer player is at each level of skill.</summary>
public class OpponentTests
{
    /// <summary>On every battlefield, once with either army. The rules engine refuses an order that is not allowed.</summary>
    [Fact]
    public async Task HardBeatsEasy()
    {
        string In(params string[] path) => Path.Combine([FullGameTests.Data, .. path]);
        var fields = Directory.GetFiles(In("Battlefields"), "*.xml").Order().ToList();
        var games = await Task.WhenAll(from field in fields from hard in new[] { 0, 1 } select Task.Run(async () =>
        {
            IPlayer Player(int side) => new ComputerPlayer(side + 5, side == hard ? Skill.Hard : Skill.Easy);
            var g = new Game(Battlefield.Load(field), ArmyFile.Load(In("Armies", "US-Infantry.xml")), ArmyFile.Load(In("Armies", "German-Grenadiers.xml")), Player(0), Player(1),
                RuleSettings.Load(In("RuleSettings.xml")), new Dice(11));
            await g.PlayAsync();
            Assert.True(g.Over);
            return g.Winner is not { } w ? 0 : w == hard ? 1 : -1;
        }));
        Assert.True(games.Count(x => x > 0) > games.Count(x => x < 0) + 2, $"won {games.Count(x => x > 0)}, lost {games.Count(x => x < 0)}");
    }
}
