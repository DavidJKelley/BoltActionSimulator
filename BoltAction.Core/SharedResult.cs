using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using BoltAction.Core.Online;

namespace BoltAction.Core;

/// <summary>One unit in a shared result.</summary>
/// <param name="Entry">Its place in the army books, such as "usa/medic"; null for a unit the player made, whose name is not shared.</param>
/// <param name="Lost">The points it lost.</param>
/// <param name="Destroyed">The points of the enemies it destroyed.</param>
public sealed record SharedUnit(string? Entry, UnitKind Kind, Quality Quality, int Points, int Lost, int Destroyed);

/// <summary>One side in a shared result.</summary>
/// <param name="Nation">The army book, such as "usa"; null for an army without one.</param>
/// <param name="Attacker">This side attacked, in a game type that has an attacker.</param>
/// <param name="Units">Null for another person's army: that person did not agree to share it.</param>
public sealed record SharedSide(string? Nation, int Points, int OrderDice, bool Attacker, int VictoryPoints, int KillPoints, int PointsDestroyed, SharedUnit[]? Units);

/// <summary>How a game ended for the player who shares it.</summary>
public enum SharedOutcome { Lost, Draw, Won }

/// <summary>
/// The result of one finished game, as a player who agreed to it shares it. It holds nothing that a player typed: no names of players,
/// armies, units or battlefields, and no player id.
/// </summary>
/// <param name="Format">The version of this record.</param>
/// <param name="Engine">The version of the rules engine, see <see cref="Protocol.Version"/>.</param>
/// <param name="Game">Names the game. Both players of an online game get the same, so that it is not counted twice.</param>
/// <param name="Day">The day, in UTC, without the time.</param>
/// <param name="HouseRules">The rule values were not the usual ones.</param>
/// <param name="Computer">How well the computer opponent played; null against a person.</param>
/// <param name="AutoPlay">The computer played for the player in at least a part of the game.</param>
/// <param name="Side">0 for the bottom of the table, 1 for the top: both players of an online game may share their result.</param>
/// <param name="Mine">The side of the player who shares the result.</param>
/// <param name="Enemy">The other side.</param>
public sealed record SharedResult(int Format, int Engine, string Game, DateOnly Day, VictoryCondition GameType, int Turns, bool HouseRules, Skill? Computer, bool AutoPlay,
    SharedOutcome Outcome, int Side, SharedSide Mine, SharedSide Enemy)
{
    /// <summary>Raise this when the record changes.</summary>
    public const int CurrentFormat = 1;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>Makes the record of a game that is over.</summary>
    /// <param name="side">The side of the player who shares it.</param>
    /// <param name="books">The army books: only what is in them is named.</param>
    /// <param name="computer">How well the computer opponent played; null against a person, whose units are then left out.</param>
    /// <param name="code">The code that stands for the game, from <see cref="NewCode"/>.</param>
    public static SharedResult Of(Game game, int side, IReadOnlyList<Book> books, Skill? computer, bool autoPlay, string code, DateOnly day)
    {
        if (!game.Over) throw new InvalidOperationException("Only a finished game has a result.");
        return new(CurrentFormat, Protocol.Version, code, day,
            game.Field.Scenario.Victory, game.Turn, !game.Settings.AreUsual(), computer, autoPlay,
            game.Winner is not { } w ? SharedOutcome.Draw : w == side ? SharedOutcome.Won : SharedOutcome.Lost,
            side, Of(game, side, books, true), Of(game, 1 - side, books, computer is not null));
    }

    /// <summary>A code that stands for a game. Both players of an online match get the same, which does not give away the id that the server uses.</summary>
    /// <param name="match">The id of an online match; null for a game against the computer.</param>
    public static string NewCode(string? match) => match is null ? RandomNumberGenerator.GetHexString(32, true) : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("shared result " + match)))[..32];

    private static SharedSide Of(Game game, int side, IReadOnlyList<Book> books, bool withUnits)
    {
        var army = game.Armies[side];
        // Spotters belong to their gun and have no order die of their own in the list
        var units = army.Units.Where(u => u.SpotterFor is null).ToList();
        var nation = books.FirstOrDefault(b => b.Nation == (string?)army.Source?.Attribute("book"))?.Nation;
        return new(nation, army.Points, units.Count, game.Field.Scenario.OneSided && game.Field.Scenario.Attacker == side,
            game.Score(side), game.KillPoints(side), game.PointsDestroyed(side), withUnits ? [.. units.Select(Unit)] : null);

        SharedUnit Unit(Unit u)
        {
            var r = game.Records[u];
            return new(Book.Find(books, u.Entry)?.Key, u.Kind, u.Quality, u.Points, (int)Math.Round(r.Lost), (int)Math.Round(r.Destroyed.Values.Sum()));
        }
    }

    /// <summary>The record as text, just as it is shared.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, Json);
    /// <summary>Reads a record; null when the text is not one.</summary>
    public static SharedResult? FromJson(string json)
    {
        try { return JsonSerializer.Deserialize<SharedResult>(json, Json); }
        catch (JsonException) { return null; }
    }
}
