# Rules engine

The engine is the class `Game` in `BoltAction.Core`, split over several files.

| File | What is in it |
|---|---|
| `Game.cs` | Set-up, the order bag, order tests, movement, the end of a turn and of the game |
| `Game.Shooting.cs` | Line of sight, cover, hits, damage, casualties, damage to vehicles |
| `Game.Assault.cs` | Assaults and close quarters |
| `Game.Observers.cs` | Barrages, smoke, air strikes, preparatory bombardment |
| `Game.Scoring.cs` | Objectives, victory points, the winner |
| `Game.Records.cs` | Counts what every unit does, for the statistics |
| `Movement.cs` | Where a unit can go |
| `Units.cs`, `Weapons.cs`, `Battlefield.cs`, `Geometry.cs` | Units, weapons and dice, tables and scenarios, points and polygons |
| `GameTypes.cs` | The game types, and how to put one on any battlefield |
| `RuleSettings.cs`, `RuleText.cs` | Values that can be changed, and the names and descriptions of special rules |

## A game from start to end

```mermaid
flowchart TD
    A[Setup: objectives, reserves, deployment] --> B[StartOfTurn: smoke, barrages, aircraft]
    B --> C[OrdersPhase: draw a die, ask for an order]
    C --> D[Activate: order test, then the order]
    D --> C
    C -- bag empty --> E[TurnEnd: ambush, objectives, dice back]
    E --> F{IsFinished?}
    F -- no --> B
    F -- yes --> G[DecideWinner]
```

`PlayAsync` runs all of it. It is asynchronous because a person may take minutes to answer. With two computer players it runs through without waiting.

## Questions and answers

`IPlayer` has one method for each kind of decision: `ChooseReserves`, `Deploy`, `ChooseOrder`, `ChooseMove`, `ChooseTarget`, `ReactToFire`, `OpportunityFire`, `KeepOrder`, `Choose` and `ChoosePoint`. The engine offers only what the rules allow: `MoveOptions` holds every spot, building, transport and enemy in reach, and `TargetOption` every target with a forecast.

## Coordinates

Distances are in inches, from the top left corner of the table. Side 0 is at the bottom and side 1 at the top. Angles are in radians: 0 points right, and a quarter turn points down the table.

## Movement

`MoveOptions` lays a grid of one inch over the table and finds the shortest way to every point in reach (Dijkstra's algorithm, in 16 directions). Rough ground, obstacles, roads, other units and the enemy's closeness limit the steps. Vehicles move in one straight leg with pivots before and after it, so they have a calculation of their own. This is the most expensive part of the engine, and it is done once for each order.

## Forecasts

The engine can work out the average result of an attack without rolling. The screen shows these forecasts to the player, and the computer player uses the same ones. Nobody has better information than anybody else.

## Dice and repeatability

Every roll comes from one `Dice` object with a seed. The same files, the same answers and the same seed always give the same game. Simulations, replays and online play depend on this, so:

- never use another source of chance, the time, or the order of a hash table inside the engine;
- after any change to the engine, raise `Protocol.Version`. See [Release](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Release).

## Events

`Game` reports every event with its kind, its text and the units in it. The log, the sounds, the effects on the table, the recording for the film and the progress of a simulation all come from this.

## Special rules

A unit and an army hold the names of their rules. The engine asks `unit.Has(Rules.X)` or `ArmyRule(unit, Rules.X)` at the place where a rule makes a difference. Names and descriptions are in `RuleText.cs`. See [Add something new](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Add-Something-New).
