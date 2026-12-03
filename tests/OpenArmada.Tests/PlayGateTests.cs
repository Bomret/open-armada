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

    // Every event kind (key, mouse button, wheel, motion, pan, magnify, joypad) is an event the gate tells apart by its
    // instance id alone, so one the run did not create is dropped whatever its kind.
    [TestMethod]
    [DataRow(8UL, DisplayName = "key")]
    [DataRow(9UL, DisplayName = "mouse button")]
    [DataRow(10UL, DisplayName = "wheel")]
    [DataRow(11UL, DisplayName = "motion")]
    [DataRow(12UL, DisplayName = "pan")]
    [DataRow(13UL, DisplayName = "magnify")]
    [DataRow(14UL, DisplayName = "joypad")]
    public void AnEventTheRunDidNotCreateIsDropped(ulong real)
    {
        var gate = new PlayGate();
        gate.Created(7);

        gate.Passes(real).Should().BeFalse();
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
