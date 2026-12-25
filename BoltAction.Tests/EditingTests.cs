using System.Xml.Linq;
using BoltAction.Core;

namespace BoltAction.Tests;

/// <summary>The document behind the army builder and the battlefield designer.</summary>
public class EditingTests
{
    private static string Army(string name) => Path.Combine(FullGameTests.Data, "Armies", name);

    [Fact]
    public void New_army_and_battlefield_load_as_they_are()
    {
        var army = ArmyFile.Read(Templates.NewArmy().Root);
        Assert.Equal(3, army.Units.Count);
        Assert.Equal(3, army.Units.Select(u => u.Name).Distinct().Count());
        Assert.All(army.Warnings, w => Assert.Contains("no points", w));
        Battlefield.Read(Templates.NewBattlefield().Root);
    }

    [Fact]
    public void Every_unit_template_is_valid()
    {
        var doc = Templates.NewArmy();
        foreach (var t in Templates.Units) Templates.AddUnit(doc.Root.Element("Platoon")!, t);
        Assert.Equal(3 + Templates.Units.Count, ArmyFile.Read(doc.Root).Units.Count(u => u.SpotterFor is null));
    }

    [Fact]
    public void Saving_keeps_comments_and_everything_else()
    {
        var path = Path.Combine(Path.GetTempPath(), $"bolt-{Guid.NewGuid():N}.xml");
        try
        {
            var doc = EditDocument.Load(Army("German-Grenadiers.xml"), "Army");
            doc.Set(doc.Root, "name", "Changed");
            Assert.True(doc.Dirty);
            doc.Save(path);
            Assert.False(doc.Dirty);
            XDocument before = XDocument.Load(Army("German-Grenadiers.xml")), after = XDocument.Load(path);
            before.Root!.SetAttributeValue("name", "Changed");
            Assert.True(XNode.DeepEquals(before, after));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Undo_takes_back_a_run_of_typing_in_one_step()
    {
        var doc = Templates.NewArmy();
        foreach (var s in new[] { "A", "Ab", "Abc" }) doc.Set(doc.Root, "name", s);
        doc.Set(doc.Root, "nation", "X");
        doc.Undo();
        Assert.Equal("Abc", (string?)doc.Root.Attribute("name"));
        doc.Undo();
        Assert.Equal("New army", (string?)doc.Root.Attribute("name"));
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void A_copied_unit_brings_its_own_weapons()
    {
        var doc = Templates.NewArmy();
        var tank = XElement.Parse("""
            <Army name="Other"><Weapons><Weapon id="Gun76" basedOn="MediumAntiTankGun" name="76 mm gun" he="2"/></Weapons>
              <Platoon><Unit id="t34" name="T-34" type="Vehicle" quality="Regular" points="195" damageValue="9" drive="Tracked"><Weapon type="Gun76"/></Unit></Platoon></Army>
            """).Descendants("Unit").First();
        Templates.AddUnit(doc.Root.Element("Platoon")!, tank);
        Templates.AddUnit(doc.Root.Element("Platoon")!, tank);
        var army = ArmyFile.Read(doc.Root);
        Assert.Equal(2, army.Units.Last().Guns[0].Weapon.He);
        Assert.Single(doc.Root.Descendants("Weapons").Elements());
    }

    [Theory]
    [InlineData("""<Woods x="10" y="8" width="6" height="4" rotation="30"/>""")]
    [InlineData("""<Woods x="10" y="8" radius="3"/>""")]
    [InlineData("""<Woods points="10,8 16,9 12,14"/>""")]
    public void Mirroring_twice_and_moving_back_restores_a_shape(string xml)
    {
        var e = XElement.Parse(xml);
        var before = ShapeEdit.Outline(e)!;
        ShapeEdit.Mirror(e, 72, 48);
        // Every corner ends up opposite one of the old corners
        Assert.All(ShapeEdit.Outline(e)!, p => Assert.Contains(before, b => new Vec2(72 - b.X, 48 - b.Y).DistanceTo(p) < 0.02));
        ShapeEdit.Mirror(e, 72, 48);
        var at = ShapeEdit.Anchor(e);
        ShapeEdit.MoveTo(e, new(30, 30));
        ShapeEdit.MoveTo(e, at);
        Assert.All(ShapeEdit.Outline(e)!.Zip(before), x => Assert.True(x.First.DistanceTo(x.Second) < 0.02));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(40)]
    public void Dragging_a_corner_keeps_the_opposite_one(double rotation)
    {
        var e = XElement.Parse($"""<Building x="20" y="20" width="6" height="4" rotation="{rotation}"/>""");
        var corners = ShapeEdit.Outline(e)!;
        ShapeEdit.SetCorners(e, corners[2], corners[2] + (corners[0] - corners[2]) * 2, 0);
        Assert.Equal((12, 8), (ShapeEdit.Get(e, "width"), ShapeEdit.Get(e, "height")));
        Assert.True(ShapeEdit.Outline(e)!.Min(p => p.DistanceTo(corners[2])) < 0.02);
    }

    [Fact]
    public void A_wall_runs_between_its_ends()
    {
        var e = XElement.Parse("""<Wall x="30" y="10" width="1" height="20"/>""");
        var (a, b) = ShapeEdit.Ends(e);
        Assert.Equal((new Vec2(30.5, 10), new Vec2(30.5, 30)), (a, b));
        ShapeEdit.SetEnds(e, new(10, 10), new(22, 19), 1);
        (a, b) = ShapeEdit.Ends(e);
        Assert.True(a.DistanceTo(new(10, 10)) < 0.03 && b.DistanceTo(new(22, 19)) < 0.03);
        Assert.Equal(1, ShapeEdit.Get(e, "height"));
    }

    [Fact]
    public void Mistakes_name_their_element()
    {
        var doc = Templates.NewArmy();
        var unit = doc.Root.Descendants("Unit").Last();
        doc.Set(unit, "points", "many");
        Assert.Same(unit, Assert.Throws<XmlMistakeException>(() => ArmyFile.Read(doc.Root)).Element);
    }
}
