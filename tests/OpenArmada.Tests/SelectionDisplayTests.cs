using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

[TestClass]
public class SelectionDisplayTests
{
    // The fixture race: yellow at or below half the crew, red at or below a quarter.
    static UnitCombatState WithCrew(double crew)
    {
        var state = State(Profile(crew: 100, maximumCrew: 100));
        state.Crew = crew;
        return state;
    }

    // A box from x 100 to 149 (50 pixels wide) and y 200 to 239.
    static readonly ScreenBox Box = new(100, 200, 149, 239);

    static UnitCombatState WithShields(double shields, float maxHealth = 100)
    {
        var state = State(Profile(maxHealth: maxHealth));
        state.Shields = shields;
        return state;
    }

    static ScreenRect Rect(float x, float y, float width, float height) => new(new(x, y), new(width, height));

    [TestMethod]
    public void AtFullShieldsTheBarIsABoxWideGreenFillOverAGrayBackFivePixelsAboveTheBox()
    {
        var bar = SelectionDisplay.ShieldBarOf(Box, WithShields(100), 1)!.Value;
        bar.Back.Should().Be(Rect(100, 195, 50, 4));
        bar.Fill.Should().Be(Rect(100, 195, 50, 4));
        bar.Color.Should().Be(new System.Numerics.Vector3(0, 1, 0));
    }

    [TestMethod]
    public void AtHalfShieldsTheFillIsHalfTheBoxAndHalfRedHalfGreen()
    {
        var bar = SelectionDisplay.ShieldBarOf(Box, WithShields(50), 1)!.Value;
        bar.Fill.Should().Be(Rect(100, 195, 25, 4));
        bar.Color.Should().Be(new System.Numerics.Vector3(0.5f, 0.5f, 0));
    }

    [TestMethod]
    public void AtNoShieldsTheFillIsEmptyAndTheBackStays()
    {
        var bar = SelectionDisplay.ShieldBarOf(Box, WithShields(0), 1)!.Value;
        bar.Back.Should().Be(Rect(100, 195, 50, 4));
        bar.Fill.Size.X.Should().Be(0);
        bar.Color.Should().Be(new System.Numerics.Vector3(1, 0, 0));
    }

    [TestMethod]
    public void ShieldsAboveTheMaximumGiveAFullGreenFill()
    {
        var bar = SelectionDisplay.ShieldBarOf(Box, WithShields(130), 1)!.Value;
        bar.Fill.Size.X.Should().Be(50);
        bar.Color.Should().Be(new System.Numerics.Vector3(0, 1, 0));
    }

    [TestMethod]
    public void AUnitWithoutAShieldMaximumHasNoShieldBar()
    {
        SelectionDisplay.ShieldBarOf(Box, WithShields(0, maxHealth: 0), 1).Should().BeNull();
        SelectionDisplay.ShieldBarOf(Box, WithShields(0, maxHealth: -5), 1).Should().BeNull();
    }

    [TestMethod]
    public void AtDisplayScaleTwoTheBarIsTwiceAsHighAndTwiceAsFarAboveTheBox()
    {
        var bar = SelectionDisplay.ShieldBarOf(Box, WithShields(100), 2)!.Value;
        bar.Back.Should().Be(Rect(100, 190, 50, 8));
    }

    [TestMethod]
    public void TheCrewDotIsSevenPixelsSquareAtTheRightEdgeEightPixelsAboveTheBottom()
    {
        var dot = SelectionDisplay.CrewDotOf(Box, WithCrew(100), 1)!.Value;
        dot.Rect.Should().Be(Rect(149, 231, 7, 7));
        dot.Status.Should().Be(CrewStatus.Green);
    }

    [TestMethod]
    public void TheCrewDotTakesTheCrewStatus()
    {
        SelectionDisplay.CrewDotOf(Box, WithCrew(50), 1)!.Value.Status.Should().Be(CrewStatus.Yellow);
        SelectionDisplay.CrewDotOf(Box, WithCrew(25), 1)!.Value.Status.Should().Be(CrewStatus.Red);
        SelectionDisplay.CrewDotOf(Box, WithCrew(150), 1)!.Value.Status.Should().Be(CrewStatus.Green);
    }

    [TestMethod]
    public void ADerelictUnitShowsAnEmptyBarAndARedDot()
    {
        var state = State(Profile(crew: 0));
        state.Derelict.Should().BeTrue();
        SelectionDisplay.ShieldBarOf(Box, state, 1)!.Value.Fill.Size.X.Should().Be(0);
        SelectionDisplay.CrewDotOf(Box, state, 1)!.Value.Status.Should().Be(CrewStatus.Red);
    }

    [TestMethod]
    public void AtDisplayScaleTwoTheDotIsTwiceAsBigAndTwiceAsHigh()
    {
        SelectionDisplay.CrewDotOf(Box, WithCrew(100), 2)!.Value.Rect.Should().Be(Rect(149, 223, 14, 14));
    }

    static readonly System.Numerics.Vector2 Screen = new(800, 600);

    [TestMethod]
    public void TheScreenBoxIsTheSmallestRectangleAroundTheProjectedCorners()
    {
        System.Numerics.Vector2?[] corners = { new(120, 210), new(100, 239), new(149, 200), new(130, 220) };
        SelectionDisplay.BoxOf(corners, Screen).Should().Be(Box);
    }

    [TestMethod]
    public void AUnitWithACornerBehindTheCameraHasNoScreenBox()
    {
        System.Numerics.Vector2?[] corners = { new(120, 210), null, new(149, 200) };
        SelectionDisplay.BoxOf(corners, Screen).Should().BeNull();
    }

    [TestMethod]
    public void AUnitWhollyOffScreenHasNoScreenBoxAndAUnitPartlyOnScreenHasOne()
    {
        System.Numerics.Vector2?[] right = { new(810, 10), new(900, 50) };
        System.Numerics.Vector2?[] above = { new(10, -90), new(50, -1) };
        System.Numerics.Vector2?[] partly = { new(790, 10), new(900, 50) };
        SelectionDisplay.BoxOf(right, Screen).Should().BeNull();
        SelectionDisplay.BoxOf(above, Screen).Should().BeNull();
        SelectionDisplay.BoxOf(partly, Screen).Should().NotBeNull();
    }

    // Two units of team 1, one of team 2, one of team 0.
    static readonly PlacedObject A1 = Placed("a1", 1, 0);
    static readonly PlacedObject B1 = Placed("b1", 1, 10);
    static readonly PlacedObject C2 = Placed("c2", 2, 20);
    static readonly PlacedObject D0 = Placed("d0", 0, 30);
    static readonly PlacedObject[] Units = { A1, B1, C2, D0 };

    // The teams the world holds: each unit's placed team until a test changes it.
    static readonly Dictionary<PlacedObject, int> Teams = Units.ToDictionary(u => u, u => u.Team);

    static int Team(PlacedObject unit) => Teams[unit];

    static HoverState Hover(PlacedObject? pick, double delta = 0.1, HoverState? from = null) =>
        (from ?? new HoverState()).Step(pick, Units, delta, Team);

    static ShownUnit[] Shown(HoverState hover, params PlacedObject[] selected) =>
        SelectionDisplay.Shown(hover, Units, selected, Team).ToArray();

    [TestMethod]
    public void AUnitWhoseTeamChangedIsAMemberOfItsNewTeam()
    {
        var mover = Placed("m1", 1, 50);
        var units = new[] { A1, C2, mover };
        int Now(PlacedObject u) => u == mover ? 2 : u.Team;
        var hover = new HoverState().Step(C2, units, 0.1, Now);
        hover = hover.Step(C2, units, 0.3, Now);
        hover.Team.Should().Be(2);
        SelectionDisplay
            .Shown(hover, units, Array.Empty<PlacedObject>(), Now)
            .ToArray()
            .Should()
            .Equal(new[] { new ShownUnit(C2, 1, false), new ShownUnit(mover, 0.3, false) });
        var asMover = new HoverState().Step(mover, units, 0.1, Now);
        asMover.Team.Should().Be(2);
    }

    [TestMethod]
    public void WithNoHoveredUnitNoUnitIsShownSelectedOrNot()
    {
        var hover = new HoverState();
        hover.Hovered.Should().BeNull();
        Shown(hover, A1, B1, C2, D0).Length.Should().Be(0);
        Shown(Hover(null), A1, B1, C2, D0).Length.Should().Be(0);
    }

    [TestMethod]
    public void TheHoveredUnitShowsItsBarAtFullOpacityFromTheFirstFrame()
    {
        var shown = Shown(Hover(C2));
        shown.Should().Equal(new[] { new ShownUnit(C2, 1, false) });
    }

    [TestMethod]
    public void TheOtherUnitsOfTheHoveredTeamShowTheirBarsAtTheDisplayFadeEachOnce()
    {
        var hover = Hover(A1, 0.3, Hover(A1));
        hover.Fade.Should().BeApproximately(0.3, 1e-9);
        Shown(hover).Should().Equal(new[] { new ShownUnit(A1, 1, false), new ShownUnit(B1, 0.3, false) });
    }

    [TestMethod]
    public void AHoveredUnitOfTeamZeroShowsOnlyItsOwnBar()
    {
        var zero = Placed("e0", 0, 40);
        var hover = new HoverState().Step(D0, new[] { A1, D0, zero }, 0.1, u => u.Team);
        SelectionDisplay
            .Shown(hover, new[] { A1, D0, zero }, Array.Empty<PlacedObject>(), u => u.Team)
            .ToArray()
            .Should()
            .Equal(new[] { new ShownUnit(D0, 1, false) });
    }

    [TestMethod]
    public void TheFadeStartsAtZeroAndGrowsByEachFramesTimeUpToOne()
    {
        new HoverState().Fade.Should().Be(0);
        var hover = Hover(A1, 0.5);
        hover.Fade.Should().Be(0, "the first hover changes the team and starts the fade over");
        hover = Hover(A1, 0.25, hover);
        hover.Fade.Should().BeApproximately(0.25, 1e-9);
        hover = Hover(A1, 0.5, hover);
        hover.Fade.Should().BeApproximately(0.75, 1e-9);
        hover = Hover(A1, 0.5, hover);
        hover.Fade.Should().Be(1);
    }

    [TestMethod]
    public void TheFadeStartsOverWhenTheHoveredTeamChangesAndKeepsGrowingWithinOneTeam()
    {
        var hover = Hover(A1, 0.4, Hover(A1));
        hover = Hover(B1, 0.2, hover);
        hover.Fade.Should().BeApproximately(0.6, 1e-9);
        hover = Hover(C2, 0.2, hover);
        hover.Fade.Should().Be(0);
        hover.Team.Should().Be(2);
    }

    [TestMethod]
    public void APartAtTheFadeAppearsOnlyAboveHalfAtTwiceTheExcess()
    {
        SelectionDisplay.AlphaOf(0).Should().Be(0);
        SelectionDisplay.AlphaOf(0.5).Should().Be(0);
        SelectionDisplay.AlphaOf(0.75).Should().BeApproximately(0.5f, 1e-6f);
        SelectionDisplay.AlphaOf(1).Should().Be(1);
        SelectionDisplay.AlphaOf(2).Should().Be(1);
        (SelectionDisplay.AlphaOf(0.5001) > 0).Should().BeTrue();
    }

    [TestMethod]
    public void ASelectedUnitAmongTheShownShowsItsDotAndOneOutsideShowsNothing()
    {
        var hover = Hover(A1, 0.3, Hover(A1));
        Shown(hover, A1, B1, C2).Should().Equal(new[] { new ShownUnit(A1, 1, true), new ShownUnit(B1, 0.3, true) });
    }

    [TestMethod]
    public void SelectedUnitsShowNothingWhileAUnitOfAnotherTeamIsHovered()
    {
        Shown(Hover(C2), A1, B1).Should().Equal(new[] { new ShownUnit(C2, 1, false) });
    }

    [TestMethod]
    public void AUnitWithAGameMaximumCrewOfZeroHasNoCrewDot()
    {
        // 0x49afe0: the dot's gate is the game's maximum crew, maximumCrew (crewCost where missing) not 0
        var state = State(Profile() with { DefinedMaximumCrew = 0 });
        SelectionDisplay.CrewDotOf(Box, state, 1).Should().BeNull();
    }

    [TestMethod]
    public void AUnitWithAFractionalMaximumCrewHasACrewDot()
    {
        var state = State(Profile() with { DefinedMaximumCrew = 0.5f });
        SelectionDisplay.CrewDotOf(Box, state, 1).Should().NotBeNull();
    }

    [TestMethod]
    public void AUnitWithoutAShieldMaximumHasACrewDotAndNoShieldBar()
    {
        var state = WithShields(0, maxHealth: 0);
        SelectionDisplay.ShieldBarOf(Box, state, 1).Should().BeNull();
        SelectionDisplay.CrewDotOf(Box, state, 1).Should().NotBeNull();
    }

    [TestMethod]
    public void TheLastHoveredUnitStaysHoveredForTheHoldAfterThePickFindsNone()
    {
        var hover = Hover(A1);
        hover = Hover(null, 0.2, hover);
        hover.Hovered.Should().Be(A1);
        hover = Hover(null, 0.1, hover);
        hover.Hovered.Should().Be(A1);
        hover = Hover(null, 0.1, hover);
        hover.Hovered.Should().BeNull("0.4 s have passed");
        hover.Team.Should().Be(0);
    }

    [TestMethod]
    public void APickOfAnotherUnitHoversItAtOnceAndRestartsTheHold()
    {
        var hover = Hover(null, 0.3, Hover(A1));
        hover = Hover(C2, 0.01, hover);
        hover.Hovered.Should().Be(C2);
        hover = Hover(null, 0.3, hover);
        hover.Hovered.Should().Be(C2);
    }

    [TestMethod]
    public void APickOfTheHeldUnitRestartsTheHold()
    {
        var hover = Hover(null, 0.3, Hover(A1));
        hover = Hover(A1, 0.01, hover);
        hover = Hover(null, 0.3, hover);
        hover.Hovered.Should().Be(A1);
    }

    [TestMethod]
    public void ARemovedUnitEndsTheHoverOnThatFrameAndItsTeamIsNoLongerTheKey()
    {
        var hover = Hover(A1, 0.5, Hover(A1));
        hover = hover.Step(null, new[] { B1, C2, D0 }, 0.01, Team);
        hover.Hovered.Should().BeNull();
        hover.Team.Should().Be(0);
        hover.Fade.Should().Be(0);
        SelectionDisplay.Shown(hover, new[] { B1, C2, D0 }, new[] { B1 }, Team).Count().Should().Be(0);
    }

    [TestMethod]
    public void APlayRunHoversThePlayPointerInsideTheViewport()
    {
        var viewport = new System.Numerics.Vector2(800, 600);
        var pointer = new System.Numerics.Vector2(10, 20);
        SelectionDisplay.PlayHoverPoint(pointer, viewport).Should().Be(pointer);
        SelectionDisplay.PlayHoverPoint(null, viewport).Should().BeNull("no mouse step yet, or the pointer left");
    }

    [TestMethod]
    [DataRow(0f, 300f)]
    [DataRow(400f, 0f)]
    [DataRow(0.5f, 300f)]
    [DataRow(400f, 0.5f)]
    [DataRow(799f, 300f)]
    [DataRow(400f, 599f)]
    [DataRow(-5f, 300f)]
    [DataRow(900f, 300f)]
    [DataRow(400f, 650f)]
    public void APlayPointerOnOrPastAViewportEdgeHoversNothing(float x, float y)
    {
        var viewport = new System.Numerics.Vector2(800, 600);
        SelectionDisplay.PlayHoverPoint(new System.Numerics.Vector2(x, y), viewport).Should().BeNull();
    }

    [TestMethod]
    public void TheCursorHoversOnlyInsideTheWindowOfARunWithAMouse()
    {
        var mouse = new System.Numerics.Vector2(10, 20);
        SelectionDisplay.HoverPoint(mouse, mouseInWindow: true, confined: false, hasMouse: true).Should().Be(mouse);
        SelectionDisplay.HoverPoint(mouse, mouseInWindow: false, confined: false, hasMouse: true).Should().BeNull();
        SelectionDisplay.HoverPoint(mouse, mouseInWindow: true, confined: false, hasMouse: false).Should().BeNull();
    }

    [TestMethod]
    public void AConfinedCursorHoversAfterTheWindowReportsTheMouseExited()
    {
        // The same rule as the edge scroll: on macOS a confined cursor on the right or bottom boundary lies
        // outside the view's tracking area, and a focused launch with the cursor outside confines it unreported.
        var mouse = new System.Numerics.Vector2(800, 300);
        SelectionDisplay.HoverPoint(mouse, mouseInWindow: false, confined: true, hasMouse: true).Should().Be(mouse);
    }

    [TestMethod]
    public void TheCrewStatusIsGreenAboveTheYellowLevelYellowAtItAndRedAtTheRedLevel()
    {
        CombatRules.CrewStatusOf(WithCrew(51)).Should().Be(CrewStatus.Green);
        CombatRules.CrewStatusOf(WithCrew(50)).Should().Be(CrewStatus.Yellow);
        CombatRules.CrewStatusOf(WithCrew(26)).Should().Be(CrewStatus.Yellow);
        CombatRules.CrewStatusOf(WithCrew(25)).Should().Be(CrewStatus.Red);
        CombatRules.CrewStatusOf(WithCrew(0)).Should().Be(CrewStatus.Red);
        CombatRules.CrewStatusOf(WithCrew(150)).Should().Be(CrewStatus.Green);
    }
}
