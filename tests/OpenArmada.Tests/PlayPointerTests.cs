using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

[TestClass]
public class PlayPointerTests
{
    static readonly Vector2 Screen = new(1280, 720);

    [TestMethod]
    public void ThePointerIsOutsideBeforeTheFirstMouseEvent() => new PlayPointer().At.Should().BeNull();

    [TestMethod]
    public void AMouseEventMovesThePointerToWhereItLands()
    {
        var pointer = new PlayPointer();

        pointer.Land(new Vector2(10, 20));

        pointer.At.Should().Be(new Vector2(10, 20));
    }

    [TestMethod]
    public void ALeaveMovesThePointerOutOfTheWindow()
    {
        var pointer = new PlayPointer();
        pointer.Land(new Vector2(10, 20));

        pointer.Leave();

        pointer.At.Should().BeNull();
    }

    [TestMethod]
    public void AHoverOnTheUnitItPicksMovesThePointerOntoIt()
    {
        var pointer = new PlayPointer();

        var problem = pointer.Hover("a", new Vector2(640, 360), Screen, _ => "a");

        ((problem, pointer.At)).Should().Be((null as string, new Vector2(640, 360) as Vector2?));
    }

    [TestMethod]
    public void AHoverOnAViewportEdgePixelFailsAndLeavesThePointerWhereItWas()
    {
        var pointer = new PlayPointer();
        pointer.Land(new Vector2(10, 20));

        var problem = pointer.Hover("a", new Vector2(0, 360), Screen, _ => "a");

        ((problem, pointer.At)).Should().Be(("'a' lies on the viewport edge", new Vector2(10, 20) as Vector2?));
    }

    [TestMethod]
    public void AHoverOnAUnitTagMovesThePointerWhenTheUnitItResolvesToIsPicked()
    {
        var pointer = new PlayPointer();

        var problem = pointer.Hover("@kvorcha-2", new Vector2(640, 360), Screen, _ => "kvorcha#2", "kvorcha#2");

        ((problem, pointer.At)).Should().Be((null as string, new Vector2(640, 360) as Vector2?));
    }

    [TestMethod]
    public void AHoverThatPicksAnotherUnitFailsAndLeavesThePointerWhereItWas()
    {
        var pointer = new PlayPointer();
        pointer.Land(new Vector2(10, 20));

        var problem = pointer.Hover("a", new Vector2(640, 360), Screen, _ => "b");

        ((problem, pointer.At)).Should().Be(("the click on 'a' would pick 'b'", new Vector2(10, 20) as Vector2?));
    }
}
