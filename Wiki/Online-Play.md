# Online play

## The idea

Both computers run the whole game from the same files. Only **decisions** travel. The server gives the order of decisions and makes the dice, and does not know the rules.

```mermaid
sequenceDiagram
    participant A as Player A's game
    participant S as API
    participant B as Player B's game
    A->>S: offer: army, battlefield, rule values
    S-->>A: a code
    B->>S: join with the code: army
    A->>S: setup
    B->>S: setup
    S-->>A: all files and the first seed
    S-->>B: all files and the first seed
    Note over A,B: both start the same game
    A->>S: decision 0, with a fingerprint
    S-->>A: new seed
    S-->>B: decision 0 and the same seed
    Note over A,B: both carry it out with the same dice
    B->>S: decision 1, with a fingerprint
    S-->>A: decision 1 and a new seed
```

- **Dice.** The server draws a new seed after every decision, so nobody can know the dice before deciding.
- **Fingerprint.** Every decision carries a short hash of the game's state. When the two games differ, they stop with a message.
- **Version.** `Protocol.Version` in `Contracts.cs` has to be the same everywhere.
- **Coming back.** A game that was closed gets all decisions again, and plays through them quickly to where it was.

`OnlinePlayer` wraps the player at the screen and sends each answer, or waits for the other side's answer. `OnlineSession` follows the match and keeps trying when the connection is lost. `OnlineClient` makes the calls.

## The API

Every call except registration and those for shared results carries the player's id and key in the `Authorization` header. Messages are JSON; the records are in `BoltAction.Core/Online/Contracts.cs`.

| Call | What it does |
|---|---|
| `GET /` | Says that the API is running |
| `POST /api/players` | Makes a player: an id and a secret key |
| `POST /api/invites` | Offers a game and gives a code |
| `GET /api/invites/{code}` | What game a code stands for |
| `POST /api/invites/{code}/join` | Joins that game |
| `POST /api/available` | Joins whoever has waited longest, or waits |
| `GET /api/matches` | The player's games that are not over |
| `GET /api/matches/{id}` | News about a match. The call waits up to 20 seconds for some |
| `GET /api/matches/{id}/setup` | All files, the names and the first seed |
| `POST /api/matches/{id}/decisions` | Adds a decision, and answers with the new seed |
| `POST /api/matches/{id}/leave` | Withdraws an offer, or resigns |
| `POST /api/matches/{id}/claim` | Claims the win when the other player's time is up |
| `POST /api/matches/{id}/finish` | Reports the result |
| `POST /api/results` | Takes the result of a game. No id and no key: it is not linked to a player |
| `GET /api/results/totals` | The totals of all shared results, for everybody |
| `GET /api/results` | Every single result, with the server's `ResultsKey` in place of a player's key |

[Share results](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Share-Results) explains the last three.

When the API refuses something, the answer has a fitting status code and a sentence for the player.

## The server inside

- `Program.cs` maps the addresses and limits how many calls one address can make.
- `Lobby.cs` has all the logic, behind one lock. It limits the number of players, matches and decisions.
- `ResultPool.cs` keeps shared results, and adds them up. It only takes values that the game can make, so no free text gets in.
- `Store.cs` keeps each player and match as a JSON file, written to a new file first and then renamed, so that a crash leaves no half file.

Because everything is in the memory of one process, the API must run as **one** instance.

## What it protects against, and what not

Nobody can act for another player without the key, know the dice beforehand, or make decisions out of turn. Both games check each other. But each game knows the whole table and both army lists, as on a real table, so somebody who changes the program could read both lists and the enemy's reserves. It is made for friends, not for prizes.
