# Build and test

## What you need

- Windows 10 or 11
- Visual Studio 2026 with the *.NET desktop development* workload, or the .NET 10 SDK alone
- For Android: the Android workload for .NET 9, the Android SDK and a JDK. Visual Studio's installer brings all three

## The Windows game

Open `BoltActionGame.sln`, set **BoltAction.App** as the startup project and press F5. Or from a command line in the repository's folder:

```powershell
dotnet run --project BoltAction.App
```

Use a Release build for simulations. Debug is several times slower.

## Tests

```powershell
dotnet test BoltAction.Tests -c Release
```

| Tests | What they check |
|---|---|
| `RulesTests`, `GameTypeTests` | Single rules, and every game type |
| `FullGameTests`, `BigBattleTests` | Whole games of computer against computer, also with very large armies |
| `OpponentTests` | That the hard opponent beats the easy one |
| `BooksTests`, `EditingTests` | Army books and the builders |
| `ListImportTests`, `ListExportTests` | PDFs |
| `SimulationTests`, `TournamentTests` | Many games, statistics and reports |
| `OnlineTests` | The API, and whole games through it |
| `HelpAndSettingsTests`, `ReplayAndShopTests` | Help pages, settings, sounds, recordings and links |

The tests play many whole games and can take more than ten minutes. An online test can run out of time when the computer is busy with something else. Run it again by itself before you look for a mistake.

## The server

```powershell
dotnet run --project BoltAction.Api
```

## The phone game in a browser

```powershell
cd Mobile
dotnet run --project Preview
```

Then open `http://localhost:5178` and make the window narrow.

`Mobile` has its own `global.json`, which chooses the .NET 9 SDK. Run its commands from inside that folder.

## Conventions

- Nullable reference types are on, and a build has no warnings. Keep it that way.
- Comments are plain sentences that say what something is for. Types, and members that other classes use, have a `<summary>`.
- Rules belong in `BoltAction.Core`. The windows only ask and show.
- No packages in the game itself, apart from those of the tests.
- No PDFs or ebooks in the repository. `.gitignore` keeps them out.
