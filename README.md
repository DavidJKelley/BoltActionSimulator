# Bolt Action battle simulator

Play an army list against the computer, with third edition Bolt Action rules, on battlefields defined in XML.
A private testing tool; Bolt Action is a game by Warlord Games.

There is a Windows version, which this file describes, and a [phone version](#on-a-phone) with the same rules, armies and battlefields.

The folder `Wiki` holds a longer manual: every feature of the game, how-to guides, and how the program is made. [Its first page](Wiki/Home.md) lists the rest.

## Run it

Open `BoltActionGame.sln` in Visual Studio 2026 (with the .NET desktop development workload), set **BoltAction.App** as the startup
project and press F5. It needs .NET 10. From a command line: `dotnet run --project BoltAction.App`.

## Installer

`Installer\build-installer.ps1` makes `Installer\Output\BoltActionSimulator-Setup-<version>.exe`. It installs the game on any 64-bit Windows 10 or 11, for one Windows
account and without an administrator, and brings its own .NET 10, which the script copies from this PC. Raise `<Version>` in `BoltAction.App\BoltAction.App.csproj` for an update.

- Everything in `Data` goes into the installer, also armies you saved there. Results in `Data\Analyses` do not.
- An update replaces the game, and leaves armies, battlefields and other files in `Data` alone that the player made or changed. Uninstalling leaves them too, unless the player ticks that they can go.
- The installer is not signed, so Windows warns about an unknown publisher. A certificate for signing code would end that.
- `/silent`, `/dir="folder"` and `/nodesktop` install without a window.

## On a phone

`Mobile` holds the game for Android phones and iPhones. It uses the source files of the Windows game, so rules, computer opponent, army books, sample armies and battlefields are the same.

| | Windows | Phone |
|---|---|---|
| Play the computer, or let it play both sides (AUTO-PLAY) | yes | yes |
| Play another person | yes | yes |
| Army builder, scenario builder | yes | yes |
| Import a list printed as PDF | yes | yes, but not when the PDF holds only pictures of the pages |
| 3D film | yes, also saved as a video | yes, to watch only |
| SIMULATE and TOURNAMENT | yes | no |
| Change the rule values, add a ground picture | yes | no |

- **Android**: `Mobile\build-android.ps1` makes `Mobile\Output\BoltAction-1.0.apk`. Copy it to the phone and tap it.
- **iPhone**: the project is written, but the app has not been made yet. Apple's tools only run on a Mac; one can be rented online for each build.

So far the phone version has only been tried in a browser at phone sizes. `Mobile\README.md` has all the steps, and what is needed for an iPhone without a Mac.
Armies and battlefields go from one to the other as files: *Send* under FILES on the phone, *Upload* in New game on either.

## Play

The game opens with a splash screen while it loads; a click ends it early. **ABOUT** shows it again. Press **NEW GAME**, choose two armies and a battlefield, then follow the amber question above the table. HELP explains the controls. AUTO-PLAY lets the
computer play your side as well, to watch how a list does.

**Game type**: every battlefield has one of its own, and New game can put any other on it, or roll a die for one as the rulebook does. The objectives
and zones that a type needs are put on the map. There are the rulebook's six battle scenarios, Grand Tactical, its five story scenarios, and
**Kill Points**, where whoever destroys more enemy units wins.

**The scores** are always shown side by side. *Victory points* are what the game type scores, and decide who wins. *Kill points* are the number of
enemy units destroyed, and the small *Points* under them are what those units cost. Medics and spotters do not count. In a game for objectives they can
point in opposite directions. The end of the game, simulations and saved reports give all three.

**Symbols** show what each unit is: blue and rounded for yours, red and pointed for the enemy's. The rim has the colour of the unit's order. SYMBOLS
explains them. With more than 34 units on the table only the symbols are shown; point at a unit to see its name.

**The battle in 3D**: after every turn the game waits, and you can go on or watch the turn, or all turns so far, as a 3D film. *Do not stop after turns*
switches that off; **3D REPLAY** shows the film at any time. When the game is over you can watch the whole battle. The camera follows the action or stays
over the table; drag to look around yourself. **Save as video** writes what *Show* says, one turn or the whole battle, as an MP4 file (1920 x 1080). A turn of a
minute and a half takes about 40 seconds to save and about 100 MB. Against another person the game does not wait after turns, but 3D REPLAY works.

**The models**: the UNIT box, and the army builder, have a link to the unit's page in Warlord Games' own store. Units without a link were not found there.
A second link opens the Wikipedia article on the real vehicle, weapon or kind of unit.

**HELP**, or F1 in any window, opens the help at the page for what you are doing there. During a game it is the page for the question on the screen.

**SETTINGS** has the sound effects (on or off, and how loud), how well the computer plays, whether the game stops after every turn, and whether the results of your games are shared (off unless you agree). The sounds are made by the
program itself, play in the 3D film too, and go into the videos you save. The choices are kept in `%APPDATA%\BoltActionGame\settings.json`.

## Trade a match

When a game is over, **Save the match…** writes the whole game to one XML file: both armies, the table, the rule values, the scores, everything that happened and where
every unit stood after it. **OPEN MATCH** opens such a file, on Windows and on a phone. It shows the result, what every unit did and the log, plays the match as a 3D film, and takes either army out as an army file.
The format is in `Data\README.md`, for programs that analyze matches.

Players' names and ids, and the names typed for armies, platoons, units, weapons and the battlefield, are left out. Names of places on the table stay, because the log speaks of them.

## With and without a server

Both versions work by themselves, without an account and without the internet. Only two things use a server, and only when you enter one: **PLAY A PERSON**, and sharing results.
The links to Warlord's store and Wikipedia open your browser.

## Share results

A player can agree in SETTINGS to have the results of finished games pooled with those of others. It is off until the player types a server's address, reads what is shared and says yes.

- **Shared**: the day, the game type, the turns, the scores, the level of the computer, and for each unit its entry in the army book, quality, points, losses and what it destroyed.
- **Never shared**: names, player ids, anything a player typed, and the units of another person's army.
- **Everybody** can see the totals, with *See the totals* or at `/api/results/totals`. **Single results** only go to whoever has the key that the server was set up with, as a file that other programs can read.

The server is the same `BoltAction.Api` that connects players; see below. Set it up with `.\deploy.ps1 -Name a-name-of-your-own -ResultsKey a-long-secret`, and read the single results with

```powershell
Invoke-WebRequest https://a-name-of-your-own.azurewebsites.net/api/results -Headers @{ Authorization = 'Bearer a-long-secret' } -OutFile results.json
```

Put its address into `ResultSharing.UsualServer` to offer it to everybody in the next version. Players still have to agree.

## Design armies and scenarios

**ARMY BUILDER** and **SCENARIOS** on the main window, or Edit and New in the New game screen, open the two designers. They read and
write the XML files in `Data`, and show at once what would keep a file from being played.

- **Army builder**: choose one of the 18 army books and a platoon, add units, then pick quality and options. Points count themselves, and CHECKS
  lists what the army breaks. Type any points limit at the
  top of the window; a new army starts at 1250, and an empty field means no limit. Order dice
  work the same way and start without a limit, so 5000 points and 40 dice are fine. Duplicate copies a unit or a whole platoon.
  The sample armies are 1250 points each.
  **Change it by hand** opens every man, weapon and rule of a unit, for something the book does not have.
  **EXPORT** makes a PDF laid out like the lists of Warlord's army builder, or a copy of the army file. *Export…* above either army on the main window
  does the same during a game. Such a PDF has the army file inside, so importing it gives exactly the same army.
  **IMPORT** reads a list printed as PDF by Warlord's army builder or Easy Army; Upload in the New game screen takes such PDFs too. Units, quality and
  options are looked up in the army books and checked against the points in the list, and a message names everything that did not fit. The reader was
  tried on real lists from both. Some of Warlord's PDFs hold pictures of the pages instead of text; Windows' own text recognition reads those on your computer.
- **Scenario builder**: choose the game type at the top, and the objectives and zones it needs are put on the table. Choose a kind of terrain, an objective or a deployment zone and draw it on the table. Drag pieces to move them and
  their amber grips to reshape them. MIRROR gives the other side the same piece. The **map** (grassland, farmland, desert, snow
  and more), deployment and scoring are set on the right while no piece is selected. Any game type can be scored in points value instead of victory points.

To use a ground picture of your own, put a .jpg or .png in `Data\Maps`. Its file name appears in the list of maps. 3:2 fits the usual table.

Changes to a file count from the next game or REMATCH.

## Simulate armies

**SIMULATE** lets the computer play two armies against each other, 1 to 200 times, and shows which is stronger and why. The games are shared
out over the battlefields you tick, each with its own game type or all with the one you choose, and the armies swap table edges after every game. When the wins are no more uneven than luck would make
them, it says the result is too close to call. The reasons come from what the games recorded: they have to show in game after game, and go with winning.

While the games run, the score builds up and one game after another can be watched on the table. WATCH THE BATTLES does the same afterwards.
The results come as charts; point at one to read its figures, or open "All the figures in tables" at the end.

**TOURNAMENT** lets several armies all play each other, 2 to 50 games for each pairing, and ranks them. Ten armies with ten games each are 450 games.
The result has the ranking with the range each score probably lies in, a table of each army against each other one, and a closer look at any pairing.

Save the analysis as a report for the browser, or as figures for a spreadsheet (one line per unit per game). The seed in the report repeats a run.
A Release build plays several times faster than Debug.

## Play another person

**PLAY A PERSON** finds an opponent through the Bolt Action API (`BoltAction.Api`). Both players enter the same server address.

- **Get a code** and send it to somebody, who enters it and presses **Join with this code**. A code works once, for a day.
- **I can play now** pairs you with whoever has waited longest, or makes you wait for the next one. Army points are shown, not matched.
- The one who offers the game chooses the battlefield and game type, the time for each decision (2 minutes to a day) and the rule settings. The other one plays from the far edge.
- When a player takes longer than that, the other one may claim the win. A game you closed stays under YOUR OPEN GAMES; its clock runs on.
- Your player ID is made the first time you use a server. It is kept with its secret key in `%APPDATA%\BoltActionGame\online.json`.

**Try it on one computer.** Start the API with `dotnet run --project BoltAction.Api` and leave it running. Start the game twice, the second time as somebody else:
`dotnet run --project BoltAction.App -- --player 2`. The server is `http://localhost:5080`.

**How it stays in step.** Both computers run the whole game from the same files; only decisions travel. The API draws new dice after every decision, so nobody
can know them beforehand. Every decision carries a fingerprint of the game, and a difference stops the game with a message. Both players need the
same version (this one is number 4): raise `Protocol.Version` in `BoltAction.Core\Online\Contracts.cs` whenever you change the rules engine, deploy the API again, and build the phone version again.

**Phones** use the same server. A whole game between two copies of the phone version was played through it. A phone against a Windows computer is meant to work, but has not been tried yet;
if the two ever calculate something differently, the game stops with that message.

### Put the API on Azure

It is made for **App Service**: one small web app, which keeps its files in the app's own storage, so no database is needed.

1. Sign in: `az login`
2. In `BoltAction.Api`: `.\deploy.ps1 -Name a-name-of-your-own` (add `-Location` for a region near you)
3. Both players enter `https://a-name-of-your-own.azurewebsites.net` as the server.

The free plan (F1) allows 60 minutes of processor time a day; a whole game took about 8 seconds of it on the computer this was written on. The app goes to sleep when nobody
plays, so the first call can be slow. `-Sku B1` costs roughly 13 US dollars a month (check Azure's price calculator) and has no daily limit. Run it as **one** instance: players and
matches are kept in memory and in files. `az group delete --name bolt-action` removes everything.

## Files

| Where | What |
|---|---|
| `Data\Armies`, `Data\Battlefields` | Your XML files; the format is in `Data\README.md`, with that of match files |
| `Data\Books` | The army books: 18 lists with units, options and points |
| `Data\Maps` | The ground pictures |
| `Data\Shop.xml`, `Data\Wiki.xml` | Which page of Warlord's store sells which unit, and which Wikipedia article is about it |
| `Data\RuleSettings.xml`, `RULES.md` | Rule values you can change, and what is simplified or left out |
| `BoltAction.Core` | Rules engine, XML loading and the computer opponent, without any user interface |
| `BoltAction.Api` | The web API that connects two players and adds up shared results, and `deploy.ps1` to put it on Azure |
| `BoltAction.App` | The WPF window. `Theming` holds ICOM's Helm theme, copied unchanged; `Film` makes the 3D film with Direct3D and Windows' own video encoder |
| `Installer` | The installer and uninstaller, and the script that builds them |
| `Mobile` | The game for Android phones and iPhones. It is not in the solution and is built by itself; see `Mobile\README.md` |
| `Wiki`, `publish-wiki.ps1` | The pages of the GitHub wiki, and the script that copies them there |
| `BoltAction.Tests` | Rule checks, and whole games of computer against computer. Run them with `dotnet test -c Release`: a Debug run takes minutes |

Every type in the source, and nearly every member that other classes use, has a documentation comment. Visual Studio shows it when you point at the name.

### Publish the wiki

1. Once: open the *Wiki* tab of the repository on GitHub, press *Create the first page* and then *Save page*. GitHub only makes the place for the pages then.
2. Run `.\publish-wiki.ps1`. It copies the pages from `Wiki`. Run it again after you change one.

The links between the pages lead to the wiki on GitHub, so they work once it is published.

The movement on the table and behind the windows stops when animation effects are switched off in the Windows settings (Accessibility, Visual effects).
