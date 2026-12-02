using System;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

[TestClass]
public class DamageNodesTests
{
    static Sod.Node Node(string name, string parent) => new() { Name = name, Parent = parent };

    static Sod Model(params Sod.Node[] nodes) => new() { Version = 1.8f, Nodes = nodes };

    // A ship model with a crew chain of six nodes and one node per system, as the stock models name them.
    static Sod Ship(string shieldNode = "shields") =>
        Model(
            Node("root", ""),
            Node("damage", "root"),
            Node("borg", "damage"),
            Node("borgfire", "borg"),
            Node("crew", "damage"),
            Node("crew1", "crew"),
            Node("crew2", "crew1"),
            Node("crew3", "crew2"),
            Node("crew4", "crew3"),
            Node("crew5", "crew4"),
            Node("target", "damage"),
            Node("fire", "target"),
            Node("engines", "damage"),
            Node("life", "damage"),
            Node("sensors", "damage"),
            Node(shieldNode, "damage")
        );

    // A unit of 100 maximum crew in the fixtures' race, whose crewYellowStatus is 0.5.
    static UnitCombatState Unit(float crewPercent = 100, RaceValues? race = null)
    {
        var state = State(
            Profile(
                crew: 100,
                maximumCrew: 100,
                race: race,
                systems:
                [
                    Sys(SystemNames.Engines),
                    Sys(SystemNames.LifeSupport),
                    Sys(SystemNames.Weapons),
                    Sys(SystemNames.ShieldGenerator),
                    Sys(SystemNames.Sensors),
                ]
            )
        );
        state.Crew = crewPercent;

        return state;
    }

    static void Destroy(UnitCombatState unit, string system) => unit.Systems[system].Destroyed = true;

    [TestMethod]
    public void AnUndamagedShipWithFullCrewShowsNoDamageNode() =>
        DamageNodes.Showing(Ship(), Unit()).Count.Should().Be(0);

    [TestMethod]
    public void TheCrewNodeShowsBelowTheYellowStatusAndEachNextNodeAtEveryFifthOfItsRatio()
    {
        // crew/maximum/yellow: 35% over 0.5 is 0.7, below 1.0 and 0.8, not below 0.6
        DamageNodes.Showing(Ship(), Unit(35)).ToArray().Should().Equal(new[] { "crew", "crew1" });
        // 45% over 0.5 is 0.9: only the first node
        DamageNodes.Showing(Ship(), Unit(45)).ToArray().Should().Equal(new[] { "crew" });
    }

    [TestMethod]
    public void AtTheYellowStatusAndAboveNoCrewNodeShows() =>
        DamageNodes.Showing(Ship(), Unit(50)).Count.Should().Be(0);

    [TestMethod]
    public void NoMoreThanFiveCrewNodesShowHoweverLowTheCrew()
    {
        // 5% over 0.5 is 0.1: thresholds 1.0, 0.8, 0.6, 0.4, 0.2 hold, so five nodes show and the sixth never
        DamageNodes
            .Showing(Ship(), Unit(5))
            .ToArray()
            .Should()
            .Equal(new[] { "crew", "crew1", "crew2", "crew3", "crew4" });
        DamageNodes.Showing(Ship(), Unit(0)).Count.Should().Be(5);
    }

    [TestMethod]
    public void RecrewingAboveAThresholdHidesThatCrewNodeAgain()
    {
        var unit = Unit(35);
        DamageNodes.Showing(Ship(), unit).Count.Should().Be(2);

        unit.Crew = 45;

        DamageNodes.Showing(Ship(), unit).ToArray().Should().Equal(new[] { "crew" });
    }

    [TestMethod]
    public void ADestroyedWeaponsSystemShowsTheTargetSubtreeUntilItIsRepaired()
    {
        var unit = Unit();
        Destroy(unit, SystemNames.Weapons);
        DamageNodes.Showing(Ship(), unit).ToArray().Should().Equal(new[] { "target", "fire" });

        unit.Systems[SystemNames.Weapons].Destroyed = false;

        DamageNodes.Showing(Ship(), unit).Count.Should().Be(0);
    }

    [TestMethod]
    public void EachSystemShowsItsOwnNode()
    {
        foreach (
            var (system, node) in new[]
            {
                (SystemNames.Engines, "engines"),
                (SystemNames.LifeSupport, "life"),
                (SystemNames.Sensors, "sensors"),
                (SystemNames.ShieldGenerator, "shields"),
            }
        )
        {
            var unit = Unit();
            Destroy(unit, system);

            DamageNodes.Showing(Ship(), unit).ToArray().Should().Equal(new[] { node }, system);
        }
    }

    [TestMethod]
    public void ANodeNamedShieldIsNotTheShieldGeneratorNode()
    {
        var unit = Unit();
        Destroy(unit, SystemNames.ShieldGenerator);

        DamageNodes.Showing(Ship("shield"), unit).Count.Should().Be(0);
    }

    [TestMethod]
    public void NamesMatchWholeAndIgnoreCase()
    {
        var model = Model(
            Node("root", ""),
            Node("Damage", "root"),
            Node("ENGINES", "Damage"),
            Node("engines2", "Damage")
        );
        var unit = Unit();
        Destroy(unit, SystemNames.Engines);

        DamageNodes.Showing(model, unit).ToArray().Should().Equal(new[] { "ENGINES" });
    }

    [TestMethod]
    public void AModelWithoutADamageGroupShowsNothing()
    {
        var unit = Unit(0);
        Destroy(unit, SystemNames.Engines);

        DamageNodes.Showing(Model(Node("root", ""), Node("crew", "root")), unit).Count.Should().Be(0);
        DamageNodes.Showing(null, unit).Count.Should().Be(0);
    }

    [TestMethod]
    public void AModelWithoutACrewNodeShowsOnlyItsSystemNodes()
    {
        var model = Model(Node("root", ""), Node("damage", "root"), Node("engines", "damage"));
        var unit = Unit(0);
        Destroy(unit, SystemNames.Engines);

        DamageNodes.Showing(model, unit).ToArray().Should().Equal(new[] { "engines" });
    }

    [TestMethod]
    public void ARaceWithACrewYellowStatusOfZeroOrLessShowsNoCrewNode()
    {
        foreach (var yellow in new[] { 0f, -0.5f })
        {
            var race = Race with { CrewYellowStatus = yellow };

            DamageNodes.Showing(Ship(), Unit(0, race)).Count.Should().Be(0, $"{yellow}");
        }
    }

    [TestMethod]
    public void AUnitWhoseMaximumCrewResolvesToZeroShowsNoCrewNode()
    {
        // 0x467803: a maximum crew of 0 (explicit, or from a crewCost of 0 with no maximumCrew) makes the numerator 1,
        // so r is 1 / crewYellowStatus (2 here), never below 1. The crew pool runs on the stand-in; it can be empty
        // and still show no node.
        var crewless = State(Unit().Profile with { CrewCost = 1, MaximumCrew = 1, DefinedMaximumCrew = 0 });
        crewless.Crew = 0;

        DamageNodes.Showing(Ship(), crewless).Count.Should().Be(0);
    }

    [TestMethod]
    public void ADerelictWithAMaximumCrewStillShowsByCrewOverMaximumCrew()
    {
        var unit = Unit(0);
        unit.Derelict = true;

        DamageNodes.Showing(Ship(), unit).Count.Should().Be(5);
    }

    [TestMethod]
    public void AChainThatLoopsStopsAtTheFirstRepeat()
    {
        // crew -> crew1 -> a second node named crew, whose first child by name is crew1 again
        var model = Model(
            Node("root", ""),
            Node("damage", "root"),
            Node("crew", "damage"),
            Node("crew1", "crew"),
            Node("crew", "crew1")
        );

        DamageNodes.Showing(model, Unit(0)).ToArray().Should().Equal(new[] { "crew", "crew1", "crew" });
    }

    [TestMethod]
    public void ANodeIsTheChildOfTheFirstNodeOfItsParentNameOnlyAsTheBuilderHangsIt()
    {
        // `kid` names "dup", and the first node named dup sits under `target`: the builder hangs kid there, so the
        // second dup, under the destroyed engines, shows without it.
        var model = Model(
            Node("root", ""),
            Node("damage", "root"),
            Node("target", "damage"),
            Node("dup", "target"),
            Node("engines", "damage"),
            Node("dup", "engines"),
            Node("kid", "dup")
        );
        var unit = Unit();
        Destroy(unit, SystemNames.Engines);

        DamageNodes.Showing(model, unit).ToArray().Should().Equal(new[] { "engines", "dup" });
    }

    [TestMethod]
    public void TheBorgNodeNeverShowsEvenWithEverySystemDestroyedAndNoCrew()
    {
        var unit = Unit(0);
        foreach (var system in unit.Systems.Keys)
        {
            Destroy(unit, system);
        }

        var showing = DamageNodes.Showing(Ship(), unit).ToArray();

        (showing.Length > 5).Should().BeTrue("the other nodes show");
        showing.Should().NotContain("borg");
        showing.Should().NotContain("borgfire");
    }

    [TestMethod]
    public void TwoNodesOfOneNameUnderDifferentSystemNodesAreToldApart()
    {
        var targetFire = Node("fire", "target");
        var engineFire = Node("fire", "engines");
        var model = Model(
            Node("root", ""),
            Node("damage", "root"),
            Node("target", "damage"),
            targetFire,
            Node("engines", "damage"),
            engineFire
        );
        var unit = Unit();
        Destroy(unit, SystemNames.Weapons);

        var showing = DamageNodes.ShowingNodes(model, unit);

        showing.Contains(targetFire).Should().BeTrue();
        showing.Contains(engineFire).Should().BeFalse();
    }

    [TestMethod]
    public void TheDecisionIsTheSameOnEveryCall() =>
        DamageNodes.Showing(Ship(), Unit(5)).ToArray().Should().Equal(DamageNodes.Showing(Ship(), Unit(5)).ToArray());

    [TestMethod]
    public void TheBorgSubtreeShowsOnlyForABorgShip()
    {
        DamageNodes
            .ShowingNodes(Ship(), 1, _ => false, borg: true)
            .Select(n => n.Name)
            .ToArray()
            .Should()
            .Equal(new[] { "borg", "borgfire" });
        DamageNodes.ShowingNodes(Ship(), 1, _ => false, borg: false).Count.Should().Be(0);
    }

    [TestMethod]
    public void TheBorgSubtreeShowsWhileTheUnitsCurrentRaceIsBorg()
    {
        var unit = State(Profile(raceName: "klingon"));
        var shown = () => DamageNodes.ShowingNodes(Ship(), unit).Select(n => n.Name).ToArray();
        shown().Should().Equal(Array.Empty<string>(), "a non-Borg unit");
        unit.RaceName = "borg";
        shown().Should().Equal(new[] { "borg", "borgfire" }, "assimilated");
        unit.RaceName = "fed";
        shown().Should().Equal(Array.Empty<string>(), "recaptured");
        DamageNodes.ShowingNodes(Model(Node("root", "")), State(Profile(raceName: "borg"))).Count.Should().Be(0);
    }

    [TestMethod]
    public void AUnitDefinedAsBorgShowsTheBorgSubtreeFromTheStart() =>
        DamageNodes.ShowingNodes(Ship(), State(Profile(raceName: "borg"))).Count.Should().Be(2);

    [TestMethod]
    public void ACrewRatioOfInfinityShowsNoCrewNode() =>
        DamageNodes.ShowingNodes(Ship(), double.PositiveInfinity, _ => false, false).Count.Should().Be(0);

    [TestMethod]
    public void EachCrewStageRatioShowsThatManyNodesBelowTheCrewNode()
    {
        DamageNodes.ShowingNodes(Ship(), DamageNodes.CrewRatioShowing(0), _ => false, false).Count.Should().Be(0);
        for (var stages = 1; stages <= 4; stages++)
        {
            var shown = DamageNodes.ShowingNodes(Ship(), DamageNodes.CrewRatioShowing(stages), _ => false, false);

            shown.Count.Should().Be(stages + 1, $"{stages}");
        }
    }

    [TestMethod]
    public void TheArtNamesTheCrewStagesAnyRatioShowsAndTheNodesThatHoldArt()
    {
        var art = DamageNodes.Art(Ship(), n => n.Parent != "damage");

        art.CrewStages.Should().Be(4);
        art.Systems.ToArray().Should().Equal(new[] { SystemNames.Weapons });
        art.Borg.Should().BeTrue();
    }

    [TestMethod]
    public void AShortCrewChainHasFewerStages() =>
        DamageNodes
            .Art(
                Model(Node("root", ""), Node("damage", "root"), Node("crew", "damage"), Node("crew1", "crew")),
                _ => true
            )
            .CrewStages.Should()
            .Be(1);

    [TestMethod]
    public void AModelWithoutADamageGroupHasNoArt()
    {
        var art = DamageNodes.Art(Model(Node("root", "")), _ => true);

        art.CrewStages.Should().Be(0);
        art.Systems.Count.Should().Be(0);
        art.Borg.Should().BeFalse();
    }

    [TestMethod]
    public void OnlyPartsThatDrawCount()
    {
        // Only crew2 and fire draw: two crew stages reach it, the weapons node holds it, and the borg subtree draws none.
        var art = DamageNodes.Art(Ship(), n => n.Name is "crew2" or "fire");

        art.CrewStages.Should().Be(2);
        art.Systems.ToArray().Should().Equal(new[] { SystemNames.Weapons });
        art.Borg.Should().BeFalse();
    }

    [TestMethod]
    public void ACrewNodeBeyondTheShownStagesDoesNotCount() =>
        DamageNodes.Art(Ship(), n => n.Name == "crew5").CrewStages.Should().Be(0);
}
