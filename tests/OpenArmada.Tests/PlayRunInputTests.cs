using System.Collections.Generic;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

[TestClass]
public class PlayRunInputTests
{
    [TestMethod]
    public void HoverAndLeaveGoToTheInputExecutorInFileOrder()
    {
        var a = Placed("a", 1, 0);
        var play = new PlayState(new UnitNames([a]), new UnitPoses([a]).Pose, []);
        var sent = new List<PlayStep>();
        var run = new PlayRun(
            PlayScript.Parse("hover a\nleave\n", "x.play"),
            play,
            "unused",
            step =>
            {
                sent.Add(step);

                return null;
            }
        );

        run.Advance(0);

        run.Finished.Should().BeTrue();
        run.Problems.Count.Should().Be(0);
        sent.Count.Should().Be(2);
        ((HoverStep)sent[0]).Unit.Should().Be("a");
        sent[1].Should().BeAssignableTo<LeaveStep>();
    }
}
