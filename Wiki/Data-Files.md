# Data files

The game reads everything it needs from `Data`. `Data/README.md` has the complete list of attributes, weapons and rules. This page explains how the files fit together.

| Folder or file | Content | Read by |
|---|---|---|
| `Armies/*.xml` | One army each | `ArmyFile` |
| `Battlefields/*.xml` | One table with its scenario each | `Battlefield` |
| `Books/*.xml` | One army book each | `Book` |
| `Maps/*.jpg`, `*.png` | Ground pictures | `MapPainter` |
| `RuleSettings.xml` | Rule values | `RuleSettings` |
| `Shop.xml`, `Wiki.xml` | Links for units | `Shop`, `Wiki` |

The game also writes and reads [match files](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Save-and-Trade-a-Match): a whole game in one XML file. `MatchFile` does both, and the parts are described in `Data/README.md`.

A mistake is reported as an `XmlMistakeException` with the element, and shown with the file's name and line.

## An army

```xml
<Army name="Example" nation="Norway" book="norway" force="Norwegian" rules="BattlefieldKnowledge" pointsLimit="1250">
  <Platoon type="Rifle" name="First platoon">
    <Unit id="s1" name="Section" type="Infantry" quality="Regular" points="50">
      <Model name="NCO" weapon="Rifle" leader="true"/>
      <Model name="Man" weapon="Rifle" count="4"/>
    </Unit>
  </Platoon>
</Army>
```

An army file is complete in itself: men, weapons, rules and points are written out. The game does not need the book to play it. `entry` and `options` on a unit only tell the builder where it came from.

## A battlefield

```xml
<Battlefield name="Example" width="72" height="48" map="Farmland">
  <Deployment zones="LongEdges" depth="12"/>
  <Scenario victory="KeyPositions" deployment="PreparedPositions" turns="6"/>
  <Terrain>
    <Woods name="Copse" x="14" y="24" radius="4"/>
    <Building name="Inn" x="27" y="15" width="6" height="6" rotation="10"/>
  </Terrain>
  <Objectives>
    <Objective name="Inn yard" x="36" y="24"/>
  </Objectives>
</Battlefield>
```

A shape is a rectangle (`x`, `y`, `width`, `height`, `rotation`), a circle (`x`, `y`, `radius`) or an outline (`points`). Your side is at the bottom.

## An army book

```xml
<Book nation="example" title="Example">
  <Force name="Example list" rules="Dogged"/>
  <Entry id="section" name="Section" slot="Squad" type="Infantry" inexperienced="10" regular="20" veteran="30">
    <Model name="NCO" weapon="Rifle" leader="true"/>
    <Model name="Man" weapon="Rifle" count="4"/>
    <Option id="extra" text="Extra men" inexperienced="1" regular="2" veteran="3" max="5"><Men weapon="Rifle"/></Option>
    <Option id="lmg" text="Light machine gun and loader" cost="4"><Swap who="men" to="LMG" loader="true"/></Option>
  </Entry>
</Book>
```

The prices here are made up. `slot` is the unit's place in a [platoon](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Build-an-Army). An option has a price for all qualities (`cost`) or one for each, and can count `per="model"`. Inside it are its effects, which `BookEntry.Build` carries out in order:

| Effect | What it does |
|---|---|
| `<Men>` | Adds men |
| `<Swap>` | Gives men another weapon instead of theirs |
| `<Give>` | Gives men something in addition |
| `<Tough>` | Makes men tough fighters |
| `<Rule>` | Adds or removes a special rule |
| `<Add>`, `<Remove>` | Adds or removes a weapon |
| `<Set>` | Changes a value of the unit |
| `<Spotter>` | Adds a spotter |

`BooksTests` reads every book and builds its units.
