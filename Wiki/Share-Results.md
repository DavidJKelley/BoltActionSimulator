# Share results

Players can agree to have the results of their games pooled, to see which armies do well. Nobody has to, and the game works the same without it.

## For players

1. Open SETTINGS and type the address of the server under SHARED RESULTS. Ask the person who runs it.
2. Tick *Share the results of my games*, read what is shared, and answer Yes.

The result of every game you finish is then sent. *See the totals* shows what everybody shared together. When the server cannot be reached, results wait for the next game.

| Shared | Not shared |
|---|---|
| The day, game type, turns, your side of the table, which side attacked, scores and who won | Your name and player id |
| Person or computer, its level, and whether AUTO-PLAY was used | Names you typed for armies, units and battlefields |
| The version of the game, and whether rule values were changed | The units of another person's army |
| Nation, points and order dice of each army | Games you break off, simulations and tournaments |
| For each unit: its entry in the army book, kind, quality, points, losses and what it destroyed | |
| A code that stands for the game | |

Switching it off deletes the results that wait. Those that were sent cannot be taken back, because nothing in them says whose they are.

## For whoever runs the server

[Host a server](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Host-a-Server) says how to set it up, with a key of your own as `ResultsKey`. Everybody can see the totals. To read the single results:

```powershell
Invoke-WebRequest https://a-name-of-your-own.azurewebsites.net/api/results -Headers @{ Authorization = 'Bearer a-long-secret' } -OutFile results.json
```

- Like every web server, it sees the internet address a result comes from. The program only uses it to limit the number of calls and does not keep it. Azure can log it if you switch its logs on.
- Totals leave out games with changed rule values, and armies that are not from a book. The single results have them all.
- Nothing checks that a result was really played. Somebody who wants to can send invented ones.
