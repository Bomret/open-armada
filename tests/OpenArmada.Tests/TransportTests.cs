using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The transport and boarding rule of the combat world (docs/rules/combat-rules.md, "Transport and boarding"), over
// units built in code. Every number is a value the test names; the transporter values are the stock ones (range 500,
// delay 1, action delay 1, party 5) unless a test sets its own.
[TestClass]
public class TransportTests
{
    const double Tick = CombatWorld.Tick;

    sealed record Spec(
        string Label,
        int Team,
        float X,
        float Crew = 100,
        float Max = 100,
        float Shields = 0,
        float ShieldDelay = 0,
        RaceValues? Race = null,
        WeaponProfile? Weapon = null,
        float Radius = 0,
        bool Mobile = false,
        string RaceName = ""
    );

    static (CombatWorld World, Dictionary<string, PlacedObject> Units) Build(
        TransporterValues? values = null,
        params Spec[] specs
    )
    {
        var units = specs.ToDictionary(s => s.Label, s => Placed(s.Label, s.Team, s.X));
        var poses = new UnitPoses(units.Values);
        var world = new CombatWorld(
            poses,
            specs.Select(s => new CombatUnit
            {
                Unit = units[s.Label],
                Profile = Profile(
                    s.Weapon == null ? null : [s.Weapon],
                    maxHealth: s.Shields,
                    shieldDelay: s.ShieldDelay,
                    crew: s.Crew,
                    maximumCrew: s.Max,
                    race: s.Race,
                    raceName: s.RaceName
                ),
                DefinitionName = s.Label + ".odf",
                Radius = s.Radius,
                Mobile = s.Mobile,
            }),
            1,
            () => 0,
            (_, _, pose) => pose.Position,
            recordHistory: true
        )
        {
            Transporter = values ?? TransporterValues.Stock,
        };

        return (world, units);
    }

    // Steps the world one tick at a time for `seconds` and returns every event.
    static List<CombatEvent> Run(CombatWorld world, double seconds)
    {
        var events = new List<CombatEvent>();
        for (var i = 0; i < (int)Math.Round(seconds / Tick); i++)
        {
            events.AddRange(world.Step(Tick));
        }

        return events;
    }

    static double CrewOf(CombatWorld world, PlacedObject unit) => world.State(unit)!.Crew;

    // --- the order and its validity ---

    [TestMethod]
    public void ASourceWithNineCrewIsRefusedTheOrderAndOneWithTenTakesIt()
    {
        var (world, u) = Build(
            null,
            new Spec("nine", 1, 0, Crew: 9),
            new Spec("ten", 1, 0, Crew: 10),
            new Spec("t", 2, 100)
        );
        world.Transport(u["nine"], u["t"]).Should().BeFalse();
        world.Transport(u["ten"], u["t"]).Should().BeTrue();
    }

    [TestMethod]
    public void ASourceAtExactlyTheTransporterMaximumTakesTheOrderAndSendsNoParty()
    {
        var (world, u) = Build(
            new TransporterValues(500, 1, 1, 10),
            new Spec("s", 1, 0, Crew: 10),
            new Spec("t", 2, 100)
        );
        world.Transport(u["s"], u["t"]).Should().BeTrue();
        var events = Run(world, 2);
        events.OfType<PartySent>().Count().Should().Be(0);
        events.OfType<TransportStarted>().Count().Should().Be(0);
        events.OfType<TransportOrdered>().Count().Should().Be(1, "the order's voice line plays");
    }

    [TestMethod]
    public void TheOrderAcceptsHostileDerelictOwnAndNeutralTargetsBelowTheirMaximum()
    {
        var (world, u) = Build(
            null,
            new Spec("s", 1, 0),
            new Spec("hostile", 2, 100),
            new Spec("derelictOther", 2, 100, Crew: 0),
            new Spec("derelictOwn", 1, 100, Crew: 0),
            new Spec("derelictNeutral", 0, 100, Crew: 0),
            new Spec("own", 1, 100, Crew: 50),
            new Spec("neutral", 0, 100, Crew: 50)
        );
        foreach (var t in new[] { "hostile", "derelictOther", "derelictOwn", "derelictNeutral", "own", "neutral" })
        {
            world.Transport(u["s"], u[t]).Should().BeTrue(t);
        }
    }

    [TestMethod]
    public void TheOrderRefusesAFullFriendlyUnitAUnitWithoutCrewAndItself()
    {
        var (world, u) = Build(
            null,
            new Spec("s", 1, 0),
            new Spec("full", 1, 100, Crew: 100, Max: 100),
            new Spec("noCrew", 2, 100, Crew: 0, Max: 0)
        );
        world.Transport(u["s"], u["full"]).Should().BeFalse();
        world.Transport(u["s"], u["noCrew"]).Should().BeFalse();
        world.Transport(u["s"], u["s"]).Should().BeFalse();
    }

    [TestMethod]
    public void TheOrderRefusesADestroyedTarget()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 2, 100));
        world.State(u["t"])!.Dying = true;
        world.Transport(u["s"], u["t"]).Should().BeFalse();
    }

    [TestMethod]
    public void TheOrderRefusesAHostileTargetWithShieldsAboveOneHundredth()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 2, 100, Shields: 100));
        var (s, t) = (world.State(u["s"])!, world.State(u["t"])!);
        CombatRules.TransportOrderOk(s, t).Should().BeFalse();
        t.Shields = 0.01;
        CombatRules.TransportOrderOk(s, t).Should().BeTrue();
        t.Shields = 0.011;
        CombatRules.TransportOrderOk(s, t).Should().BeFalse();
    }

    [TestMethod]
    public void AClickOnAShieldedHostileGivesNoOrderAndChangesNoUnit()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 2, 100, Shields: 100));
        world.Transport(u["s"], u["t"]).Should().BeFalse();
        var events = world.Step(Tick);
        events.OfType<TransportStarted>().Count().Should().Be(0);
        events.OfType<TransportOrdered>().Count().Should().Be(0);
        world.State(u["s"])!.Transporting.Should().BeFalse();
        world.State(u["t"])!.BoardedBy.Count.Should().Be(0);
    }

    [TestMethod]
    public void TheOrderAcceptsAShieldedDerelict()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 2, 100, Crew: 0, Shields: 100));
        world.Transport(u["s"], u["t"]).Should().BeTrue();
    }

    // --- the cycle ---

    static readonly RaceValues Strong = Race with { BoardingStrength = 2 };
    static readonly RaceValues Weak = Race with { BoardingStrength = 0.5f };

    // The 1-based ticks in which `world` sends a party, over `ticks` ticks.
    static List<int> SendTicks(CombatWorld world, int ticks)
    {
        var sent = new List<int>();
        for (var i = 1; i <= ticks; i++)
        {
            if (world.Step(Tick).OfType<PartySent>().Any())
            {
                sent.Add(i);
            }
        }

        return sent;
    }

    [TestMethod]
    public void APartyLeavesEveryTransporterDelayStartingWithTheFirstTick()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 1, 100, Crew: 10));
        world.Transport(u["s"], u["t"]);
        SendTicks(world, 120).Should().Equal(new[] { 1, 51, 101 });
        CrewOf(world, u["s"]).Should().Be(85);
    }

    [TestMethod]
    public void APartyLandsOnAFriendlyTargetOnTheNextTick()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 1, 100, Crew: 10));
        world.Transport(u["s"], u["t"]);
        world.Step(Tick);
        CrewOf(world, u["t"]).Should().Be(10);
        world.Step(Tick);
        CrewOf(world, u["t"]).Should().Be(15);
    }

    [TestMethod]
    public void APartyLandsOnAHostileTargetAfterTheActionDelay()
    {
        var (world, u) = Build(
            new TransporterValues(500, 1, 1, 5),
            new Spec("s", 1, 0),
            new Spec("t", 2, 100, Crew: 10)
        );
        world.Transport(u["s"], u["t"]);
        Run(world, 1.0 - Tick); // 49 ticks: the party sent in tick 1 is still in flight
        CrewOf(world, u["t"]).Should().Be(10);
        var events = Run(world, 2 * Tick); // ticks 50 and 51: it lands in tick 51
        events.OfType<BoardingFight>().Count().Should().Be(1);
        CrewOf(world, u["t"]).Should().Be(5);
    }

    [TestMethod]
    public void TheTimingIsTheSameAtThirtyAndSixtyFramesPerSecond()
    {
        double[] Crews(int fps)
        {
            var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 2, 100, Crew: 60));
            world.Transport(u["s"], u["t"]);
            for (var i = 0; i < fps * 5 / 2; i++)
            {
                world.Step(1.0 / fps);
            }

            return [CrewOf(world, u["s"]), CrewOf(world, u["t"])];
        }

        Crews(30).Should().Equal(Crews(60));
        Crews(60)[0].Should().Be(85); // parties in ticks 1, 51, and 101 of 125
    }

    [TestMethod]
    public void TheTransportWorksForAnArmedSourceAnUnarmedMobileShipAndAStationAndOnAMobileShipTarget()
    {
        var (world, u) = Build(
            null,
            new Spec("armed", 1, 0, Weapon: Weapon()),
            new Spec("ship", 1, 0, Mobile: true),
            new Spec("station", 1, 0, Mobile: false),
            new Spec("t", 1, 100, Crew: 10),
            new Spec("shipTarget", 1, 100, Crew: 10, Mobile: true)
        );
        foreach (var source in new[] { "armed", "ship", "station" })
        {
            world.Transport(u[source], u["t"]).Should().BeTrue(source);
        }

        world.Transport(u["station"], u["shipTarget"]).Should().BeTrue();
        Run(world, Tick).OfType<PartySent>().Count().Should().Be(3);
    }

    // --- the fight ---

    [TestMethod]
    public void AHostilePartyThatDoesNotOutnumberTheCrewDiesAndTheTargetLosesTheStrength()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 2, 100, Crew: 10));
        world.Transport(u["s"], u["t"]);
        Run(world, 1.02);
        CrewOf(world, u["t"]).Should().Be(5);
        world.State(u["t"])!.Team.Should().Be(2);
    }

    [TestMethod]
    public void APartyThatMatchesTheCrewExactlyDiesAndLeavesTheTargetDerelict()
    {
        // a * P = d * C: 2 * 5 = 1 * 10
        var (world, u) = Build(null, new Spec("s", 1, 0, Race: Strong), new Spec("t", 2, 100, Crew: 10));
        world.Transport(u["s"], u["t"]);
        var events = Run(world, 1.02);
        var target = world.State(u["t"])!;
        events.OfType<UnitCaptured>().Count().Should().Be(0);
        target.Team.Should().Be(2);
        target.Derelict.Should().BeTrue();
        target.Crew.Should().Be(0);
    }

    [TestMethod]
    public void AnOverwhelmedTargetChangesTeamAndRaceAndKeepsTheSurvivors()
    {
        // E = (2 / 1) * 5 = 10; survivors = (1 / 2) * (10 - 4) = 3
        var (world, u) = Build(null, new Spec("s", 1, 0, Race: Strong), new Spec("t", 2, 100, Crew: 4));
        world.Transport(u["s"], u["t"]);
        var events = Run(world, 1.02);
        var target = world.State(u["t"])!;
        events.OfType<UnitCaptured>().Count(e => e.Unit == u["t"] && e.Team == 1).Should().Be(1);
        target.Team.Should().Be(1);
        target.Race.Should().BeSameAs(Strong);
        target.Crew.Should().Be(3);
        target.Derelict.Should().BeFalse();
    }

    [TestMethod]
    public void TheDefenderStrengthWeighsTheFight()
    {
        // a = 1, d = 2: E = 2.5, so a target of 2 crew falls and (2 / 1) * (2.5 - 2) = 1 boarder survives
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 2, 100, Crew: 2, Race: Strong));
        world.Transport(u["s"], u["t"]);
        Run(world, 1.02);
        var target = world.State(u["t"])!;
        target.Team.Should().Be(1);
        target.Crew.Should().Be(1);
    }

    [TestMethod]
    public void TheTargetLosesTheStrengthInDoublePrecisionThatTheCaptureIsJudgedOn()
    {
        // a = 1, d = 3: E = (1 / 3) * 5 in double precision, which a ratio taken in single precision misses
        var (world, u) = Build(
            null,
            new Spec("s", 1, 0),
            new Spec("t", 2, 100, Crew: 10, Race: Race with { BoardingStrength = 3 })
        );
        world.Transport(u["s"], u["t"]);
        Run(world, 1.02);
        world.State(u["t"])!.Crew.Should().Be(10 - 1.0 / 3 * 5);
    }

    [TestMethod]
    public void TheSurvivorsAreCappedAtTheMaximumCrew()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0, Race: Strong), new Spec("t", 2, 100, Crew: 1, Max: 2));
        world.Transport(u["s"], u["t"]);
        Run(world, 1.02);
        world.State(u["t"])!.Crew.Should().Be(2);
    }

    [TestMethod]
    public void ACaptureWithFewerThanOneSurvivorLeavesTheUnitDerelictOnTheNewTeam()
    {
        // E = 5, C = 4.5: 0.5 survive
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 2, 100, Crew: 4.5f));
        world.Transport(u["s"], u["t"]);
        Run(world, 1.02);
        var target = world.State(u["t"])!;
        target.Team.Should().Be(1);
        target.Derelict.Should().BeTrue();
        target.Crew.Should().Be(0);
    }

    [TestMethod]
    public void ACapturedUnitKeepsItsAlertAndItsOwnTransport()
    {
        // E = 12 * 5 = 60 against the 35 crew left after its own party; at 15 or less (maximum 40, red status 0.25) its red-status stop would end it
        var (world, u) = Build(
            null,
            new Spec("s", 1, 0, Race: Race with { BoardingStrength = 12 }),
            new Spec("t", 2, 100, Crew: 40, Max: 40, Weapon: Weapon()),
            new Spec("v", 2, 200, Crew: 50)
        );
        var target = world.State(u["t"])!;
        target.Alert = AlertStance.Yellow;
        world.Transport(u["s"], u["t"]); // sends in tick 1 and lands in tick 51
        world.Step(Tick);
        world.Transport(u["t"], u["v"]); // sends in tick 2, not in tick 51
        Run(world, 50 * Tick);
        target.Team.Should().Be(1);
        target.Alert.Should().Be(AlertStance.Yellow);
        target.Transporting.Should().BeTrue();
    }

    [TestMethod]
    public void TheFormerTeammatesOfACapturedUnitAttackIt()
    {
        var (world, u) = Build(
            null,
            new Spec("s", 1, 0, Race: Strong),
            new Spec("t", 2, 100, Crew: 4, Shields: 100),
            new Spec("mate", 2, 110, Weapon: Weapon(range: 100), Shields: 100)
        );
        world.State(u["t"])!.Shields = 0; // the shields are down, so the transport may start
        world.Transport(u["s"], u["t"]);
        var before = Run(world, 1.0);
        before.OfType<ShotFired>().Count(e => e.Shot.Target.Unit == u["t"]).Should().Be(0);
        var after = Run(world, 0.5);
        after
            .OfType<ShotFired>()
            .Any(e => e.Shot.Shooter.Unit == u["mate"] && e.Shot.Target.Unit == u["t"])
            .Should()
            .BeTrue();
    }

    // --- derelicts and friendly targets ---

    [TestMethod]
    public void APartyReachingAHostileDerelictCapturesItWithThePartyAsCrew()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0, Race: Strong), new Spec("t", 2, 100, Crew: 0));
        world.Transport(u["s"], u["t"]);
        var events = Run(world, 1.02);
        var target = world.State(u["t"])!;
        events.OfType<UnitCaptured>().Count().Should().Be(1);
        events.OfType<BoardingFight>().Count().Should().Be(0);
        target.Team.Should().Be(1);
        target.Race.Should().BeSameAs(Strong);
        target.Crew.Should().Be(5);
        target.Derelict.Should().BeFalse();
    }

    [TestMethod]
    public void ACapturedUnitTakesTheCaptorsRaceNameAndKeepsItsOwnDefinition()
    {
        var (world, u) = Build(
            null,
            new Spec("s", 1, 0, Race: Strong, RaceName: "fed"),
            new Spec("t", 2, 100, Crew: 0, Max: 80, RaceName: "klingon")
        );
        world.Transport(u["s"], u["t"]);
        Run(world, 1.02);
        var target = world.State(u["t"])!;
        target.RaceName.Should().Be("fed");
        target.Profile.MaximumCrew.Should().Be(80);
        target.Profile.RaceName.Should().Be("klingon");
    }

    [TestMethod]
    public void ARecapturedUnitTakesTheNewCaptorsRaceName()
    {
        var (world, u) = Build(
            null,
            new Spec("b", 3, 0, Race: Strong, RaceName: "borg"),
            new Spec("f", 1, 200, Race: Strong with { BoardingStrength = 8 }, RaceName: "fed"),
            new Spec("t", 2, 100, Crew: 0, RaceName: "klingon")
        );
        world.Transport(u["b"], u["t"]);
        Run(world, 1.02);
        world.State(u["t"])!.RaceName.Should().Be("borg");
        world.Transport(u["f"], u["t"]);
        Run(world, 1.02);
        world.State(u["t"])!.RaceName.Should().Be("fed");
    }

    [TestMethod]
    public void APartyOntoAnOwnTeamDerelictSetsItsRaceName()
    {
        var (world, u) = Build(
            null,
            new Spec("s", 1, 0, Race: Strong, RaceName: "fed"),
            new Spec("t", 1, 100, Crew: 0, RaceName: "klingon")
        );
        world.Transport(u["s"], u["t"]);
        Run(world, 2 * Tick);
        world.State(u["t"])!.RaceName.Should().Be("fed");
    }

    [TestMethod]
    public void APartyOntoAnOwnTeamDerelictAddsCrewEndsItsDerelictStateAndSetsItsRace()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0, Race: Strong), new Spec("t", 1, 100, Crew: 0));
        world.Transport(u["s"], u["t"]);
        Run(world, 2 * Tick);
        var target = world.State(u["t"])!;
        target.Team.Should().Be(1);
        target.Race.Should().BeSameAs(Strong);
        target.Crew.Should().Be(5);
        target.Derelict.Should().BeFalse();
    }

    [TestMethod]
    public void APartyOntoANeutralUnitOnlyAddsCrew()
    {
        var (world, u) = Build(
            null,
            new Spec("s", 1, 0, Race: Strong),
            new Spec("live", 0, 100, Crew: 10),
            new Spec("derelict", 0, 200, Crew: 0)
        );
        world.Transport(u["s"], u["live"]);
        Run(world, 2 * Tick);
        world.State(u["live"])!.Team.Should().Be(0);
        CrewOf(world, u["live"]).Should().Be(15);
        world.CancelTransport(u["s"]);
        world.Transport(u["s"], u["derelict"]);
        Run(world, 1.1); // the cycle timer of the first party runs out, and the next party lands a tick later
        var derelict = world.State(u["derelict"])!;
        derelict.Team.Should().Be(0);
        derelict.Race.Should().NotBeSameAs(Strong);
        derelict.Crew.Should().Be(5);
        derelict.Derelict.Should().BeFalse();
    }

    [TestMethod]
    public void AFriendlyTargetFillsToItsMaximumTheOverflowIsLostAndTheTransportStops()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 1, 100, Crew: 98));
        world.Transport(u["s"], u["t"]);
        var events = Run(world, 1.2);
        CrewOf(world, u["t"]).Should().Be(100);
        events.OfType<PartySent>().Count().Should().Be(1);
        events.OfType<TransportStopped>().Count().Should().Be(1);
        world.State(u["s"])!.Transporting.Should().BeFalse();
        CrewOf(world, u["s"]).Should().Be(95);
    }

    [TestMethod]
    public void EveryHostileCycleHoldsTheTargetsShieldsDown()
    {
        var (world, u) = Build(
            null,
            new Spec("s", 1, 0),
            new Spec("t", 2, 100, Crew: 50, Shields: 100, ShieldDelay: 4)
        );
        world.State(u["t"])!.Shields = 0;
        world.Transport(u["s"], u["t"]);
        world.Step(Tick);
        world.State(u["t"])!.ShieldDown.Should().Be(4);
    }

    [TestMethod]
    public void TwoRunsOfOneScriptEndWithTheSameStateDump()
    {
        string Run1()
        {
            var (world, u) = Build(null, new Spec("s", 1, 0, Race: Strong), new Spec("t", 2, 100, Crew: 12));
            world.Transport(u["s"], u["t"]);
            Run(world, 4);

            return new PlayState(new UnitNames(u.Values), new UnitPoses(u.Values).Pose, world.Units).Dump();
        }

        var first = Run1();
        Run1().Should().Be(first);
        first.Should().Contain("t team=1", "the script ends in a capture, so the dump is not a trivial one");
    }

    // --- the stop conditions ---

    static bool Stopped(IEnumerable<CombatEvent> events, PlacedObject source) =>
        events.OfType<TransportStopped>().Any(e => e.Source == source);

    [TestMethod]
    public void ATargetOutOfRangeCenterToCenterTakesNoPartyAndTheTransportStopsAtTheFirstCycle()
    {
        // the surfaces (radius 400 each) are within range; the centers, 600 apart, are not
        var (world, u) = Build(null, new Spec("s", 1, 0, Radius: 400), new Spec("t", 1, 600, Crew: 10, Radius: 400));
        world.Transport(u["s"], u["t"]).Should().BeTrue();
        var events = Run(world, Tick);
        events.OfType<PartySent>().Count().Should().Be(0);
        Stopped(events, u["s"]).Should().BeTrue();
    }

    [TestMethod]
    public void ATargetAtExactlyTheTransporterRangeTakesAParty()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 1, 500, Crew: 10));
        world.Transport(u["s"], u["t"]);
        Run(world, Tick).OfType<PartySent>().Count().Should().Be(1);
    }

    [TestMethod]
    public void AHostileTargetWithShieldsAboveOnePercentOfItsMaximumTakesNoParty()
    {
        int Parties(float shields)
        {
            var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 2, 100, Shields: 100));
            world.State(u["t"])!.Shields = 0; // the order refuses a raised shield; the cycle tests the fraction
            world.Transport(u["s"], u["t"]);
            world.State(u["t"])!.Shields = shields;

            return Run(world, Tick).OfType<PartySent>().Count();
        }

        Parties(0.5f).Should().Be(1);
        Parties(1f).Should().Be(1);
        Parties(2f).Should().Be(0);
    }

    [TestMethod]
    public void ATargetWithoutAShieldMaximumIsAlwaysOpen()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 2, 100, Shields: 0));
        world.Transport(u["s"], u["t"]);
        Run(world, Tick).OfType<PartySent>().Count().Should().Be(1);
    }

    [TestMethod]
    public void ADestroyedTargetEndsTheTransportAtTheNextCycle()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 1, 100, Crew: 10));
        world.Transport(u["s"], u["t"]);
        Run(world, Tick);
        world.State(u["t"])!.Destroyed = true;
        var events = Run(world, 1.0);
        Stopped(events, u["s"]).Should().BeTrue();
        events.OfType<PartySent>().Count().Should().Be(0);
    }

    [TestMethod]
    public void TheTransportStopsWhenTheNextPartyWouldTakeTheSourceToRedStatus()
    {
        // maximum 100, red status 0.25: 40 -> 35 -> 30; the next party would leave 25, so it stops with 30
        var (world, u) = Build(null, new Spec("s", 1, 0, Crew: 40), new Spec("t", 1, 100, Crew: 10));
        world.Transport(u["s"], u["t"]);
        var events = Run(world, 5);
        events.OfType<PartySent>().Count().Should().Be(2);
        Stopped(events, u["s"]).Should().BeTrue();
        CrewOf(world, u["s"]).Should().Be(30);
    }

    [TestMethod]
    public void ASourceJustAboveTheRedStatusLineSendsOnePartyAndStopsAtTheLine()
    {
        // maximum 100, red status 0.25, 30 crew: one party leaves 25, the next would leave 20, so it stops with 25
        var (world, u) = Build(null, new Spec("s", 1, 0, Crew: 30), new Spec("t", 1, 100, Crew: 10));
        world.Transport(u["s"], u["t"]);
        var events = Run(world, 5);
        events.OfType<PartySent>().Count().Should().Be(1);
        Stopped(events, u["s"]).Should().BeTrue();
        CrewOf(world, u["s"]).Should().Be(25);
    }

    [TestMethod]
    public void ASmallSourceStopsAfterOnePartyWithOneOfTheNextPartysCrewLeft()
    {
        // maximum 20, red status 0.2, 10 crew: one party leaves 5; the next would leave 0, which is at red
        var red = Race with { CrewRedStatus = 0.2f };
        var (world, u) = Build(
            null,
            new Spec("s", 1, 0, Crew: 10, Max: 20, Race: red),
            new Spec("t", 1, 100, Crew: 10)
        );
        world.Transport(u["s"], u["t"]);
        var events = Run(world, 5);
        events.OfType<PartySent>().Count().Should().Be(1);
        Stopped(events, u["s"]).Should().BeTrue();
        CrewOf(world, u["s"]).Should().Be(5);
    }

    [TestMethod]
    public void ADerelictOrDyingSourceEndsItsTransport()
    {
        foreach (var make in new Action<UnitCombatState>[] { s => s.Derelict = true, s => s.Dying = true })
        {
            var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 1, 100, Crew: 10));
            world.Transport(u["s"], u["t"]);
            Run(world, Tick);
            make(world.State(u["s"])!);
            var events = Run(world, 2);
            Stopped(events, u["s"]).Should().BeTrue();
            events.OfType<PartySent>().Count().Should().Be(0);
        }
    }

    [TestMethod]
    public void ADestroyedSourceIsReportedStopped()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 1, 100, Crew: 10));
        world.Transport(u["s"], u["t"]);
        var s = world.State(u["s"])!;
        s.Dying = true; // the dying time is 0: the unit leaves in the next tick
        s.DyingRemaining = 0;
        Stopped(Run(world, Tick), u["s"]).Should().BeTrue();
    }

    [TestMethod]
    public void TheOrderAndTheCancelAreReportedAsStartAndStop()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 1, 100, Crew: 10));
        world.Transport(u["s"], u["t"]);
        var started = world.Step(Tick).OfType<TransportStarted>().Single();
        ((started.Source, started.Target)).Should().Be((u["s"], u["t"]));
        world.CancelTransport(u["s"]);
        var events = Run(world, 2);
        Stopped(events, u["s"]).Should().BeTrue();
        events.OfType<PartySent>().Count().Should().Be(0);
        world.State(u["s"])!.Transporting.Should().BeFalse();
    }

    [TestMethod]
    public void ARepeatOrderOnTheCurrentTargetReportsNoStopAndNoSecondStart()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0), new Spec("t", 1, 100, Crew: 10));
        world.Transport(u["s"], u["t"]);
        world.Step(Tick);
        world.Transport(u["s"], u["t"]).Should().BeTrue();
        var events = world.Step(Tick);
        events.OfType<TransportStopped>().Count().Should().Be(0);
        events.OfType<TransportStarted>().Count().Should().Be(0);
        world.State(u["s"])!.Transporting.Should().BeTrue();
    }

    [TestMethod]
    public void AnOrderFromASourceAtTheTransporterMaximumEndsItsEarlierTransport()
    {
        var (world, u) = Build(
            new TransporterValues(500, 1, 1, 10),
            new Spec("s", 1, 0),
            new Spec("t1", 1, 100, Crew: 10),
            new Spec("t2", 1, 200, Crew: 10)
        );
        world.Transport(u["s"], u["t1"]);
        world.State(u["s"])!.Crew = 10;
        world.Transport(u["s"], u["t2"]).Should().BeTrue();
        world.State(u["s"])!.Transporting.Should().BeFalse();
        Stopped(world.Step(Tick), u["s"]).Should().BeTrue();
    }

    // --- orders ---

    [TestMethod]
    public void AMoveAttackOrStopOrderLeavesTheTransportRunning()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0, Weapon: Weapon()), new Spec("t", 2, 50, Crew: 50));
        var s = world.State(u["s"])!;
        world.Transport(u["s"], u["t"]);
        world.Move(u["s"], 5, 5);
        s.Transporting.Should().BeTrue();
        world.Attack(u["s"], u["t"]).Should().BeTrue();
        s.Transporting.Should().BeTrue();
        world.ClearOrder(u["s"]);
        s.Transporting.Should().BeTrue();
    }

    [TestMethod]
    public void ATransportOrderLeavesTheAttackAndMoveOrdersRunning()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0, Weapon: Weapon()), new Spec("t", 2, 50, Crew: 50));
        var s = world.State(u["s"])!;
        world.Attack(u["s"], u["t"]);
        world.Transport(u["s"], u["t"]);
        s.Order.Should().BeSameAs(world.State(u["t"]));
        world.Move(u["s"], 5, 5);
        world.Transport(u["s"], u["t"]);
        s.PlayerMove.Should().NotBeNull();
    }

    // --- parties in flight ---

    [TestMethod]
    public void APartyInFlightLandsAfterItsSourceIsDestroyedWithTheTeamAndRaceItWasSentWith()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0, Race: Strong), new Spec("t", 2, 100, Crew: 4));
        world.Transport(u["s"], u["t"]);
        world.Step(Tick);
        var s = world.State(u["s"])!;
        s.Dying = true;
        s.DyingRemaining = 0; // the source is gone before the party lands
        Run(world, 1.0);
        var target = world.State(u["t"])!;
        target.Team.Should().Be(1);
        target.Race.Should().BeSameAs(Strong);
    }

    [TestMethod]
    public void APartyInFlightLandsAfterItsSourceIsCapturedWithTheTeamAndRaceItWasSentWith()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0, Race: Strong), new Spec("t", 2, 100, Crew: 4));
        world.Transport(u["s"], u["t"]);
        world.Step(Tick);
        world.ChangeTeam(u["s"], 3, "", Weak);
        Run(world, 1.0);
        var target = world.State(u["t"])!;
        target.Team.Should().Be(1);
        target.Race.Should().BeSameAs(Strong);
    }

    [TestMethod]
    public void AUnitCapturedWhileTransportingSendsItsNextPartyWithTheNewTeamAndRace()
    {
        var (world, u) = Build(
            null,
            new Spec("s", 1, 0, Race: Strong),
            new Spec("t", 2, 100, Crew: 12, Max: 12),
            new Spec("v", 2, 200, Crew: 0)
        );
        world.Transport(u["s"], u["t"]);
        world.Step(Tick);
        world.Transport(u["t"], u["v"]); // t sends in tick 2 (a hostile derelict lands 50 ticks later)
        world.ChangeTeam(u["t"], 3, "", Weak); // t changes team before its party is sent
        Run(world, 1.1);
        var v = world.State(u["v"])!;
        v.Team.Should().Be(3);
        v.Race.Should().BeSameAs(Weak);
    }

    // --- the boarding block ---

    // s (team 1) boards t (team 2, no shields). mate (team 1) and other (team 3) are armed and stand in range of t.
    static (CombatWorld World, Dictionary<string, PlacedObject> Units) Boarding() =>
        Build(
            null,
            new Spec("s", 1, 0),
            new Spec("t", 2, 100, Crew: 100),
            new Spec("mate", 1, 110, Weapon: Weapon(range: 100)),
            new Spec("other", 3, 90, Weapon: Weapon(range: 100))
        );

    static int ShotsAt(IEnumerable<CombatEvent> events, PlacedObject shooter, PlacedObject target) =>
        events.OfType<ShotFired>().Count(e => e.Shot.Shooter.Unit == shooter && e.Shot.Target.Unit == target);

    [TestMethod]
    public void TheBoardingTeamNeitherAutoTargetsTheBoardedUnitNorKeepsAnOlderAttackOrderOnIt()
    {
        var (world, u) = Boarding();
        world.Attack(u["mate"], u["t"]).Should().BeTrue();
        world.Transport(u["s"], u["t"]);
        var events = Run(world, 3);
        ShotsAt(events, u["mate"], u["t"]).Should().Be(0);
        world.State(u["mate"])!.Order.Should().BeNull();
        (ShotsAt(events, u["other"], u["t"]) > 0).Should().BeTrue("a team that is not boarding still shoots it");
    }

    [TestMethod]
    public void StoppingTheTransportDoesNotLiftTheBlock()
    {
        var (world, u) = Boarding();
        world.Transport(u["s"], u["t"]);
        world.Step(Tick);
        world.CancelTransport(u["s"]);
        ShotsAt(Run(world, 3), u["mate"], u["t"]).Should().Be(0);
    }

    [TestMethod]
    public void ANewAttackOrderOnTheUnitLiftsTheBlockForTheTeam()
    {
        var (world, u) = Boarding();
        world.Transport(u["s"], u["t"]);
        world.Step(Tick);
        world.Attack(u["mate"], u["t"]).Should().BeTrue();
        (ShotsAt(Run(world, 3), u["mate"], u["t"]) > 0).Should().BeTrue();
    }

    [TestMethod]
    public void AChangeOfTheUnitsTeamLiftsTheBlock()
    {
        var (world, u) = Boarding();
        world.State(u["other"])!.Destroyed = true; // mate holds no other pick, so only the block can keep it off t
        world.Transport(u["s"], u["t"]);
        world.Step(Tick);
        world.ChangeTeam(u["t"], 4, "", CombatFixtures.Race);
        (ShotsAt(Run(world, 3), u["mate"], u["t"]) > 0).Should().BeTrue();
    }

    // --- the unit history of the transport chain ---

    [TestMethod]
    public void ATransportThatCapturesRecordsTransportBoardingAndOneCaptureUnderTheOrderAndTheSource()
    {
        var (world, u) = Build(
            null,
            new Spec("s", 1, 0, Race: Strong, RaceName: "fed"),
            new Spec("t", 2, 100, Crew: 40, RaceName: "klingon", Weapon: Weapon(range: 10))
        );
        world.Attack(u["t"], u["s"]).Should().BeTrue();
        world.Transport(u["s"], u["t"]);
        Run(world, 8);
        var cause = new Cause(CauseRoot.Transport, "s-1", "s-1");

        var sent = world.History!.ChangesOf("s-1").Where(c => c.Kind == ChangeKind.Transport).ToList();
        var fights = world.History!.ChangesOf("t-1").Where(c => c.Kind == ChangeKind.Boarding).ToList();
        var captures = world.History!.ChangesOf("t-1").Where(c => c.Kind == ChangeKind.Capture).ToList();

        sent.Should().NotBeEmpty();
        sent.Select(c => c.Cause).Should().OnlyContain(c => c == cause);
        sent[0]
            .Fields.Should()
            .ContainSingle(f => f.Field == "crew")
            .Which.Should()
            .Be(new FieldChange("crew", "100", "95"));
        fights.Should().NotBeEmpty();
        fights.Select(c => c.Cause).Should().OnlyContain(c => c == cause);
        captures.Should().ContainSingle().Which.Cause.Should().Be(cause);
        var changed = captures[0].Fields.ToDictionary(f => f.Field);
        changed["team"].Should().Be(new FieldChange("team", "2", "1"));
        changed["race"].Should().Be(new FieldChange("race", "klingon", "fed"));
        changed["crew"].New.Should().Be("5");
        changed["order"].Should().Be(new FieldChange("order", "s-1", "none"));
    }

    [TestMethod]
    public void APartyThatLandsAfterItsSourceWasDestroyedStillNamesTheSourceAndTheOrder()
    {
        var (world, u) = Build(null, new Spec("s", 1, 0, Race: Strong), new Spec("t", 2, 100, Crew: 10));
        world.Transport(u["s"], u["t"]);
        world.Step(Tick); // the party leaves
        world.State(u["s"])!.Destroyed = true;
        Run(world, 1.5);

        world
            .History!.ChangesOf("t-1")
            .Where(c => c.Kind == ChangeKind.Boarding)
            .Should()
            .ContainSingle()
            .Which.Cause.Should()
            .Be(new Cause(CauseRoot.Transport, "s-1", "s-1"));
    }

    [TestMethod]
    public void ABorgPartysCaptureRecordsTheRaceBecomingBorg()
    {
        var (world, u) = Build(
            null,
            new Spec("b", 3, 0, Race: Strong, RaceName: "borg"),
            new Spec("t", 2, 100, Crew: 0, RaceName: "klingon")
        );
        world.Transport(u["b"], u["t"]);
        Run(world, 1.02);

        world
            .History!.ChangesOf("t-1")
            .Single(c => c.Kind == ChangeKind.Capture)
            .Fields.Should()
            .Contain(new FieldChange("race", "klingon", "borg"));
    }

    [TestMethod]
    public void BoardingAUnitOfTheOwnTeamBlocksNothing()
    {
        var (world, u) = Build(
            null,
            new Spec("s", 1, 0),
            new Spec("t", 1, 100, Crew: 10),
            new Spec("foe", 2, 110, Weapon: Weapon(range: 100))
        );
        world.Transport(u["s"], u["t"]);
        (ShotsAt(Run(world, 3), u["foe"], u["t"]) > 0).Should().BeTrue();
        world.State(u["t"])!.BoardedBy.Count.Should().Be(0);
    }
}
