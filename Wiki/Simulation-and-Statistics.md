# Simulation and statistics

## Running many games

`Simulation` plays games in parallel, on all but one of the processor's cores. Every game gets its own copy of the armies and the battlefield, because a game changes them. The seed of each game depends only on the seed of the run and the game's number. Any single game can therefore be played again exactly, which is how *WATCH THE BATTLES* works.

The armies swap table edges after every game. Each battlefield gets two games in a row, one for each side, before the next one has its turn. Results are stored by army, not by side.

`Tournament` runs one simulation for each pairing. All pairings get their first games before any gets its last, so a run that was stopped is still fair.

## Who is better?

`Analysis` uses a two-sided **sign test**: how likely would two equal armies split their wins at least this unevenly? Draws are left out.

| Chance | Verdict |
|---|---|
| 20% or more | Too close to call |
| 5% to 20% | One army is probably better |
| less than 5% | One army is better |

Shares of wins are given with a **Wilson score interval** at 95%. Tournament scores use the same kind of interval, with a draw as half a win.

## Why is it better?

During a game the engine counts for every unit what it destroyed and lost, how, and when (`Game.Records.cs`). `Analysis` compares the armies on a list of factors, such as destroying vehicles, losing units early, or failing orders. A factor is given as a reason only if

- the difference is large enough to be worth a mention,
- it shows in most of the games, and
- where it can be checked, the army wins more often with it than without it.

This shows what goes with winning. It is not proof of a cause.

## Reports

`Report` is a list of headings, paragraphs, tables and charts. `ReportView` shows it in the window, and `ToHtml` writes it as a web page with the charts as SVG. Both draw the same `Chart` objects. The figures for a spreadsheet are a CSV file with one line for each unit in each game.
