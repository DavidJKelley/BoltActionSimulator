# Armies and battlefields in XML

Put armies in `Armies` and battlefields in `Battlefields`, or use the upload buttons in the New game screen. A mistake is
reported with its line number. The army builder and the scenario builder in the game write these files for you. The quickest start is to copy a sample file. Distances are in inches.

The phone version reads the same files. It brings a copy of everything in this folder from the day it was built; send it newer armies and battlefields with Upload in its New game screen.

## Army

```xml
<Army name="My Germans" nation="Germany" rules="HitlersBuzzSaw, Blitzkrieg" pointsLimit="1250">
  <Platoon type="Rifle" name="Grenadier Platoon">
    <Unit id="gren1" name="Grenadiers" type="Infantry" quality="Veteran" points="152" rules="ToughFighters" startsIn="hanomag">
      <Model name="NCO" weapon="AssaultRifle" leader="true"/>
      <Model name="Gunner" weapon="LMG"/>
      <Model name="Loader" weapon="None"/>
      <Model name="Grenadier" weapon="Rifle" extra="Panzerfaust" count="2"/>
      <Model name="Grenadier" weapon="Rifle" count="3"/>
    </Unit>
    <Unit id="hanomag" name="Sd.Kfz 251/1" type="Vehicle" quality="Regular" points="84" damageValue="7" drive="HalfTracked"
          length="4.1" width="1.6" transport="12" rules="OpenTopped">
      <Weapon type="MMG" mount="Pintle"/>
    </Unit>
  </Platoon>
  <Weapons>
    <Weapon id="KwK40" basedOn="HeavyAntiTankGun" name="7.5cm KwK 40" he="2"/>
  </Weapons>
</Army>
```

**Unit**

| Attribute | Meaning |
|---|---|
| `type` | `Infantry`, `Artillery` (crew as Models, plus exactly one `<Weapon>`) or `Vehicle` |
| `quality` | `Inexperienced`, `Regular` or `Veteran` |
| `points` | The army builder fills this in from the army book. By hand, it is what you write |
| `entry`, `options`, `slot` | Written by the army builder: the unit's entry in the army book, what was chosen, and its place in the platoon |
| `spotter` | `true` gives a mortar or howitzer its spotter |
| `damageValue` | Vehicles: 6 soft-skin, 7 armoured car or carrier, 8 light, 9 medium, 10 heavy, 11 super-heavy tank |
| `drive` | Vehicles: `Tracked`, `HalfTracked` or `Wheeled` |
| `length`, `width` | Vehicles: size of the hull |
| `transport` | Vehicles: how many men it carries |
| `startsIn` | Infantry: the id of the transport it starts the game in |

Weapon teams (machine guns, mortars, snipers, bazookas) are Infantry with the weapon on the first Model.

**Vehicle weapon mounts**: `Turret` `Coaxial` `Pintle` `Hull` `Left` `Right` `Rear` `FrontLeft` `FrontRight` `RearLeft` `RearRight` `FrontRear`
`NotRear` `NotFront` `NotLeft` `NotRight`.

**Weapons**: `Ampulomet` `AntiTankRifle` `AssaultRifle` `AutomaticRifle` `Bazooka` `CavalryCarbine` `DemolitionCharge` `DogMine` `Flamethrower`
`GrenadeDischarger` `HMG` `HeavyAntiTankGun` `HeavyAutocannon` `HeavyHowitzer` `HeavyMortar` `HeavyMultipleLauncher` `LMG`
`Lewis` `LightAntiTankGun` `LightAutocannon` `LightHowitzer` `LightMortar` `LowVelocityAntiTankGun` `MMG` `MaceThrower` `MediumAntiTankGun`
`MediumHowitzer` `MediumMortar` `MultipleLauncher` `PIAT` `Panzerbuchse` `Panzerfaust` `Panzerschreck` `Petard` `Pistol`
`Puppchen` `Rifle` `RocketMortar` `SMG` `Shotgun` `SniperRifle` `SolothurnRifle` `SpigotMortar` `Sturmpistole` `SuperHeavyAntiTankGun`
`SuperHeavyAntiTankGunLightHe` `SuperHeavyHowitzer` `SuperHeavyMortar` `VBLauncher` `VehicleFlamethrower` `VickersK` `None`. Under `<Weapons>` you can define your own from one of these and change
`range`, `minRange`, `shots`, `pen` and `he` (template size, 0 to 4).

**Unit rules**: `PlatoonCommander` `CompanyCommander` `Commissar` `NotOneStepBack` `Medic` `Chaplain` `InspiringPresence` `ArtilleryObserver`
`AirObserver` `Spotter` `Transport` `CommandVehicle` `Engineers` `ToughFighters` `Stubborn` `Vengeance` `PanzerAce` `DogMines`
`Fanatics` `NeverYields` `Green` `PartyIndoctrination` `Shirkers` `ChainedDogs` `Fieldcraft` `Infiltrator` `BehindEnemyLines`
`StartsInAmbush` `EarlyRun` `TankHunters` `ToughTankHunters` `ImprovisedAntiTank` `IronDiscipline` `IndependentNco` `HoldsPositions`
`RerollMoves` `StrictDiscipline` `MilitaryPolice6` `MilitaryPolice12` `Motorised` `MixedQuality` `Unpredictable` `MiliziaVolontaria`
`BattleFlag` `Bugle` `Intelligence` `Sabotage` `Paranoia` `CommunicationsVehicle` `NoNationalRules` `Bicycles` `Cavalry`
`NoMountedAssault` `Lances` `Motorcycles` `StubbornMules` `BodyArmour` `SquadOfficer` `Suicide` `Kamikaze` `SuicideCharge` `Sniper`
`GunShield` `RotatingPlatform` `Immobile` `AntiTankShellLight` `AntiTankShellMedium` `AntiTankShellHeavy` `AntiTankShellSuperHeavy`
`AntiTankShellLowVelocity` `AlsoLightHowitzer` `ImprovedBallistics` `BigShell` `Littlejohn` `Stielgranate` `ImprovisedRole` `Outdated`
`PoorMaintenance` `NoOptics` `OpenTopped` `Recce` `Flak` `Fast` `Slow` `PitifullySlow` `SlowLoad` `TurnOnTheSpot` `Amphibious`
`StationaryFiringPlatform` `OneManTurret` `BusyTurret` `CrewCarriedMg` `PassengerMg` `OneFlamethrower` `NoFlameBonus` `GyroStabilisers`
`ReinforcedFrontArmour` `ReinforcedRearArmour` `ArmouredAllRound` `NoTopBonus` `Schurzen` `FrontalPlating` `OpenToPins` `WeakSides`
`Vulnerable` `EasilyCatchesFire` `HastilyRepaired` `FactoryCrew` `Unreliable` `JustACart` `ArmouredBoat` `Breakdowns`
`RemoteControlled` `FerreaMole` `Waterborne` `Skis` `LzSignals` `DualMode` `HeavyCharge` `Culin` `NoCommandUpgrade` `Dozer`

**Army rules**: `HitlersBuzzSaw` `Blitzkrieg` `InitiativeTraining` `FireAndManeuver` `AirSuperiority` `ModernCommunications` `GreatPatrioticWar`
`ForTheMotherland` `LackOfRadios` `MassedBatteries` `FlyingTank` `DeathBeforeDishonour` `BanzaiCharge` `FixBayonets` `ArtillerySupport`
`ComeOnLads` `AlzoZero` `MixedQualityArmy` `DefensiveStrategy` `ConflictingLoyalties` `GermanMachineGuns` `Vendetta`
`InterAlliedSupport` `BatailleConduite` `Colmater` `LeFeuTue` `VichyLoyalty` `FreeFrench` `NeverGiveUp` `AggressivePatrolling`
`AmbushDrills` `Dogged` `HighlyMotivated` `Pangas` `SuperiorEndurance` `SharedKnowledge` `Steadfast` `TurnTheFlank` `RovingPatrols`
`TrainedHuntsmen` `Sisu` `Motti` `BattlefieldKnowledge` `NoHopeOfRetreat`

The army builder explains each rule next to its tick box.

`book` and `force` on `<Army>` name the army book, and let the builder check the list against it.

A list that breaks the platoon rules or its limits still plays, with a warning.

## Battlefield

```xml
<Battlefield name="Crossroads" width="72" height="48" map="Farmland">
  <Description>What the player should know.</Description>
  <Deployment zones="LongEdges" depth="12"/>
  <Scenario victory="KeyPositions" deployment="PreparedPositions" turns="6"/>
  <Terrain>
    <Woods name="Copse" x="14" y="24" radius="4"/>
    <Building name="Inn" x="27" y="15" width="6" height="6" rotation="10"/>
    <Rough points="54,28 60,27 66,31 64,36" cover="None"/>
  </Terrain>
  <Objectives>
    <Objective name="Crossroads" x="36" y="24"/>
  </Objectives>
</Battlefield>
```

`x` runs left to right and `y` top to bottom. Your side is at the bottom.

`map` is the ground picture: `Grassland` `Farmland` `Desert` `Snow` `Steppe` `Jungle` `Mud` `Autumn` `City`, or the file name of a .jpg or .png you
put in `Maps` (in the Windows game; a phone only has the pictures it was built with). It changes the looks only. Without a picture of that name the table is plain.

**Shapes**: a rectangle (`x`, `y` of its top left corner, `width`, `height`, optional `rotation` in degrees), a circle (`x`, `y` of
its centre, `radius`) or any outline (`points`).

| Terrain | Cover | Sight | Movement |
|---|---|---|---|
| `Woods` | Soft | Dense | Rough |
| `Rough` | Soft | Open | Rough |
| `Ruin` | Hard | Dense | Rough |
| `Building` | Hard | Blocks | Building (infantry can occupy it) |
| `Hedge` | Soft | Open | Obstacle |
| `Wall` | Hard | Open | Obstacle |
| `AntiTankObstacle` | Hard | Open | Obstacle, stops tanks |
| `Road` | None | Open | Road (doubles wheeled and half-tracked moves) |
| `Water` | None | Open | Impassable |
| `Hill` | None | Blocks | Impassable |

Override any of these with `cover="None|Soft|Hard"`, `sight="Open|Dense|Blocks"`, `ground="Open|Rough|Obstacle|Building|Impassable|Road"`
and `antiTank="true"`. Dense terrain can be seen into and out of, but not through.

**Deployment zones**: `LongEdges` (with `depth`), `Quarters`, `Centre` (the defender in the middle), or `Custom` with `<Zone side="player" .../>` and `<Zone side="computer" .../>`
shapes that touch a table edge.

**Scenario**

| Attribute | Values |
|---|---|
| `victory` | `SeekAndDestroy`, `KillPoints`, `KeyPositions`, `Breakthrough`, `TopSecret` (one objective), `Demolition` (one objective with `owner="player"`, one with `owner="computer"`), `HoldUntilRelieved` (one objective), `GrandTactical`, `Envelopment`, `Manhunt`, `PointDefence`, `LandGrab`, `Surrounded` |
| `attacker` | `player` or `computer`, in scenarios with an attacker |
| `bombardment` | `true` starts with a preparatory bombardment |
| `deployment` | `PreparedPositions` (set up on the table), `MeetingEngagement` (march on in turn 1), `FogOfWar` (at least half in reserve) |
| `turns`, `extraTurnOn` | Length, and the D6 score for one more turn (7 for never) |
| `winMargin` | Points needed over the opponent to win |
| `scoring` | `victoryPoints`, or `attrition`: units score what they cost, objectives share out the size of the game, and each point of `winMargin` is a tenth of it. |
| `pointsPerUnitDestroyed`, `pointsPerObjective`, `pointsPerUnitInEnemyZone`, `pointsPerUnitExited` | Scoring; each victory type has its own defaults |
| `demolitionOn` | D6 score to blow up an objective |
| `randomObjectives` | `true` scatters D3+4 objectives for Key Positions |

**Objectives** can have an `owner` (`player` or `computer`) and a `kind`: `Position`, `Documents`, `Base` or `Strategic`.

## Army books

`Books` holds one file per army list, with every unit, its price by quality, its men and weapons, and its options. The army builder reads
them at every start. Correct a price or add a unit there; the existing entries show how.

## Shop.xml

Links the units of the army books to their pages in Warlord Games' store. `entry` is the book and the unit's id, `product` is the last part of the page's
address, and `title` is the name shown. The addresses were read from the store's product list in December 2026; if a page is gone, change its line or take it out.

## Wiki.xml

Links the units of the army books to the Wikipedia article on the real thing. `entry` is the book and the unit's id, `article` is the title of the article, and
`section` a heading in it, where only a part is about the unit. The articles were checked in December 2026.

## RuleSettings.xml

Rule values you can change without a rebuild. The defaults are those of the rulebook. For a phone, a change counts from the next build of its app.
