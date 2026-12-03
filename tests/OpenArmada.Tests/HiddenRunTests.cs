using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

[TestClass]
public class HiddenRunTests
{
    const string NeverHidden = "play run: the window was never hidden";

    [TestMethod]
    public void AFrameTheWindowCannotDrawIsForced() => new HiddenRun(true).Frame(false).Should().BeTrue();

    [TestMethod]
    public void AFrameTheWindowCanDrawIsLeftToGodot() => new HiddenRun(true).Frame(true).Should().BeFalse();

    [TestMethod]
    public void AVisibleRunForcesAFrameItsWindowCannotDraw() => new HiddenRun(false).Frame(false).Should().BeTrue();

    [TestMethod]
    public void AMinimizedRunThatCouldDrawEveryFrameSaysSoOnce()
    {
        var run = new HiddenRun(true);
        run.Frame(true);
        run.Frame(true);

        run.End().Should().Be(NeverHidden);
        run.End().Should().BeNull();
    }

    [TestMethod]
    public void AMinimizedRunEndedBeforeItsFirstFrameWasNeverHidden() =>
        new HiddenRun(true).End().Should().Be(NeverHidden);

    [TestMethod]
    public void AMinimizedRunHiddenOnSomeFramesSaysNothing()
    {
        var run = new HiddenRun(true);
        run.Frame(true);
        run.Frame(false);
        run.Frame(true);

        run.End().Should().BeNull();
    }

    [TestMethod]
    public void AVisibleRunSaysNothing()
    {
        var run = new HiddenRun(false);
        run.Frame(true);

        run.End().Should().BeNull();
    }
}
