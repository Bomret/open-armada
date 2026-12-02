using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Diagnostics;

namespace OpenArmada.Tests;

[TestClass]
public class RepeatedFaultsTests
{
    [TestMethod]
    public void AFaultEveryFrameLogsOnceThenOneCountEntryOnFlush()
    {
        using var log = new CapturedLog();
        var faults = new RepeatedFaults(Area.Combat);
        for (var frame = 0; frame < 100; frame++)
        {
            faults.Report("combat step failed: boom");
        }

        log.Lines.Single().Should().Contain(" ERROR combat: combat step failed: boom");
        faults.Flush();
        log.Lines.Count.Should().Be(2, log.Text);
        log.Lines[1].Should().Contain(" ERROR combat: combat step failed: boom (99 more times)");
    }

    [TestMethod]
    public void TwoDifferentFaultsEachGetTheirOwnFirstEntry()
    {
        using var log = new CapturedLog();
        var faults = new RepeatedFaults(Area.Combat);
        faults.Report("combat step failed: a");
        faults.Report("combat step failed: b");

        log.Lines.Count.Should().Be(2, log.Text);
        log.Lines[0].Should().Contain("failed: a");
        log.Lines[1].Should().Contain("failed: b");
    }

    [TestMethod]
    public void FlushOfFaultsSeenOnceLogsNothingAndFlushTwiceLogsTheCountOnce()
    {
        using var log = new CapturedLog();
        var faults = new RepeatedFaults(Area.Combat);
        faults.Report("x");
        faults.Flush();
        log.Lines.Count.Should().Be(1, log.Text);
        faults.Report("x");
        faults.Flush();
        faults.Flush();
        log.Lines.Count.Should().Be(2, log.Text);
        log.Lines[1].Should().Contain("x (1 more time)");
    }
}
