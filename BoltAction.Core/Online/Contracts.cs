namespace BoltAction.Core.Online;

/// <summary>What the game and the API agree on.</summary>
public static class Protocol
{
    /// <summary>Raise this whenever the rules engine or these messages change: only copies with the same number can play each other.</summary>
    public const int Version = 4;
    /// <summary>The largest army or battlefield file that is accepted, in characters.</summary>
    public const int MaxFile = 300_000;
    /// <summary>The time limits for a decision that can be chosen, in seconds.</summary>
    public static readonly int[] MoveTimes = [120, 300, 600, 1800, 86400];
}

/// <summary>A player's identity. The id may be shown to others; the key proves who the player is and stays on the computer.</summary>
public sealed record PlayerKey(string Id, string Key);

/// <summary>An army list as it is sent to the other player.</summary>
public sealed record ArmyEntry(string Name, int Points, string Xml);

/// <summary>A game somebody offers: with a code, or to whoever is available next.</summary>
/// <param name="MoveSeconds">How long a player may take over one decision before the other can claim the win.</param>
public sealed record GameOffer(int Protocol, string PlayerName, ArmyEntry Army, string FieldName, string FieldXml, string RulesXml, int MoveSeconds);
/// <summary>What a player sends to join a game with a code.</summary>
public sealed record JoinRequest(int Protocol, string PlayerName, ArmyEntry Army);

/// <summary>What a code stands for, before joining.</summary>
public sealed record OfferInfo(string PlayerName, string PlayerId, string ArmyName, int Points, string FieldName, int MoveSeconds);

/// <summary>A match and the side this player has in it: 0 made the offer, 1 joined.</summary>
public sealed record Ticket(string MatchId, int Side, string? Code);

/// <summary>One of the player's matches that is not over.</summary>
public sealed record MatchInfo(string MatchId, int Side, string? Code, string? Opponent, string FieldName, bool Playing, int Decisions);

/// <summary>Everything both copies of the game need to play the same game.</summary>
public sealed record MatchSetup(int Seed, string FieldXml, string RulesXml, ArmyEntry[] Armies, string[] Names, string[] Ids, int MoveSeconds);

/// <summary>An answer to one of the engine's questions. Units and terrain are given by their place in the game's lists.</summary>
/// <param name="Check">A fingerprint of the game before the decision, to notice when the two copies differ.</param>
public sealed record Decision(string Kind, string Check, int[]? Units = null, double? X = null, double? Y = null, double? Facing = null,
    int? Terrain = null, string? Order = null, bool? Yes = null);

/// <param name="Seed">For the dice from here on. The API draws it after the decision, so nobody can know the dice before deciding.</param>
public sealed record Move(int Side, int Seed, Decision Decision);
/// <summary>A decision with its number in the game, from 0.</summary>
public sealed record MovePost(int Index, Decision Decision);

/// <summary>Nobody has joined yet, the game is on, or it has ended.</summary>
public enum MatchPhase { Waiting, Playing, Over }
/// <summary>How a match ended: played out, given up, lost on time, or called off.</summary>
public enum MatchEnd { Finished, Resigned, TimedOut, Cancelled }

/// <param name="Moves">The decisions the caller does not have yet.</param>
/// <param name="OpponentAway">Seconds since the other player's game was last heard from; null before there is one.</param>
/// <param name="Owes">The side whose decision is awaited, if the API knows it.</param>
/// <param name="SecondsLeft">What is left of that side's time.</param>
public sealed record MatchState(int Version, MatchPhase Phase, Move[] Moves, string? Opponent, int? OpponentAway, int? Owes, int? SecondsLeft,
    MatchEnd? End, int? Winner);

/// <summary>What each game reports at its end: the winning side, or null for a draw.</summary>
public sealed record FinishPost(int? Winner);
/// <summary>Sent in place of an answer when the API refuses something.</summary>
public sealed record Problem(string Message);
