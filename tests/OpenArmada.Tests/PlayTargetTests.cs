using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

[TestClass]
public class PlayTargetTests
{
    static readonly Vector2 Screen = new(1280, 720);

    [TestMethod]
    public void AProjectedPointInsideTheViewportIsTheTarget()
    {
        var (point, problem) = PlayTarget.Of("a", new Vector2(640, 360), false, Screen);

        point.Should().Be(new Vector2(640, 360));
        problem.Should().BeNull();
    }

    [TestMethod]
    [DataRow(-1f, 100f)]
    [DataRow(1280f, 100f)]
    [DataRow(100f, -0.5f)]
    [DataRow(100f, 720f)]
    public void AnOffScreenPointIsAProblemNamingTheUnit(float x, float y)
    {
        var (point, problem) = PlayTarget.Of("a", new Vector2(x, y), false, Screen);

        point.Should().BeNull();
        problem.Should().Be("'a' is off screen");
    }

    [TestMethod]
    public void APointBehindTheCameraIsAProblemWhereverItProjects()
    {
        var (point, problem) = PlayTarget.Of("a", new Vector2(640, 360), true, Screen);

        point.Should().BeNull();
        problem.Should().Be("'a' is behind the camera");
    }

    [TestMethod]
    [DataRow(0f, 100f)]
    [DataRow(0.5f, 100f)]
    [DataRow(1279f, 100f)]
    [DataRow(100f, 0f)]
    [DataRow(100f, 719f)]
    public void AHoverOnAViewportEdgePixelIsAProblemNamingTheUnit(float x, float y)
    {
        PlayTarget.HoverProblem("a", new Vector2(x, y), Screen).Should().Be("'a' lies on the viewport edge");
    }

    [TestMethod]
    public void AHoverOffTheViewportEdgesIsNoProblem()
    {
        PlayTarget.HoverProblem("a", new Vector2(1, 718), Screen).Should().BeNull();
    }

    [TestMethod]
    public void APickOfAnotherObjectIsAProblemNamingBoth()
    {
        PlayTarget.PickProblem("a", "a").Should().BeNull();
        PlayTarget.PickProblem("a", "b").Should().Be("the click on 'a' would pick 'b'");
        PlayTarget.PickProblem("a", null).Should().Be("the click on 'a' would pick no unit");
    }

    [TestMethod]
    public void AClickOnAUnitTagPicksTheUnitWhoseNameItResolvesTo()
    {
        PlayTarget.PickProblem("@kvorcha-2", "kvorcha#2", "kvorcha#2").Should().BeNull();
        PlayTarget
            .PickProblem("@kvorcha-2", "kvorcha#1", "kvorcha#2")
            .Should()
            .Be("the click on '@kvorcha-2' would pick 'kvorcha#1'");
    }

    [TestMethod]
    public void AnAttackNeedsASelectionAndAUnitHostileToEveryUnitOfIt()
    {
        PlayTarget.AttackProblem("a", [true, true]).Should().BeNull();
        PlayTarget.AttackProblem("a", []).Should().Be("no unit is selected to attack 'a'");
        PlayTarget.AttackProblem("a", [true, false]).Should().Be("'a' is not hostile to every selected unit");
    }

    [TestMethod]
    public void ATransportNeedsASelectionWithAUnitThatTakesTheOrder()
    {
        PlayTarget.TransportProblem("a", [true, false]).Should().BeNull();
        PlayTarget.TransportProblem("a", []).Should().Be("no unit is selected to transport to 'a'");
        PlayTarget
            .TransportProblem("a", [false, false])
            .Should()
            .Be("no selected unit can take a transport order on 'a'");
    }

    [TestMethod]
    public void ATransportStepFailsOnAnUnboundChordAndOnASelectionOfOnlyTransportingUnits()
    {
        PlayTarget.TransportChordProblem(true).Should().BeNull();
        PlayTarget.TransportChordProblem(false)!.Should().Contain("the transport chord is unbound");
        PlayTarget.TransportProblem("a", [true, true], [false, false]).Should().BeNull();
        PlayTarget.TransportProblem("a", [false, true], [true, false]).Should().BeNull();
        PlayTarget
            .TransportProblem("a", [false, false], [true, true])
            .Should()
            .Be("every selected unit is transporting: the transport chord would cancel them, not wait for 'a'");
        PlayTarget.TransportProblem("a", [], []).Should().Be("no unit is selected to transport to 'a'");
    }

    [TestMethod]
    public void ATransportingSelectedUnitIsNoTakerSoAMixedSelectionWhereOnlyItCouldTakeTheOrderFails()
    {
        var idleTooSmall = CombatFixtures.State(CombatFixtures.Profile(crew: 5));
        var transporting = CombatFixtures.State(CombatFixtures.Profile(crew: 100));
        transporting.Transporting = true;
        var target = CombatFixtures.State(CombatFixtures.Profile(), team: 2);

        var (takes, flags) = PlayTarget.TransportSelection([idleTooSmall, transporting], target);

        takes.Should().Equal(new[] { false, false });
        flags.Should().Equal(new[] { false, true });
        PlayTarget
            .TransportProblem("a", takes, flags)
            .Should()
            .Be("no selected unit can take a transport order on 'a'");
    }

    [TestMethod]
    public void AnIdleUnitThatCanTransportTakesTheOrderAndAUnitTheWorldLostTakesNone()
    {
        var idle = CombatFixtures.State(CombatFixtures.Profile(crew: 100));
        var target = CombatFixtures.State(CombatFixtures.Profile(), team: 2);
        target.Shields = 0; // the order refuses a hostile whose shields are up

        var (takes, flags) = PlayTarget.TransportSelection([idle, null], target);

        takes.Should().Equal(new[] { true, false });
        flags.Should().Equal(new[] { false, false });
        PlayTarget.TransportSelection([idle], null).Takes.Should().Equal(new[] { false });
    }

    [TestMethod]
    public void ACropReachesHalfTheBoxsLongerSidePastEachEdgeRoundedOutward()
    {
        // a box 40 wide and 20 high pads by 20 on each side
        var crop = PlayTarget.CropOf(new ScreenBox(100.5f, 200.5f, 140.5f, 220.5f), Screen);

        crop.Should().Be(new CropRect(80, 180, 81, 61));
    }

    [TestMethod]
    public void ACropIsClippedToTheViewport()
    {
        var crop = PlayTarget.CropOf(new ScreenBox(-30, 700, 10, 740), Screen);

        crop.Should().Be(new CropRect(0, 680, 31, 40));
    }

    [TestMethod]
    public void ACropOfAOnePixelBoxIsOnePixel() =>
        PlayTarget.CropOf(new ScreenBox(5, 6, 5, 6), Screen).Should().Be(new CropRect(5, 6, 1, 1));

    [TestMethod]
    public void ACropOfABoxFarPastTheViewportIsTheWholeViewport() =>
        // a corner just in front of the camera projects to a coordinate no int holds
        PlayTarget.CropOf(new ScreenBox(0, 0, 1e12f, 10), Screen).Should().Be(new CropRect(0, 0, 1280, 720));

    [TestMethod]
    public void AScaledCropUpToTheImageLimitOnASideIsNoProblem()
    {
        PlayTarget.ScaleProblem(new CropRect(0, 0, 500, 500), 32).Should().BeNull();
        PlayTarget.ScaleProblem(new CropRect(0, 0, 1, 16384), 1).Should().BeNull();
    }

    [TestMethod]
    public void AScaledCropPastTheImageLimitOnASideIsAProblem()
    {
        PlayTarget
            .ScaleProblem(new CropRect(0, 0, 500, 400), 33)
            .Should()
            .Be("the crop of 500x400 pixels at scale 33 is 16500x13200, more than 16384 on a side");
        PlayTarget
            .ScaleProblem(new CropRect(0, 0, 2, 2), int.MaxValue)
            .Should()
            .Be("the crop of 2x2 pixels at scale 2147483647 is 4294967294x4294967294, more than 16384 on a side");
    }
}
