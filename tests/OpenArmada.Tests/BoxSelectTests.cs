using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

// Box selection over projected screen points (INV-0001: points built in code).
[TestClass]
public class BoxSelectTests
{
    static readonly (string, Vector2, bool)[] Entries =
    {
        ("in", new Vector2(50, 50), true),
        ("edge", new Vector2(100, 100), true),
        ("out", new Vector2(150, 50), true),
        ("behind", new Vector2(60, 60), false),
    };

    static string[] Select(Vector2 from, Vector2 to) => BoxSelect.Inside(Entries, from, to).ToArray();

    [TestMethod]
    public void TheBoxTakesTheUnitsInsideItInFrontOfTheCamera() =>
        Select(new Vector2(0, 0), new Vector2(100, 100)).Should().Equal(new[] { "in", "edge" });

    [TestMethod]
    public void EveryDragDirectionSelectsTheSameUnits()
    {
        var expected = Select(new Vector2(0, 0), new Vector2(100, 100));
        Select(new Vector2(100, 100), new Vector2(0, 0)).Should().Equal(expected);
        Select(new Vector2(100, 0), new Vector2(0, 100)).Should().Equal(expected);
        Select(new Vector2(0, 100), new Vector2(100, 0)).Should().Equal(expected);
    }

    [TestMethod]
    public void ADragOfTwoPixelsIsAClickAndOneOfTwentyIsNot()
    {
        BoxSelect.IsClick(new Vector2(10, 10), new Vector2(12, 10)).Should().BeTrue();
        BoxSelect.IsClick(new Vector2(10, 10), new Vector2(30, 10)).Should().BeFalse();
    }

    static string? Nearest(params (string, float?, bool, bool, float?)[] entries) => BoxSelect.Nearest(entries);

    [TestMethod]
    public void TheNearestBoxTheRayEntersIsTheHit() =>
        Nearest(("far", 9f, true, false, null), ("near", 3f, false, false, null), ("miss", null, true, false, null))
            .Should()
            .Be("near");

    [TestMethod]
    public void AUnitWhoseBoxHoldsTheCameraTakesNoClick() =>
        Nearest(("unit", 0f, true, true, 1f), ("behind", 5f, true, false, null)).Should().Be("behind");

    [TestMethod]
    public void APlanetWhoseBoxHoldsTheCameraAndWhoseSphereTheRayEntersBlocksTheUnitBehindIt() =>
        Nearest(("planet", 0f, false, true, 2f), ("behind", 5f, true, false, null)).Should().Be("planet");

    [TestMethod]
    public void AUnitBetweenTheCameraAndThePlanetSurfaceIsPicked() =>
        Nearest(("planet", 0f, false, true, 8f), ("unit", 3f, true, false, null)).Should().Be("unit");

    [TestMethod]
    public void APlanetWhoseBoxHoldsTheCameraAndWhoseSphereTheRayMissesBlocksNothing() =>
        Nearest(("planet", 0f, false, true, null), ("behind", 5f, true, false, null)).Should().Be("behind");

    [TestMethod]
    public void ASphereHoldingTheCameraHasNoEntryDistanceSoItBlocksNothing() =>
        BoxSelect.SphereEntry(Vector3.Zero, 10f, new Vector3(1, 0, 0), Vector3.UnitX).Should().BeNull();

    [TestMethod]
    public void ASphereAheadOfTheCameraIsEnteredAtItsNearSurface() =>
        BoxSelect.SphereEntry(new Vector3(10, 0, 0), 2f, Vector3.Zero, Vector3.UnitX).Should().Be(8f);

    [TestMethod]
    public void ASphereBehindTheCameraOrOffTheRayIsNotEntered()
    {
        BoxSelect.SphereEntry(new Vector3(-10, 0, 0), 2f, Vector3.Zero, Vector3.UnitX).Should().BeNull();
        BoxSelect.SphereEntry(new Vector3(10, 5, 0), 2f, Vector3.Zero, Vector3.UnitX).Should().BeNull();
    }

    [TestMethod]
    public void ADragOfThreePixelsIsAClickAndOneOfFourIsABox()
    {
        BoxSelect.IsClick(new Vector2(10, 10), new Vector2(13, 13)).Should().BeTrue();
        BoxSelect.IsClick(new Vector2(10, 10), new Vector2(14, 10)).Should().BeFalse();
        BoxSelect.IsClick(new Vector2(10, 10), new Vector2(10, 6)).Should().BeFalse();
    }
}
