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
