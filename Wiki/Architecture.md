# Architecture

The program is written in C#. One library holds everything about the game itself and knows nothing of screens, files of Windows or phones. Everything else uses it.

```mermaid
flowchart TD
    Data[(Data: armies, battlefields,<br>books, maps, rule values)]
    Core[BoltAction.Core<br>rules, computer player, files,<br>simulation, online client]
    App[BoltAction.App<br>Windows game, WPF]
    Api[BoltAction.Api<br>web API for two players]
    Phone[Mobile/Game<br>phone game]
    Android[Mobile/Android]
    iOS[Mobile/iOS]
    Preview[Mobile/Preview<br>in a browser]
    Tests[BoltAction.Tests]
    Setup[Installer]
    Data --> Core
    Core --> App
    Core --> Api
    Core -- same source files --> Phone
    App -- many of its source files --> Phone
    Phone --> Android
    Phone --> iOS
    Phone --> Preview
    App --> Setup
    App --> Tests
    Api --> Tests
```

## The projects

| Folder | What it is | Built for |
|---|---|---|
| `BoltAction.Core` | The rules engine, the computer player, reading and writing of files, simulations, and the client for online play. No user interface and no packages | .NET 10 |
| `BoltAction.App` | The Windows game, with WPF | .NET 10 for Windows |
| `BoltAction.Api` | The web API that connects two players, with ASP.NET Core | .NET 10 |
| `BoltAction.Tests` | Rule checks, whole games, and games through the API | .NET 10 |
| `Installer` | The setup and uninstall programs | .NET Framework 4.8, which every Windows 10 and 11 has |
| `Mobile` | The phone game and its shells for Android, iPhone and a browser. It is not in the solution | .NET 9 |
| `Data` | The files the game reads | |
| `Wiki` | The pages of this wiki | |

## The central idea

`Game` plays by itself. It asks an `IPlayer` whenever somebody has to decide, and tells its `Observer` about every event. A game is therefore the same whoever plays and whoever watches.

```mermaid
flowchart LR
    Game -- a question --> IPlayer
    IPlayer -- an answer --> Game
    IPlayer --- H[HumanPlayer<br>asks at the screen]
    IPlayer --- C[ComputerPlayer]
    IPlayer --- O[OnlinePlayer<br>sends or receives]
    Game -- every event --> W[log, table, sounds,<br>replay, statistics]
```

- The Windows window, the phone and the tests all start a game in the same way.
- A simulation is a game between two computer players that nobody watches.
- An online game is a game in which the answers of one side come from the network.

## Where to read on

| Subject | Page |
|---|---|
| Turns, moving, shooting | [Rules engine](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Rules-Engine) |
| How the computer decides | [Computer player](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Computer-Player) |
| Many games and what they prove | [Simulation and statistics](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Simulation-and-Statistics) |
| Two computers, one game | [Online play](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Online-Play) |
| Windows and drawing | [Windows app](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Windows-App), [Film and sound](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Film-and-Sound) |
| How WPF code runs on a phone | [Phone app](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Phone-App) |
| The XML files | [Data files](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Data-Files) |
| Why it is made this way | [Design decisions](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Design-Decisions) |

The source has a documentation comment on every type and on nearly every member that other classes can use. Visual Studio shows them when you point at a name.
