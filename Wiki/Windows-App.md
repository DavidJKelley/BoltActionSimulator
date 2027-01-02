# Windows app

`BoltAction.App` is a WPF program. It uses the code-behind of its windows and a few classes, and no framework.

| Class | What it does |
|---|---|
| `App` | The opening picture while files are read, then the main window |
| `MainWindow` | Runs a game: shows each question, the log, the score and the selected unit |
| `HumanPlayer`, `Prompt` | The `IPlayer` for the person at the screen |
| `TableView` | Draws the table and turns clicks into points |
| `MapPainter`, `UnitSymbol`, `BattleEffects` | Ground and terrain, the symbols of units, tracers and blasts |
| `NewGameWindow`, `OnlineWindow` | Choosing what to play |
| `EditorWindow`, `ArmyWindow`, `FieldWindow` | The builders |
| `DesignView`, `Form` | The table that can be drawn on, and the fields of the builders |
| `SimulationWindow`, `TournamentWindow`, `ReportView`, `ChartView` | Many games and their reports |
| `Help/` | The help: one text file with pages and links |
| `Film/`, `Sound/` | See [Film and sound](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Film-and-Sound) |
| `Theming/` | The look of the windows, taken over from another project and not to be changed here |

## How a question reaches the player

1. `Game` calls a method of `HumanPlayer`.
2. `HumanPlayer` makes a `Prompt` with everything that can be answered, and gives it to the window.
3. `MainWindow` shows its text and buttons, and `TableView` marks the spots or targets.
4. A click or a button calls `Prompt.Answer`, and the game goes on.

`Prompt` also knows how the computer would answer. *Choose for me* and AUTO-PLAY use that.

The game runs on the window's own thread. This works because it waits at every question. Long work, such as simulations, runs in the background.

## The builders

`EditDocument` holds an army or battlefield as XML. Every field writes straight into it, every change can be undone, and comments in the file survive. After each change the document is read by the same code that reads files for a game. So CHECKS says exactly what would happen in a game.

## Settings

`AppSettings` is kept in `%APPDATA%\BoltActionGame\settings.json`, and the player's keys for servers in `online.json` beside it.

## Match files

`Replay` records every event with a snapshot of the units. `MatchFile` in `BoltAction.Core` writes it as XML and reads it back, and `MatchWindow` shows it. A file holds what happened, not the dice, so it can still be watched after the rules engine has changed. Raise `MatchFile.Format` when older versions could no longer read a file.

## Shared results

A player can agree to share results. `SharedResult` in `BoltAction.Core` is the record of one finished game, without any text that a player typed. `ResultSharing` keeps records in the folder `SharedResults` beside the settings, and only after the player agreed. It sends them in the background after a game, and deletes what was sent. What cannot be sent waits.

- `UsualServer` is empty. Put the address of your server there to offer it to everybody.
- Raise `ResultSharing.Terms` when more is shared, or when the people who can see the results change. Everyone is then asked again. Another server needs a new yes as well.
- Both players of an online game send a record with the same `Game`, each with the units of their own army only. The server counts such a pair once.
