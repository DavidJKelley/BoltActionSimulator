namespace BoltAction.Core;

/// <summary>A special rule: a short description in our own words, and whether the engine applies it.</summary>
public sealed record RuleInfo(string Id, string Name, string Text, bool Applied, bool Army);

/// <summary>Every special rule that the army books use. Rules that are not applied are reported when an army is loaded.</summary>
public static class RuleText
{
    private static readonly Dictionary<string, RuleInfo> ById = Build();
    /// <summary>Every rule the game knows of.</summary>
    public static IEnumerable<RuleInfo> All => ById.Values;
    /// <summary>What is known about a rule; null for an unknown one.</summary>
    public static RuleInfo? Find(string id) => ById.GetValueOrDefault(id.Trim());
    /// <summary>A rule's name for people, or its id when it is unknown.</summary>
    public static string NameOf(string id) => Find(id)?.Name ?? id;

    /// <summary>Reads the tables below.</summary>
    private static Dictionary<string, RuleInfo> Build()
    {
        var all = new Dictionary<string, RuleInfo>(StringComparer.OrdinalIgnoreCase);
        void Read(string text, bool applied, bool army)
        {
            foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var p = line.Split('|', 3);
                all.Add(p[0], new(p[0], p[1], p[2], applied, army));
            }
        }
        Read(UnitRules, true, false);
        Read(NotApplied, false, false);
        Read(ArmyRules, true, true);
        return all;
    }

    /// <summary>Rules of units that the engine applies: id, name and effect.</summary>
    private const string UnitRules = """
        PlatoonCommander|Platoon commander|+2 morale within 6", and two extra orders.
        CompanyCommander|Company commander|+4 morale within 12", and four extra orders.
        Commissar|Commissar|A political officer; gives no morale bonus of his own.
        NotOneStepBack|Not one step back|Infantry of three men or more within 6" re-rolls a failed order test, at the cost of one man.
        Medic|Medic|Ignores small-arms casualties within 6" on a 6. Worth no victory points.
        Chaplain|Chaplain|Takes a pin off a friend within 6" on a 4+ when ordered. Worth no victory points.
        InspiringPresence|Inspiring presence|When it gets an order, it can take a pin off a friend within 6" on a 4+.
        ArtilleryObserver|Artillery observer|Spots for indirect fire. Once per game a Fire order calls in a barrage or a smoke screen.
        AirObserver|Air observer|Spots for indirect fire. Once per game a Fire order calls in an air strike.
        Spotter|Spotter|Lets indirect fire reach targets only he can see. Always Down; no order die.
        Transport|Transport|Must not be left empty near the enemy; without passengers it fires only one weapon.
        CommandVehicle|Command vehicle|+1 morale for vehicles within 12", and one extra order.
        Engineers|Engineers|A building gives no advantage against their assault.
        ToughFighters|Tough fighters|Re-roll failed damage rolls in close quarters.
        Stubborn|Stubborn|Ignores pins in morale checks.
        Vengeance|Vengeance|Fanatics if the enemy has Waffen-SS units.
        PanzerAce|Panzer ace|Main gun: +1 Pen against vehicles and +1 on their damage results.
        DogMines|Dog mines|Each handler can send a dog at a stationary vehicle within 18".
        Fanatics|Fanatics|Ignores pins in morale checks, is never routed and fights on after losing an assault, with two men or more.
        NeverYields|Never yields|Stays fanatic when only one man is left.
        Green|Green|Tests at its first casualty: it may panic, or become Regular.
        PartyIndoctrination|Party indoctrination|When it becomes Regular it may also become fanatic, on a 5+.
        Shirkers|Shirkers|Pins count double, and every order needs a test.
        ChainedDogs|Chained dogs|Shirkers within 6" do not count as shirkers.
        Fieldcraft|Fieldcraft|Rough ground is open ground.
        Infiltrator|Infiltrator|Sets up anywhere more than 12" from the enemy; +1 to cover saves unless it moves.
        BehindEnemyLines|Behind enemy lines|No -1 when it arrives on an outflanking move.
        StartsInAmbush|Ambush tactics|May start the game on Ambush.
        EarlyRun|Leads the way|Makes a free Run move after set-up.
        TankHunters|Tank hunters|No fear of tanks, and full damage when it assaults armour.
        ToughTankHunters|Tough tank hunters|Two attacks per man against vehicles.
        ImprovisedAntiTank|Improvised tank hunters|Re-rolls misses against vehicles, but only does superficial damage to closed armour.
        IronDiscipline|Iron discipline|A passed order test removes two pins.
        IndependentNco|Independent NCO|A fallen leader is replaced on a 3+.
        HoldsPositions|Holds its position|Fanatic in the first round of close quarters in a defensive position.
        RerollMoves|Di corsa|Re-rolls failed Advance and Run order tests.
        StrictDiscipline|Strict discipline|Friends within 6" re-roll failed order tests.
        MilitaryPolice6|Military police|Friends within 6" re-roll failed Rally tests.
        MilitaryPolice12|Military police|Friends within 12" re-roll failed Rally tests.
        Motorised|Motorised|Re-rolls failed tests to board or leave a transport, and takes D3 hits instead of D6 when it is destroyed.
        MixedQuality|Mixed quality|If Inexperienced, a failed order test may end in Down with D3 pins, Down, or a run at the enemy.
        Unpredictable|Unpredictable|A failed order test may end in Down with D3 pins, Down, or a run at the enemy.
        MiliziaVolontaria|Milizia volontaria|When first fired at it may turn out shirkers (1-2) or fanatics (5-6).
        BattleFlag|Battle flag|+1 morale for friends within 12".
        Bugle|Bugle|Inexperienced enemies within 36" have -1 morale.
        Intelligence|Intelligence|Once per game, on a 4+ at the start of a turn, this side gets the first order.
        Sabotage|Sabotage|Enemy reserves arrive with a further -1.
        Paranoia|Paranoia|Enemy FUBAR rolls are 2 lower.
        CommunicationsVehicle|Communications vehicle|Friendly vehicles arrive from reserve without the -1.
        NoNationalRules|No national rules|The army's special rules do not apply to this unit.
        Bicycles|Bicycles|Double Run move along roads, until it does anything else or takes a pin.
        Cavalry|Cavalry|Mounted: 9" and 18", tough fighters, escapes when fired at, worse cover. It can dismount.
        NoMountedAssault|No mounted charge|Cannot assault while mounted, but arrives from reserve without the -1.
        Lances|Lances|One extra attack per mounted man; no carbines on horseback.
        Motorcycles|Motorcycles|Mounted: 12" and 24", fires only on a Fire order, escapes when fired at. It can dismount.
        StubbornMules|Stubborn mules|A double on an order test means Down and a pin.
        BodyArmour|Body armour|-1 on damage rolls from small arms, HE and close quarters; Run moves are 6".
        SquadOfficer|Squad officer|An officer leads this squad.
        Suicide|Expendable|Worth no victory points.
        Kamikaze|Suicide attack|Blows itself up on contact in an assault.
        SuicideCharge|Shrapnel charge|The suicide attack hits men and soft-skins, not armour.
        Sniper|Sniper|Carries a scoped rifle: +1 to hit, no cover saves, and he can pick the leader.
        GunShield|Gun shield|Soft cover from small arms to the front.
        RotatingPlatform|Rotating platform|The gun fires all round.
        Immobile|Immobile|Cannot move at all once deployed.
        AntiTankShellLight|Anti-tank shell (light)|The howitzer can fire at vehicles as a light anti-tank gun.
        AntiTankShellMedium|Anti-tank shell (medium)|The howitzer can fire at vehicles as a medium anti-tank gun.
        AntiTankShellHeavy|Anti-tank shell (heavy)|The howitzer can fire at vehicles as a heavy anti-tank gun.
        AntiTankShellSuperHeavy|Anti-tank shell (super-heavy)|The howitzer can fire at vehicles as a super-heavy anti-tank gun.
        AntiTankShellLowVelocity|Anti-tank shell (low velocity)|The howitzer can fire at vehicles with Pen +3.
        AlsoLightHowitzer|Versatile gun|Fires at men as a light howitzer.
        ImprovedBallistics|Improved ballistics|+1 Pen up to half range.
        BigShell|Big shell|The howitzer has Pen +5.
        Littlejohn|Littlejohn adaptor|Anti-tank Pen +5 but no HE; it wears out on a 1.
        Stielgranate|Stielgranate|Pen +6 as a shaped charge, up to half range.
        ImprovisedRole|Improvised role|Takes a pin each time it fires at a ground target.
        Outdated|Severely outdated|Fires only every other turn.
        PoorMaintenance|Poor maintenance|The flamethrower runs out of fuel on 1 to 3.
        NoOptics|No optics|-1 to hit with the main gun.
        OpenTopped|Open-topped|Pinned by small arms, and easier to destroy from above and at close quarters.
        Recce|Recce|Reverses at full speed, and drives off when fired at.
        Flak|Flak|Fires at aircraft that attack.
        Fast|Fast|Moves 12" and 24" on tracks.
        Slow|Slow|Moves 6" and 12".
        PitifullySlow|Pitifully slow|A Run move is no longer than an Advance.
        SlowLoad|Slow load|Cannot get its side's first order of the turn.
        TurnOnTheSpot|Turn on the spot|Can turn right round on a Run move.
        Amphibious|Amphibious|Crosses water on an Advance order.
        StationaryFiringPlatform|Stationary firing platform|Heavy weapons fire only on a Fire order.
        OneManTurret|One-man turret|Always tests to Advance, and fires only one turret weapon.
        BusyTurret|Busy turret|Fires the gun or the launcher, not both.
        CrewCarriedMg|Crew-carried machine guns|Fires the main gun or the machine guns, not both.
        PassengerMg|Passenger machine gun|The machine gun needs passengers to fire it.
        OneFlamethrower|One flamethrower at a time|Only one of its flamethrowers fires each turn.
        NoFlameBonus|Fuel trailer|The usual +1 on damage results against flamethrower vehicles does not apply.
        GyroStabilisers|Gyro-stabilisers|If Veteran, the gun has no penalty for firing on the move.
        ReinforcedFrontArmour|Reinforced front armour|Damage value +1 against shots at its front.
        ReinforcedRearArmour|Reinforced rear armour|Shots at the rear get +1 Pen instead of +2.
        ArmouredAllRound|Armoured all round|No Pen bonus against its sides, rear or top.
        NoTopBonus|Mobile fortress|No Pen bonus from the side or top, and +1 from the rear.
        Schurzen|Schurzen|Hits from shaped charges, small anti-tank weapons and point-blank fire at its sides lose the bonus for side armour.
        FrontalPlating|Frontal plating|Small arms cannot destroy it from the front.
        OpenToPins|Thin armour|Small arms can pin it.
        WeakSides|Weak sides|Shots at its sides get +2 Pen.
        Vulnerable|Vulnerable|Shots at its sides and rear get a further +1 Pen.
        EasilyCatchesFire|Easily catches fire|Takes D3 pins instead of 1 when it burns.
        HastilyRepaired|Hastily repaired|Superficial damage becomes full damage.
        FactoryCrew|Factory worker crew|Every order needs a test.
        Unreliable|Unreliable|An attack that pins it causes one more pin.
        JustACart|Just a cart|An attack that pins it causes one more pin.
        ArmouredBoat|Armoured gun boat|Its first damage result counts as a 1.
        Breakdowns|Breakdowns|May break down after a move.
        RemoteControlled|Remote-controlled|The radio link may fail when it gets an order.
        FerreaMole|Ferrea mole|Re-rolls failed Advance and Run order tests.
        """;

    /// <summary>Rules of units that the engine knows by name only.</summary>
    private const string NotApplied = """
        Waterborne|Waterborne|Moves only on water; give it a table with open ground to use it here.
        Skis|Skis|Ignores the effects of snow; the winter rules are not simulated.
        LzSignals|Landing zone signals|Helps units that land by air; air landings are not simulated.
        DualMode|Dual mode|Tracked or wheeled each turn; here it always moves as listed.
        HeavyCharge|Heavy charge|A demolition charge laid by the vehicle; not simulated.
        Culin|Culin cutter|Lets the tank through bocage; not simulated.
        NoCommandUpgrade|No command upgrade|It cannot be a platoon's command vehicle.
        Dozer|Bulldozer|Clears obstacles; not simulated.
        """;

    /// <summary>Rules of whole armies that the engine applies.</summary>
    private const string ArmyRules = """
        HitlersBuzzSaw|Hitler's buzz saw|Germany: one more shot for light and medium machine guns.
        Blitzkrieg|Blitzkrieg|Germany: Regular and Veteran officers give one more order.
        InitiativeTraining|Initiative training|Germany: Regular and Veteran units have no -1 for a lost leader.
        FireAndManeuver|Fire and manoeuvre|USA: one extra shot for every three rifles.
        AirSuperiority|Air superiority|USA: an air observer can call two strikes.
        ModernCommunications|Modern communications|USA: units arrive from reserve without the -1.
        GreatPatrioticWar|Great patriotic war|USSR: infantry and artillery re-take a failed morale check.
        ForTheMotherland|For the Motherland|Inexperienced units near the enemy may shake off a pin before an order test, on a 4+.
        LackOfRadios|Lack of radios|A command vehicle reaches only 6".
        MassedBatteries|Massed batteries|USSR: two dice for a barrage, using the higher.
        FlyingTank|Flying tank|USSR: air strikes are ground-attack aircraft on a 4+, and need five hits to drive off.
        DeathBeforeDishonour|Death before dishonour|Japan: infantry and artillery are fanatics, and never break before a tank.
        BanzaiCharge|Banzai charge|Japan: a failed order test to assault an enemy in reach is taken again.
        FixBayonets|Fix bayonets|Great Britain: one extra attack for every three men in close quarters.
        ArtillerySupport|Artillery support|Great Britain: two dice for a barrage, using the higher.
        ComeOnLads|Come on, lads|Great Britain: officers give +1 more morale, but have worse cover saves.
        AlzoZero|Alzo zero|Italy: artillery re-takes a failed morale check.
        MixedQualityArmy|Mixed quality army|Italy: Inexperienced infantry is Green.
        DefensiveStrategy|Defensive strategy|Italy: enemies already on the table cannot Run on turn 1, and Regular and Veteran units may start on Ambush.
        ConflictingLoyalties|Conflicting loyalties|RSI: each Inexperienced infantry unit turns out shirkers or fanatics when first fired at.
        GermanMachineGuns|German machine guns|One more shot for light and medium machine guns.
        Vendetta|Vendetta|Units near the enemy may shake off a pin before an order test, on a 4+.
        InterAlliedSupport|Inter-allied support|A barrage roll may be taken again.
        BatailleConduite|Bataille conduite|France: a unit that took a cover save ignores pins in the morale check that follows.
        Colmater|Colmater|France: one unit of each platoon gets +1 to arrive from reserve.
        LeFeuTue|Le feu tue|An artillery observer can call two barrages.
        VichyLoyalty|Loyalty|Vichy France: a die before each morale check: -1, Stubborn, or an automatic pass.
        FreeFrench|Free French|Infantry and artillery are Stubborn, and arrive from reserve without the -1.
        NeverGiveUp|Never give up|Australia: infantry and artillery are fanatics when assaulted.
        AggressivePatrolling|Aggressive patrolling|Infantry arrives on an outflanking move without the -1.
        AmbushDrills|Ambush drills|Units set up on the table may start on Ambush.
        Dogged|Dogged|Canada: units down to three men or fewer are Stubborn, or fanatics if they already were.
        HighlyMotivated|Highly motivated|Canada: -1 on the dice of order tests within 12" of an enemy.
        Pangas|Pangas|East Africa: infantry are tough fighters, except headquarters.
        SuperiorEndurance|Superior endurance|India: infantry and artillery re-take a failed morale check.
        SharedKnowledge|Shared knowledge|India: Inexperienced infantry is Green and may re-roll that test.
        Steadfast|Steadfast|New Zealand: several pins from one attack are one fewer.
        TurnTheFlank|Turn the flank|South Africa: vehicles get +1 to arrive from reserve.
        RovingPatrols|Roving patrols|Enemies cannot outflank or use infiltrator deployment.
        TrainedHuntsmen|Trained huntsmen|Finland: +1 to hit for rifles fired from Ambush; infantry on Ambush re-takes a failed morale check.
        Sisu|Sisu|Finland: a unit down to half strength fights as if one quality better.
        Motti|Motti|Finland: no -1 when arriving on an outflanking move.
        BattlefieldKnowledge|Battlefield knowledge|Units set up on the table may start on Ambush; infantry has Fieldcraft on turn 1; no -1 for outflanking.
        NoHopeOfRetreat|No hope of retreat|Poland: units re-take a failed morale check.
        """;
}
