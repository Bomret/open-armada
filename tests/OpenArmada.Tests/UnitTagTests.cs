using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

[TestClass]
public class UnitTagTests
{
    static CombatWorld WorldOf(params (PlacedObject Unit, string Definition)[] units) =>
        new(
            new UnitPoses(units.Select(u => u.Unit).Distinct()),
            units.Select(u => new CombatUnit
            {
                Unit = u.Unit,
                Profile = Profile(),
                DefinitionName = u.Definition,
                Radius = 0,
                Mobile = false,
            }),
            1,
            () => 0,
            (_, _, pose) => pose.Position
        );

    [TestMethod]
    public void TagsCountPerDefinitionFromOneInPlanOrderInLowerCase()
    {
        var k1 = Placed("a", 1, 0);
        var k2 = Placed("b", 1, 10);
        var f1 = Placed("c", 2, 20);
        var world = WorldOf((k1, "Kvorcha.odf"), (k2, "kvorcha.odf"), (f1, "fdestroy.odf"));

        world.Units.Select(s => s.Tag).Should().Equal("kvorcha-1", "kvorcha-2", "fdestroy-1");
    }

    [TestMethod]
    public void AReplacedPlacedObjectTakesNoExtraCount()
    {
        var first = Placed("a", 1, 0);
        var other = Placed("b", 1, 10);
        var world = WorldOf((first, "kvorcha.odf"), (first, "kvorcha.odf"), (other, "kvorcha.odf"));

        world.Units.Select(s => s.Tag).Should().Equal("kvorcha-1", "kvorcha-2");
    }

    [TestMethod]
    public void ATagStaysOnTheStateAfterTheUnitIsRemoved()
    {
        var a = Placed("a", 1, 0);
        var world = WorldOf((a, "kvorcha.odf"));
        var state = world.State(a)!;
        state.Dying = true;
        state.DyingRemaining = 0;
        world.Step(0.1);

        world.State(a).Should().BeNull();
        state.Tag.Should().Be("kvorcha-1");
    }

    [TestMethod]
    public void ALabelThatStartsWithAtIsPrintedQuotedAndAddressesNoUnit()
    {
        var a = Placed("@alpha", 1, 0);
        var names = new UnitNames([a], WorldOf((a, "kvorcha.odf")).Tags());

        names.Name(a).Should().Be("\"@alpha\"");
        names.Resolve("@alpha").Problem.Should().Be("unknown unit tag '@alpha'");
    }

    [TestMethod]
    public void TwoLabelsThatStartWithAtArePrintedQuotedAndAddressNoUnitByLabel()
    {
        var a1 = Placed("@a", 1, 0);
        var a2 = Placed("@a", 1, 10);
        var names = new UnitNames([a1, a2], WorldOf((a1, "kvorcha.odf"), (a2, "kvorcha.odf")).Tags());

        names.Name(a1).Should().Be("\"@a#1\"");
        names.Name(a2).Should().Be("\"@a#2\"");
        names.Resolve("@a#1").Problem.Should().Be("unknown unit tag '@a#1'");
        names.Resolve("@kvorcha-1").Unit.Should().BeSameAs(a1);
        names.Resolve("@kvorcha-2").Unit.Should().BeSameAs(a2);
    }

    [TestMethod]
    public void AtTagResolvesWithoutRegardToCase()
    {
        var k1 = Placed("a", 1, 0);
        var k2 = Placed("b", 1, 10);
        var names = new UnitNames([k1, k2], WorldOf((k1, "kvorcha.odf"), (k2, "kvorcha.odf")).Tags());

        names.Resolve("@KVORCHA-2").Unit.Should().BeSameAs(k2);
    }

    [TestMethod]
    public void AnUnknownTagIsAProblemNamingTheTag()
    {
        var k1 = Placed("a", 1, 0);
        var names = new UnitNames([k1], WorldOf((k1, "kvorcha.odf")).Tags());

        names.Resolve("@kvorcha-9").Should().Be(((PlacedObject?)null, "unknown unit tag '@kvorcha-9'"));
    }

    [TestMethod]
    public void AtNameNeverResolvesToALayoutLabel()
    {
        var k1 = Placed("kvorcha-1", 1, 0);
        var names = new UnitNames([k1]);

        names.Resolve("@kvorcha-1").Problem.Should().Be("unknown unit tag '@kvorcha-1'");
    }

    [TestMethod]
    public void ExpectAcceptsATagForTheUnitAndForTheTargetValue()
    {
        var k1 = Placed("a", 1, 0);
        var f1 = Placed("b", 2, 10);
        var world = WorldOf((k1, "kvorcha.odf"), (f1, "fdestroy.odf"));
        var names = new UnitNames([k1, f1], world.Tags());
        var play = new PlayState(names, new UnitPoses([k1, f1]).Pose, world.Units.ToList());
        world.State(k1)!.Target = world.State(f1);

        play.Expect(Expect("@kvorcha-1 target = @fdestroy-1")).Should().BeNull();
    }

    [TestMethod]
    public void ARemovedUnitsTagStillResolvesInADestroyedExpectation()
    {
        var k1 = Placed("a", 1, 0);
        var world = WorldOf((k1, "kvorcha.odf"));
        var play = new PlayState(new UnitNames([k1], world.Tags()), new UnitPoses([k1]).Pose, world.Units.ToList());
        world.State(k1)!.Destroyed = true;

        play.Expect(Expect("@kvorcha-1 destroyed = true")).Should().BeNull();
    }

    [TestMethod]
    public void SelectingAnUnknownTagIsAProblemNamingTheScriptAndLineAndTheRunFails()
    {
        // The driver quits with 1 when Problems is not empty (PlayDriver); the executor resolves like PlayInput.Aim.
        // The pick check a tagged step then goes through is pinned by PlayTargetTests and PlayPointerTests.
        var k1 = Placed("a", 1, 0);
        var world = WorldOf((k1, "kvorcha.odf"));
        var play = new PlayState(new UnitNames([k1], world.Tags()), new UnitPoses([k1]).Pose, world.Units.ToList());
        var run = new PlayRun(PlayScript.Parse("leave\nselect @kvorcha-9\n", "x.play"), play, "unused", step =>
            step is SelectStep select ? play.Resolve(select.Unit).Problem : null
        );

        run.Advance(0);

        run.Finished.Should().BeTrue();
        run.Problems.ToArray().Should().Equal(new[] { "x.play line 2: unknown unit tag '@kvorcha-9'" });
    }

    static ExpectStep Expect(string rest) => (ExpectStep)PlayScript.Parse($"expect {rest}", "x.play").Steps.Single();
}
