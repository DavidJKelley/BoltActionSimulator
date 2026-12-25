using System.Xml.Linq;
using BoltAction.Core;

namespace BoltAction.Tests;

/// <summary>Dice that come up as told, then fours.</summary>
internal sealed class LoadedDice(params int[] rolls) : Dice(1)
{
    private readonly Queue<int> _rolls = new(rolls);
    public int Rolled { get; private set; }
    public override int D6() { Rolled++; return _rolls.TryDequeue(out var r) ? r : 4; }
    public override int Pick(int count) => 0;
}

/// <summary>Single rules, checked against the numbers on the published playsheet and damage tables.</summary>
public class RulesTests
{
    private const string Men = """<Model weapon="Rifle" count="10"/>""";

    private static Unit Infantry(string name, string quality = "Regular", string models = Men, string rules = "") =>
        One($"""<Unit id="{name}" name="{name}" type="Infantry" quality="{quality}" points="100" rules="{rules}">{models}</Unit>""");

    private static Unit Tank(string name, int dv = 9, string weapons = """<Weapon type="MediumAntiTankGun"/>""", string rules = "", string drive = "Tracked") =>
        One($"""<Unit id="{name}" name="{name}" type="Vehicle" quality="Regular" points="200" damageValue="{dv}" drive="{drive}" rules="{rules}">{weapons}</Unit>""");

    private static Unit One(string xml) => ArmyFile.Read(XElement.Parse($"""<Army name="A"><Platoon type="Rifle">{xml}</Platoon></Army>""")).Units[0];

    /// <summary>A bare table with units already on it; the last of each pair is where it stands and which way it looks.</summary>
    private static Game Table(Dice dice, string terrain, string armyRules, params (Unit Unit, int Side, double X, double Y, double Facing)[] units)
    {
        var field = Battlefield.Read(XElement.Parse($"""
            <Battlefield name="Test"><Scenario victory="SeekAndDestroy"/><Terrain>{terrain}</Terrain></Battlefield>
            """));
        Army Side(int s) => new() { Name = "Side " + s, Units = units.Where(u => u.Side == s).Select(u => u.Unit).ToList(), ArmyRules = s == 0 ? [.. armyRules.Split(',')] : [] };
        var game = new Game(field, Side(0), Side(1), new ComputerPlayer(1), new Steady(), new RuleSettings(), dice);
        foreach (var u in units) game.Put(u.Unit, new Vec2(u.X, u.Y), u.Facing);
        return game;
    }

    /// <summary>Never reacts, so a test controls every die.</summary>
    private sealed class Steady : IPlayer
    {
        private readonly ComputerPlayer _c = new(2);
        public Task<IReadOnlyCollection<Unit>> ChooseReserves(Game g, int s, int a, int b) => _c.ChooseReserves(g, s, a, b);
        public Task<Placement> Deploy(Game g, Unit u) => _c.Deploy(g, u);
        public Task<(Unit Unit, Order Order)?> ChooseOrder(Game g, int s, IReadOnlyList<Unit> u, bool o) => _c.ChooseOrder(g, s, u, o);
        public Task<MoveChoice?> ChooseMove(Game g, Unit u, MoveOptions o) => _c.ChooseMove(g, u, o);
        public Task<Unit?> ChooseTarget(Game g, Unit u, IReadOnlyList<TargetOption> t) => _c.ChooseTarget(g, u, t);
        public Task<bool> ReactToFire(Game g, Unit u, Unit s) => Task.FromResult(false);
        public Task<bool> OpportunityFire(Game g, Unit u, Unit e) => Task.FromResult(false);
        public Task<bool> KeepOrder(Game g, Unit u) => Task.FromResult(false);
        public Task<int> Choose(Game g, Unit u, Question q, IReadOnlyList<string> o) => Task.FromResult(0);
        public Task<Vec2> ChoosePoint(Game g, Unit u, bool smoke) => _c.ChoosePoint(g, u, smoke);
    }

    private const double Up = -Math.PI / 2, Downwards = Math.PI / 2;

    [Theory]
    [InlineData("Regular", 0, false, 20, 5.0)]        // 4+
    [InlineData("Regular", 0, true, 20, 3.333)]       // moving: 5+
    [InlineData("Regular", 1, false, 20, 3.333)]      // pinned: 5+
    [InlineData("Inexperienced", 1, true, 20, 0.278)] // 7+: a six, then another six
    [InlineData("Regular", 0, false, 5, 8.333)]       // point blank: 2+
    public void Hit_scores_follow_the_playsheet(string quality, int pins, bool moved, double distance, double expected)
    {
        var one = Infantry("One", quality, """<Model weapon="Rifle"/>""");
        one.Pins = pins;
        var b = Infantry("B", models: """<Model weapon="Rifle"/>""");
        var game = Table(new Dice(1), "", "", (one, 0, 36, 40, Up), (b, 1, 36, 40 - distance, Downwards));
        Assert.Equal(expected / 10, game.ForecastShot(one, b, moved).Hits, 3);
    }

    [Theory]
    [InlineData("Inexperienced", 3)]
    [InlineData("Regular", 4)]
    [InlineData("Veteran", 5)]
    public void Damage_depends_on_quality(string quality, int needs) => Assert.Equal(needs, Infantry("A", quality).WoundOn);

    [Fact]
    public async Task Hits_pin_even_when_nobody_falls()
    {
        Unit a = Infantry("A", models: """<Model weapon="Rifle"/>"""), b = Infantry("B");
        var game = Table(new LoadedDice(4, 1), "", "", (a, 0, 36, 40, Up), (b, 1, 36, 22, Downwards));
        await game.Shoot(a, b, false);
        Assert.Equal(1, b.Pins);
        Assert.Equal(10, b.Strength);
    }

    [Fact]
    public async Task Cover_and_going_down_save()
    {
        var a = Infantry("A", models: """<Model weapon="Rifle"/>""");
        const string rough = """<Rough x="30" y="18" width="12" height="8"/>""";
        // Hit, wound, then the save: 5 saves in soft cover, 4 does not, 3 does when Down as well
        foreach (var (order, roll, left) in new[] { ((Order?)null, 5, 3), (null, 4, 2), (Order.Down, 3, 3), (Order.Down, 2, 2) })
        {
            var b = Infantry("B", models: """<Model weapon="Rifle" count="3"/>""");
            var game = Table(new LoadedDice(6, 6, roll), rough, "", (a, 0, 36, 40, Up), (b, 1, 36, 22, Downwards));
            b.Order = order;
            await game.Shoot(a, b, false);
            Assert.Equal(left, b.Strength);
        }
    }

    [Fact]
    public async Task Losing_half_its_men_makes_a_unit_check_morale()
    {
        var models = """<Model weapon="Rifle" count="2"/>""";
        Unit a = Infantry("A", models: models), b = Infantry("B", models: """<Model weapon="Rifle" count="4"/>""");
        // Two hits, two kills, then 6+5 against morale 8 (Regular 9, one pin)
        var game = Table(new LoadedDice(6, 6, 6, 6, 6, 5), "", "", (a, 0, 36, 40, Up), (b, 1, 36, 22, Downwards));
        await game.Shoot(a, b, false);
        Assert.True(b.Destroyed);
    }

    [Fact]
    public async Task Pins_equal_to_morale_break_a_unit()
    {
        Unit a = Infantry("A", models: """<Model weapon="Rifle"/>"""), b = Infantry("B");
        var game = Table(new LoadedDice(4, 1), "", "", (a, 0, 36, 40, Up), (b, 1, 36, 22, Downwards));
        b.Pins = 8;
        await game.Shoot(a, b, false);
        Assert.True(b.Destroyed);
    }

    [Fact]
    public void Small_arms_cannot_target_enclosed_armour_but_can_pin_open_topped()
    {
        Unit a = Infantry("A"), closed = Tank("Closed"), open = Tank("Open", 7, rules: "OpenTopped");
        var game = Table(new Dice(1), "", "", (a, 0, 36, 40, Up), (closed, 1, 30, 22, Downwards), (open, 1, 42, 22, Downwards));
        Assert.Equal([open], game.Targets(a, false).Select(t => t.Target));
    }

    [Theory]
    // Medium anti-tank gun (+5) against damage value 9, within half range and beyond 6": front 5, side 6, rear 7
    [InlineData(Downwards, 3, false)] // 3+5 = 8: bounces
    [InlineData(Downwards, 4, true)]  // 9: superficial
    [InlineData(0, 3, true)]
    [InlineData(Up, 2, true)]
    public async Task Armour_is_weaker_at_the_side_and_rear(double facing, int roll, bool damaged)
    {
        Unit a = Tank("A"), b = Tank("B");
        // To hit, damage, then a one on the damage table: crew stunned
        var game = Table(new LoadedDice(6, roll, 1), "", "", (a, 0, 36, 40, Up), (b, 1, 36, 22, facing));
        await game.Shoot(a, b, false);
        Assert.Equal(damaged, b.Order == Order.Down);
    }

    [Fact]
    public async Task Beating_armour_by_three_rolls_twice_and_a_four_knocks_out()
    {
        var b = Tank("B", 9);
        var game = Table(new LoadedDice(6, 1, 4), "", "", (Tank("A"), 0, 36, 40, Up), (b, 1, 36, 22, Downwards));
        await game.DamageVehicle(b, [new(6, 7, false, false)], false);
        Assert.True(b.Destroyed);
        Assert.Contains(game.Field.Terrain, t => t.Type == TerrainType.Wreck);
    }

    [Fact]
    public async Task A_second_immobilised_result_destroys()
    {
        var b = Tank("B", 9);
        var game = Table(new LoadedDice(4, 2, 4, 2), "", "", (Tank("A"), 0, 36, 40, Up), (b, 1, 36, 22, Downwards));
        await game.DamageVehicle(b, [new(6, 7, false, false)], false);
        Assert.True(b.Immobilised);
        await game.DamageVehicle(b, [new(6, 7, false, false)], false);
        Assert.True(b.Destroyed);
    }

    [Fact]
    public void He_templates_catch_more_men_as_they_grow_and_never_reach_friends()
    {
        double Casualties(int he, bool friend)
        {
            var gun = $"""<Army name="A"><Weapons><Weapon id="G" basedOn="MediumAntiTankGun" he="{he}"/></Weapons><Platoon><Unit name="T" type="Vehicle" quality="Regular" points="1" damageValue="9" drive="Tracked"><Weapon type="G"/></Unit></Platoon></Army>""";
            var a = ArmyFile.Read(XElement.Parse(gun)).Units[0];
            var b = Infantry("B", "Veteran");
            var list = new List<(Unit, int, double, double, double)> { (a, 0, 36, 44, Up), (b, 1, 36, 20, Downwards) };
            if (friend) list.Add((Infantry("F"), 0, 36, 27, Up));
            return Table(new Dice(1), "", "", [.. list]).ForecastShot(a, b, false).Casualties;
        }
        Assert.True(Casualties(1, false) < Casualties(2, false) && Casualties(2, false) < Casualties(3, false) && Casualties(3, false) < Casualties(4, false));
        Assert.True(Casualties(4, true) <= Casualties(4, false));
    }

    [Fact]
    public async Task Buildings_block_sight_and_mortars_need_a_spotter_that_sees()
    {
        Unit mortar = Infantry("M", models: """<Model weapon="MediumMortar"/><Model weapon="None" count="2"/>"""), second = Infantry("M2", models: """<Model weapon="MediumMortar"/><Model weapon="None" count="2"/>"""), spotter = Infantry("S", models: """<Model weapon="Pistol"/>""", rules: "ArtilleryObserver"), b = Infantry("B");
        const string house = """<Building x="30" y="28" width="12" height="4"/>""";
        var game = Table(new LoadedDice(6), house, "", (mortar, 0, 36, 44, Up), (b, 1, 36, 14, Downwards));
        Assert.False(game.Look(mortar, b).Visible);
        Assert.Empty(game.Targets(mortar, false));
        game = Table(new LoadedDice(6), house, "", (mortar, 0, 36, 44, Up), (second, 0, 40, 44, Up), (spotter, 0, 10, 30, Up), (b, 1, 36, 14, Downwards));
        Assert.Single(game.Targets(mortar, false));
        Assert.Single(game.Targets(second, false));
        await game.Shoot(mortar, b, false);
        Assert.Equal(2, mortar.RangedIn!.Value.Needs);
        Assert.Single(game.Targets(mortar, false)); // zeroed in: it needs no spotter for this target any more
        Assert.Empty(game.Targets(second, false)); // and an observer directs one unit a turn
    }

    [Theory]
    [InlineData("Tracked", 9, 18)]
    [InlineData("HalfTracked", 9, 18)]
    [InlineData("Wheeled", 12, 24)]
    public void Vehicle_speeds(string drive, double advance, double run)
    {
        var t = Tank("T", drive: drive);
        Assert.Equal((advance, run), (Game.Speed(t, false), Game.Speed(t, true)));
    }

    [Fact]
    public void Men_cannot_run_through_woods_or_over_walls_but_can_advance()
    {
        var a = Infantry("A");
        var game = Table(new Dice(1), """<Wall x="0" y="35" width="72" height="0.6"/>""", "", (a, 0, 36, 40, Up), (Infantry("B"), 1, 5, 5, Downwards));
        Assert.All(new MoveOptions(game, a, Order.Run).Destinations, p => Assert.True(p.Y > 35));
        Assert.Contains(new MoveOptions(game, a, Order.Advance).Destinations, p => p.Y < 35);
        Assert.All(new MoveOptions(game, a, Order.Advance).Destinations, p => Assert.True(p.DistanceTo(a.Position) <= 6.01));
    }

    [Fact]
    public async Task The_side_that_loses_more_men_is_destroyed()
    {
        Unit a = Infantry("A", models: """<Model weapon="Rifle" count="2"/>"""), b = Infantry("B", models: """<Model weapon="Rifle" count="3"/>""");
        // The attacker's two dice: one kill. The defender's three: none.
        var game = Table(new LoadedDice(6, 1, 1, 1, 1), "", "", (a, 0, 36, 40, Up), (b, 1, 36, 36, Downwards));
        await game.CloseQuarters(a, b, false);
        Assert.True(b.Destroyed);
        Assert.Equal(2, a.Strength);
    }

    [Fact]
    public void Officers_raise_morale_within_reach()
    {
        Unit officer = Infantry("O", models: """<Model weapon="Pistol"/>""", rules: "PlatoonCommander"), near = Infantry("N"), far = Infantry("F");
        near.Pins = far.Pins = 4;
        var game = Table(new Dice(1), "", "", (officer, 0, 10, 40, Up), (near, 0, 16, 40, Up), (far, 0, 50, 40, Up), (Infantry("E"), 1, 5, 5, Downwards));
        Assert.Equal(7, game.MoraleValue(near));
        Assert.Equal(5, game.MoraleValue(far));
        Assert.Equal(21 / 36.0, Game.ChanceAtMost(7), 6);
    }

    [Fact]
    public async Task Rally_clears_every_pin()
    {
        var a = Infantry("A");
        var game = Table(new LoadedDice(4, 4), "", "", (a, 0, 36, 40, Up), (Infantry("B"), 1, 5, 5, Downwards));
        a.Pins = 5;
        await game.Activate(a, Order.Rally);
        Assert.Equal(0, a.Pins);
    }

    [Fact]
    public void Mistakes_in_xml_name_the_line()
    {
        var path = Path.Combine(Path.GetTempPath(), $"bolt-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(path, "<Army name=\"A\">\n<Platoon>\n<Unit name=\"X\" type=\"Infantry\" quality=\"Elite\" points=\"1\"><Model/></Unit>\n</Platoon></Army>");
            var ex = Assert.Throws<InvalidDataException>(() => ArmyFile.Load(path));
            Assert.Contains("Line 3", ex.Message);
            Assert.Contains("Elite", ex.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Sample_files_load_without_warnings()
    {
        foreach (var f in Directory.GetFiles(Path.Combine(FullGameTests.Data, "Armies")))
        {
            var army = ArmyFile.Load(f);
            Assert.Empty(army.Warnings);
            Assert.Equal(1250, army.Points);
        }
        var settings = RuleSettings.Load(Path.Combine(FullGameTests.Data, "RuleSettings.xml"));
        var defaults = new RuleSettings();
        foreach (var p in typeof(RuleSettings).GetProperties()) Assert.Equal(p.GetValue(defaults), p.GetValue(settings));
    }
}
