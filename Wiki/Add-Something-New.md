# Add something new

## A unit or an option

Add an `<Entry>` or `<Option>` to the nation's file in `Data/Books`. No program code is needed. See [Data files](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Data-Files).

## A weapon

- For one army only: put a `<Weapon>` under `<Weapons>` in the army file, based on an existing one.
- For everybody: add it to `WeaponChart` in `BoltAction.Core/Weapons.cs`, and to the list in `Data/README.md`.

## A special rule

1. Add its name to `Rules` in `Units.cs`.
2. Add a line to `RuleText.cs`: name, title and a description in your own words.
3. Ask for it in the engine where it makes a difference, with `unit.Has(Rules.X)` or `ArmyRule(unit, Rules.X)`.
4. If it changes an attack, make sure the forecast knows it too. Otherwise the player and the computer see wrong chances.
5. Write a test in `RulesTests`.
6. Raise `Protocol.Version`, and add the rule to `Data/README.md`.

## A rule value that can be changed

Add a property to `RuleSettings` and an element of the same name, with a comment, to `Data/RuleSettings.xml`. The reader finds it by its name.

## A game type

1. Add it to `VictoryCondition` in `Battlefield.cs`.
2. Give it a name and a goal in `GameTypes`, and say which objectives and zones it needs in `GameTypes.Set`.
3. Score it in `Game.Scoring.cs`.
4. Tell the computer player what it is about, in `ComputerPlayer.Aims.cs`.
5. Add what a file needs to `Battlefield.Check`, and a test to `GameTypeTests`.

## A question for the player

Every new method in `IPlayer` needs an answer in `ComputerPlayer`, `HumanPlayer` and `OnlinePlayer`. If a list of answers is enough, add a value to `Question` and use `Choose` instead.

## A window

1. Write it in `BoltAction.App`.
2. If the phone should have it, add its file to `Mobile/Game/Game.csproj` and its layout to `Mobile/Game/Layouts`.
3. Add a help page to both `Help.txt` files.

## A sound

Add a value to `Effect`, make the sound in `SoundBank.Make`, and choose it in `BattleSounds`.
