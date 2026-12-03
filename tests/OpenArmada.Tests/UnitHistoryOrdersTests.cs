using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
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
            (_, _, pose) => pose.Position,
            recordHistory: true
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
        world.History!.ChangesOf(tag).Where(c => c.Kind == kind).ToList();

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

    // Mobile ships "s" (tags s-1, s-2, ...) at the given x, flying with an impulse speed of 100.
    static (CombatWorld World, PlacedObject[] Ships) Flyers(StartingState? start = null, params float[] xs)
    {
        var ships = xs.Select((x, i) => Placed($"s{i}", 1, x, 0) with { Start = start }).ToArray();
        var world = new CombatWorld(
            new UnitPoses(ships),
            ships.Select(p => new CombatUnit
            {
                Unit = p,
                Profile = Profile(systems: [Sys("Engines")]),
                DefinitionName = "s.odf",
                Radius = 0,
                Mobile = true,
                Motion = FlightFixtures.Cruiser(p.Position, 0, impulse: 100),
            }),
            1,
            () => 0,
            (_, _, pose) => pose.Position,
            recordHistory: true
        );

        return (world, ships);
    }

    static readonly MapBounds Map = new()
    {
        MinX = 0,
        MaxX = 4000,
        MinY = 0,
        MaxY = 100,
        MinZ = 0,
        MaxZ = 4000,
    };

    [TestMethod]
    public void ARedUnitThatPicksAHostileRecordsOneThinkChangeAndNoneWhileItKeepsThePick()
    {
        var (world, _) = WorldOf(Ship("a", 1, 0) with { Mobile = false }, Target("t", 2, 50));
        Ticks(world, 20);

        var thinks = Of(world, "a-1", ChangeKind.Think);

        thinks.Should().ContainSingle();
        thinks[0].Fields.Should().Equal(new FieldChange("target", "none", "t-1"));
        thinks[0].Cause.Should().Be(new Cause(CauseRoot.Pick, Actor: "a-1"));
    }

    [TestMethod]
    public void AMoveOrderThatArrivesRecordsOneFlightChangeClearingMoveAndHoldingNoMotion()
    {
        var (world, ships) = Flyers(null, 0);
        world.Move(ships[0], 50, 0);
        var ticks = 0;
        while (world.State(ships[0])!.PlayerMove != null && ticks < 3000)
        {
            Ticks(world, 1);
            ticks++;
        }

        ticks.Should().BeLessThan(3000, "the ship arrives");
        Ticks(world, 100);

        var orders = Of(world, "s-1", ChangeKind.Order);
        var flights = Of(world, "s-1", ChangeKind.Flight);

        orders.Should().ContainSingle().Which.Cause.Should().Be(new Cause(CauseRoot.Move, "s-1"));
        orders[0].Fields.Select(f => f.Field).Should().Contain("move");
        flights.Should().ContainSingle();
        flights[0].Fields.Should().Equal(new FieldChange("move", "50,0", "none"));
        flights[0].Cause.Should().Be(new Cause(CauseRoot.Flight, Actor: "s-1"));
        flights[0].Tick.Should().Be(ticks, "the order ends in the tick the ship arrives");
    }

    [TestMethod]
    public void AShipFlyingWithNoOrderRecordsNoFlightAndNoThinkChange()
    {
        var (world, _) = Flyers(null, 0);
        Ticks(world, 100);

        world.History!.ChangesOf("s-1").Select(c => c.Kind).Should().Equal(ChangeKind.Enter);
    }

    [TestMethod]
    public void AGroupMoveOfThreeShipsRecordsThreeOrderChangesOneForEachShip()
    {
        var (world, ships) = Flyers(null, 1000, 1010, 1020);
        world.GroupMove(ships, new Vector2(2000, -2000), 40, 38.5f, Map);

        var orders = new[] { "s-1", "s-2", "s-3" }.Select(t => Of(world, t, ChangeKind.Order)).ToList();

        orders.Should().OnlyContain(o => o.Count == 1);
        orders.Select(o => o[0].Cause.Root).Should().OnlyContain(r => r == CauseRoot.GroupMove);
        orders.Select(o => o[0].Fields.Single(f => f.Field == "move").New).Distinct().Should().HaveCount(3);
    }

    [TestMethod]
    public void AGroupMoveOfOneShipRecordsItsOrderAsAMove()
    {
        var (world, ships) = Flyers(null, 1000);
        world.GroupMove(ships, new Vector2(2000, -2000), 40, 38.5f, Map);

        Of(world, "s-1", ChangeKind.Order)
            .Should()
            .ContainSingle()
            .Which.Cause.Should()
            .Be(new Cause(CauseRoot.Move, "s-1"));
    }

    [TestMethod]
    public void TheAlertStanceRecordsOneAlertChangeWithOldAndNewStanceAndAnUnchangedStanceNone()
    {
        var (world, _) = WorldOf(Ship("a", 1, 0));
        var a = world.Tags().Keys.Single();

        world.SetAlert(a, AlertStance.Green);
        world.SetAlert(a, AlertStance.Green);

        var alerts = Of(world, "a-1", ChangeKind.Alert);
        alerts.Should().ContainSingle();
        alerts[0].Fields.Should().Equal(new FieldChange("alert", "Red", "Green"));
        alerts[0].Cause.Should().Be(new Cause(CauseRoot.Alert, "a-1"));
    }

    static SpecialWeaponProfile Assimilator() =>
        new()
        {
            Kind = SpecialWeaponKind.AutoAssimilator,
            Name = "Auto Assimilator",
            Slot = 3,
            Range = 400,
            EnergyCost = 10,
            CrewRate = 5,
            TargetRange = 0,
            LifeSpan = 0,
            BoardingSize = 0,
            BoardingInterval = 0,
            BoardingDelay = 0,
        };

    [TestMethod]
    public void ASpecialWeaponOrderOnAndOffRecordsOneOrderChangeEachAndARefusedOneNone()
    {
        var borg = new Spec(
            Placed("borg", 1, 0),
            Profile(crew: 50, maximumCrew: 100, maxSpecialEnergy: 1000, raceName: "borg") with
            {
                SpecialWeapons = [Assimilator()],
            }
        );
        var (world, _) = WorldOf(borg, Target("t", 2, 100));
        var objects = world.Tags().Keys.ToDictionary(k => k.Label);

        world.SpecialWeapon(objects["borg"], 4, objects["t"]).Should().BeFalse("no weapon on slot 4");
        world.History!.Count("borg-1").Should().Be(0);
        world.SpecialWeapon(objects["borg"], 3, objects["t"]).Should().BeTrue();
        world.SpecialWeapon(objects["borg"], 3, null).Should().BeTrue();

        var orders = Of(world, "borg-1", ChangeKind.Order);
        orders.Should().HaveCount(2);
        orders[0].Cause.Should().Be(new Cause(CauseRoot.SpecialWeapon, "borg-1"));
        orders[0]
            .Fields.Should()
            .Equal(
                new FieldChange("special", "1000", "990"),
                new FieldChange("specialWeapon", "none", "Auto_Assimilator@t-1")
            );
        orders[1].Fields.Should().Equal(new FieldChange("specialWeapon", "Auto_Assimilator@t-1", "none"));
    }

    [TestMethod]
    public void ATransportOrderAndItsCancelEachRecordOneOrderChange()
    {
        var (world, _) = WorldOf(Target("a", 1, 0), new Spec(Placed("b", 2, 100), Profile(maxHealth: 0)));
        var objects = world.Tags().Keys.ToDictionary(k => k.Label);

        world.Transport(objects["a"], objects["b"]).Should().BeTrue();
        world.CancelTransport(objects["a"]);
        world.CancelTransport(objects["a"]);

        var orders = Of(world, "a-1", ChangeKind.Order);
        orders.Should().HaveCount(2);
        orders[0].Cause.Should().Be(new Cause(CauseRoot.Transport, "a-1"));
        orders[0].Fields.Should().Equal(new FieldChange("transport", "none", "b-1"));
        orders[1].Cause.Should().Be(new Cause(CauseRoot.CancelTransport, "a-1"));
        orders[1].Fields.Should().Equal(new FieldChange("transport", "b-1", "none"));
    }

    [TestMethod]
    public void AShipWithoutThrustLosesItsMoveOrderInOneOrderEndChange()
    {
        // a mobile unit with no flight of its own, so only the coasting clear ends its order
        var ship = Placed("s", 1, 0) with { Start = new StartingState { DestroyedSystems = ["Engines"] } };
        var (world, _) = WorldOf(new Spec(ship, Profile(systems: [Sys("Engines")])));
        world.Move(ship, 5000, 0);
        Ticks(world, 3);

        var ends = Of(world, "s-1", ChangeKind.OrderEnd);

        ends.Should().ContainSingle();
        ends[0].Fields.Should().Equal(new FieldChange("move", "5000,0", "none"));
        ends[0].Cause.Should().Be(new Cause(CauseRoot.OrderEnd, Actor: "s-1"));
    }

    [TestMethod]
    public void AnAttackOrderTheThinkDropsRecordsOneThinkChangeClearingTheOrderAndTheTarget()
    {
        var (world, _) = WorldOf(Ship("a", 1, 0, green: true), Target("t", 2, 50));
        var objects = world.Tags().Keys.ToDictionary(k => k.Label);
        world.Attack(objects["a"], objects["t"]);
        Ticks(world, 2);
        world.ChangeTeam(objects["t"], 1, "borg", Race); // the target is no longer hostile, so the attack order ends
        Ticks(world, 1);

        var thinks = Of(world, "a-1", ChangeKind.Think);

        thinks.Should().HaveCount(2, "the pick, then the drop");
        thinks[1]
            .Fields.Should()
            .BeEquivalentTo([new FieldChange("order", "t-1", "none"), new FieldChange("target", "t-1", "none")]);
        thinks[1].Tick.Should().Be(3);
        thinks[1].Cause.Should().Be(new Cause(CauseRoot.Pick, Actor: "a-1"));
    }

    [TestMethod]
    public void AnAttackWithNoPathRecordsItsEndAsOneFlightChange()
    {
        var map = new MapBounds
        {
            MinX = 0,
            MaxX = 2000,
            MinY = 0,
            MaxY = 100,
            MinZ = 0,
            MaxZ = 2000,
        };
        var planner = PathPlanner.Create(
            map,
            new PathPlanConfig { QuadtreeResolution = 50, DefaultTerrainValue = 100 },
            [new PathWrite(950, 0, 1050, 1600, 0, -1)] // an impassable wall, with the target inside it
        );
        var attacker = Placed("a", 1, 500, -1000);
        var target = Placed("t", 2, 1000, -800);
        var world = new CombatWorld(
            new UnitPoses([attacker, target]),
            [
                new CombatUnit
                {
                    Unit = attacker,
                    Profile = Profile([Weapon(range: 200)], systems: [Sys("Engines")]),
                    DefinitionName = "a.odf",
                    Radius = 0,
                    Mobile = true,
                    Motion = FlightFixtures.Cruiser(attacker.Position, 0, 10, 40),
                },
                new CombatUnit
                {
                    Unit = target,
                    Profile = Profile(),
                    DefinitionName = "t.odf",
                    Radius = 0,
                    Mobile = false,
                },
            ],
            1,
            () => 0,
            (_, _, pose) => pose.Position,
            recordHistory: true
        )
        {
            Planner = planner,
        };
        world.Attack(attacker, target);
        var ticks = 0;
        while (world.State(attacker)!.Order != null && ticks < 50)
        {
            Ticks(world, 1);
            ticks++;
        }

        ticks.Should().BeLessThan(50, "the attack ends");
        Ticks(world, 5);

        var flights = Of(world, "a-1", ChangeKind.Flight);

        flights.Should().ContainSingle();
        flights[0].Fields.Should().Equal(new FieldChange("order", "t-1", "none"));
        flights[0].Cause.Should().Be(new Cause(CauseRoot.Flight, Actor: "a-1"));
        flights[0].Tick.Should().Be(ticks, "the attack ends in the tick the planner finds no path");
    }

    [TestMethod]
    public void AMoveOrderOfAShipWithNoMotionThatIsAlreadyThereEndsInOneFlightChangeOfTheNextTick()
    {
        var (world, _) = WorldOf(Target("s", 1, 0) with { Mobile = true });
        var ship = world.Tags().Keys.Single();
        world.Move(ship, 0, 0);
        world.Step(CombatWorld.Tick);

        var flights = Of(world, "s-1", ChangeKind.Flight);

        flights.Should().ContainSingle();
        flights[0].Fields.Should().Equal(new FieldChange("move", "0,0", "none"));
        flights[0].Cause.Should().Be(new Cause(CauseRoot.Flight, Actor: "s-1"));
        flights[0].Tick.Should().Be(1, "the arrival the step starts with takes effect in the tick it runs");
    }

    [TestMethod]
    public void AnAttackOnAFriendlyUnitIsRefusedAndRecordsNothing()
    {
        var (world, _) = WorldOf(Ship("a", 1, 0), Target("t", 1, 50));
        var objects = world.Tags().Keys.ToList();

        world.Attack(objects.First(k => k.Label == "a"), objects.First(k => k.Label == "t")).Should().BeFalse();

        world.History!.Count("a-1").Should().Be(0);
    }
}
