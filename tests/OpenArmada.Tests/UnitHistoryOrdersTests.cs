using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The unit history of the player's orders, the alert stance, the unit AI's think, and the ship's own flight (ADR 0013).
// Worlds are built in code (INV-0001).
[TestClass]
public class UnitHistoryOrdersTests
{
    sealed record Spec(PlacedObject Object, CombatProfile Profile, bool Mobile = true);

    static Spec Ship(string label, int team, float x, bool green = false) =>
        new(Placed(label, team, x), Profile([Weapon(range: 100)], defaultGreen: green));

    static Spec Target(string label, int team, float x) => new(Placed(label, team, x), Profile());

    static (CombatWorld World, UnitPoses Poses) WorldOf(params Spec[] specs)
    {
        var poses = new UnitPoses(specs.Select(s => s.Object));
        var world = new CombatWorld(
            poses,
            specs.Select(s => new CombatUnit
            {
                Unit = s.Object,
                Profile = s.Profile,
                DefinitionName = s.Object.Label + ".odf",
                Radius = 0,
                Mobile = s.Mobile,
            }),
            1,
            () => 0,
            (_, _, pose) => pose.Position
        );

        return (world, poses);
    }

    static void Ticks(CombatWorld world, int count)
    {
        for (var i = 0; i < count; i++)
        {
            world.Step(CombatWorld.Tick);
        }
    }

    static List<Change> Of(CombatWorld world, string tag, ChangeKind kind) =>
        world.History.ChangesOf(tag).Where(c => c.Kind == kind).ToList();

    [TestMethod]
    public void AnAttackOrderRecordsOneOrderChangeAndTheNextThinkSetsTheTarget()
    {
        var (world, _) = WorldOf(Ship("a", 1, 0, green: true), Target("t", 2, 50));
        var a = world.State(world.Tags().Keys.First(k => k.Label == "a"))!;
        var t = world.Tags().Keys.First(k => k.Label == "t");
        world.Attack(a.Unit, t).Should().BeTrue();
        Ticks(world, 2);

        var orders = Of(world, "a-1", ChangeKind.Order);
        orders.Should().ContainSingle();
        orders[0].Cause.Should().Be(new Cause(CauseRoot.Attack, "a-1"));
        orders[0].Fields.Should().Contain(new FieldChange("order", "none", "t-1"));
        orders[0].Tick.Should().Be(1, "an order given between steps takes effect in the next tick");
        Of(world, "a-1", ChangeKind.Think)
            .Should()
            .ContainSingle()
            .Which.Fields.Should()
            .Contain(new FieldChange("target", "none", "t-1"));
    }

    [TestMethod]
    public void AnAttackOnAFriendlyUnitIsRefusedAndRecordsNothing()
    {
        var (world, _) = WorldOf(Ship("a", 1, 0), Target("t", 1, 50));
        var objects = world.Tags().Keys.ToList();

        world.Attack(objects.First(k => k.Label == "a"), objects.First(k => k.Label == "t")).Should().BeFalse();

        world.History.Count("a-1").Should().Be(0);
    }
}
