using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

[TestClass]
public class PlayGateTests
{
    [TestMethod]
    public void AnEventTheRunCreatedPasses()
    {
        var gate = new PlayGate();
        gate.Created(7);

        gate.Passes(7).Should().BeTrue();
    }

    [TestMethod]
    public void AnEventTheRunDidNotCreateIsDropped()
    {
        var gate = new PlayGate();
        gate.Created(7);

        gate.Passes(8).Should().BeFalse();
    }

    [TestMethod]
    public void ARealEventBetweenTheRunsPushAndItsFlushIsDropped()
    {
        var gate = new PlayGate();
        // the run parses its key event; a real event is buffered before the run's flush releases both
        gate.Created(20);
        const ulong Real = 21;

        gate.Passes(Real).Should().BeFalse();
        gate.Passes(20).Should().BeTrue();
    }

    [TestMethod]
    public void NoEventPassesBeforeTheRunCreatesOne() => new PlayGate().Passes(1).Should().BeFalse();
}
