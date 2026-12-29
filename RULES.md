# Rules: what is in, what is simplified and what is left out

The engine follows the third edition rulebook you supplied, with its errata and FAQ applied. The army lists come from the third edition
army books, with their errata. Values marked **(setting)** are in `Data\RuleSettings.xml` and can be changed without a rebuild.

The phone version plays by the same rules. It takes the values of `RuleSettings.xml` from the day it was built, and they cannot be changed on the phone.

## 1. In the game

- The order bag, the six orders, order tests, FUBAR, pins, rallying, officers and their extra orders
- Movement, terrain, buildings, transports, tows, cavalry, motorcycles and bicycles, reserves and outflanking
- Shooting: to hit, cover saves, Down, damage, exceptional damage, target reactions, ambush, and all weapons of the weapons chart
- Indirect fire: it starts at 6, gets one better each turn, and is zeroed in after a hit. An observer directs one unit a turn
- HE, flamethrowers, multiple launchers, one-shot weapons, vehicle arcs and damage tables
- Assaults on infantry, guns, buildings and vehicles, and tank assaults
- Artillery observers (barrage and smoke barrage), air observers, flak, preparatory bombardment
- The rulebook's twelve scenarios, one sample battlefield for each, victory by attrition, and the tie-breaker for draws
- The eight kinds of platoon, with their minimum and maximum units, transport limits, and points and order dice limits
- National rules and unit special rules. `Data\README.md` lists the names; the army builder explains each one

## 2. Simplified

| Rule | In the game |
|---|---|
| Men on the table | A unit stands on a loose grid with 1" gaps and moves as one body |
| HE templates | Placed for the best result that touches no friends |
| A vehicle's move | One straight leg, with pivots before and after it |
| Regrouping after an assault | The winner takes the ground, instead of moving up to D6" |
| Buildings | Hold one unit, have no floors, and do not limit how many men fire out |
| Casualties | Taken automatically: riflemen first, special weapons and leaders last (snipers pick) |
| Weapons that cannot fire together | The game picks the better one, for example gun or coaxial machine gun |
| Barrages | Aimed again automatically when the first point is no longer worth it |
| Reserves from any edge | Not kept away from the edge the enemy came from last |
| Crossing water | Amphibious units cross at a fixed, slower speed |
| Maps | The ground picture is only for looks. Snow, mud and sand do not change movement |

## 3. Left out

- The optional rules chapter, including winter rules, minefields and hidden deployment
- Smoke shells fired by guns and mortars (smoke barrages are in)
- Manning an abandoned gun, or moving crew from one gun to another. A gun without crew is destroyed
- These special rules load and count for points, but do nothing: waterborne craft, skis, landing zone signals, dual-mode running gear,
  heavy charges, Culin cutters and bulldozers. The army builder says so where they appear
- The Desert War file is a list of what that book holds, without rules, so nothing was taken from it

## 4. Army lists

18 lists with 1,234 units, read from your files into `Data\Books`. If a price or option is wrong there, correct it in that file:
the army builder, the checks and new units use it at once. Units already in an army keep the points they were saved with, and the
builder reports the difference.

The computer plays every unit, on one of three levels. On Hard it plays for the victory points of the game type, but it does not plan combined moves far
ahead, and it leaves transports as they are. Judge a list by many
games in SIMULATE, not by one.
