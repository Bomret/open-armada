using System;
using System.Collections.Generic;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

[TestClass]
public class SkippedTicksTests
{
    static readonly CombatEvent First = new TransportStarted
    {
        Source = Placed("a", 1, 0),
        Target = Placed("b", 2, 10),
    };
    static readonly CombatEvent Second = new TransportStopped
    {
        Source = Placed("a", 1, 0),
        Target = Placed("b", 2, 10),
    };

    [TestMethod]
    public void TheEventsOfEverySkippedStepAreTakenOnceInTickOrder()
    {
        var skipped = new SkippedTicks();

        skipped.Run(() => [First]).Should().BeNull();
        skipped.Run(() => [Second]).Should().BeNull();

        skipped.Take().Should().Equal(new[] { First, Second });
        skipped.Take().Count.Should().Be(0);
    }

    [TestMethod]
    public void AStepThatThrowsIsItsProblemAndTheEarlierEventsAreKept()
    {
        var skipped = new SkippedTicks();
        skipped.Run(() => [First]);

        var problem = skipped.Run(() => throw new InvalidOperationException("boom"));

        problem.Should().Be("combat step failed: boom");
        skipped.Take().Should().Equal(new[] { First });
    }
}
