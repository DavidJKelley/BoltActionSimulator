# Save and trade a match

A match file holds one whole game. Others can watch it, look at the figures, and play the armies in it. It is an XML file like those for armies and battlefields, and needs no server.

## Save one

1. Play a game to the end.
2. Choose **Save the match…** among the answers above the table. On a phone it is under the table, and the phone asks what to do with the file.

Any finished game will do: against the computer, against a person, or played by the computer alone with AUTO-PLAY.

## Open one

**OPEN MATCH** on the main window, or in the phone's Menu, asks for the file. You see the result, what every unit did, and the log.

- **Watch in 3D** plays the whole match as a [film](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Watch-and-Save-a-Battle).
- **Export** saves either army as an army file, so that you can play it.

## What is in it

- Both armies with all their units, the table with its terrain, the rule values and the scores.
- Every event of every turn, with the text of the log, the scores, and where every unit and man stood after it.
- The day, the version of the game, and whether a person or the computer played each side.

## What is left out

Names and player ids of the players, and the names that were typed for armies, platoons, units, weapons and the battlefield. Units have their names from the army book instead.

**Names of places on the table stay**, because the log speaks of them. And after a game against a person, the file shows that person's whole army.

## Analyze it with your own program

`Data/README.md` describes every part. This lists the units by the points they destroyed:

```powershell
$match = [xml](Get-Content match.xml -Raw -Encoding UTF8)
$match.Match.Result.Unit | Sort-Object { [double]$_.destroyed } -Descending | Select-Object -First 10 side, name, points, destroyed, lost
```
