# Computer player

`ComputerPlayer` implements `IPlayer`. It looks at what it could do now, estimates what each choice is worth in **army points**, and takes the best. It does not search through future turns.

## Choosing an order

1. **Rank** the units by urgency: a good shot, danger, or orders to pass on.
2. **Think through** the first few. For each possible order it finds the best move and shot, and adds up what that gains.
3. **Take** the unit and order with the highest sum of value and urgency. The move that belongs to it is kept for the next question.

## What counts

| Part | Where it comes from |
|---|---|
| Damage now | The forecast of the shot or assault |
| Damage next turn | The best shot from where the unit would stand, at a discount |
| Danger | What the enemy's weapons are expected to do there, more from units that have yet to act |
| Pins | A share of the unit's worth, and the chance that orders fail |
| The goal of the game | In `ComputerPlayer.Aims.cs`: how far an objective is, against the turns that are left |

The places to look at are chosen first with a quick estimate. Only the best few, spread over the area, are looked at closely.

## Levels of skill

All numbers that shape its judgement are in the record `Judgement`.

| | Units it thinks through | Places for each | Other |
|---|---|---|---|
| Easy | 1 | 4 | Chance spoils its judgement |
| Normal | 3 | 12 | |
| Hard | 3 | 12 | Weighs everything in victory points, and waits with objectives that only count at the end |

To try out other numbers, make a `Judgement` of your own and let it play against `Judgement.Best` many times. `OpponentTests` checks that Hard beats Easy. One game says nothing: use the test in [Simulation and statistics](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Simulation-and-Statistics).

## Limits

- It plans one unit at a time, so it does not combine moves far ahead.
- It knows the whole table, as a person does, but never the dice to come.
- With the same seed it makes the same choices, which simulations need.
