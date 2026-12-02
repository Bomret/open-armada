using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Diagnostics;

namespace OpenArmada.Tests;

[TestClass]
public class LogTests
{
    const string Pattern = @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}[+-]\d{2}:\d{2} (INFO|WARN|ERROR) [a-z]+: ";

    [TestMethod]
    public void EntryHasTimeLevelAreaAndText()
    {
        using var log = new CapturedLog();
        Log.Warn(Area.Check, "NOTE x");
        Regex.IsMatch(log.Lines.Single(), Pattern + "NOTE x$").Should().BeTrue(log.Text);
        log.Lines[0].Should().Contain(" WARN check: NOTE x");
    }

    [TestMethod]
    public void TimeIsInvariantUnderANonGregorianCulture()
    {
        var old = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("th-TH");
        try
        {
            using var log = new CapturedLog();
            Log.Info(Area.Run, "x");
            Regex.IsMatch(log.Lines.Single(), Pattern + "x$").Should().BeTrue(log.Text);
        }
        finally
        {
            CultureInfo.CurrentCulture = old;
        }
    }

    [TestMethod]
    [DataRow("a\nb")]
    [DataRow("a\r\nb")]
    [DataRow("a\rb")]
    [DataRow("a\nb\n")]
    [DataRow("a\r\nb\r\n")]
    public void LineBreaksGiveOnePrefixedLinePerTextLineAndOneEntry(string text)
    {
        using var log = new CapturedLog();
        Log.Error(Area.Run, text);
        log.Lines.Count.Should().Be(2);
        Regex.IsMatch(log.Lines[0], Pattern + "a$").Should().BeTrue();
        Regex.IsMatch(log.Lines[1], Pattern + "b$").Should().BeTrue();
        log.Text.Contains('\r').Should().BeFalse();
        Log.ErrorCount.Should().Be(1);
    }

    [TestMethod]
    [DataRow("a\nb\n\n")]
    [DataRow("a\r\nb\r\n\r\n")]
    [DataRow("a\nb\n\n\n")]
    public void AllTrailingEmptyLinesAreDropped(string text)
    {
        using var log = new CapturedLog();
        Log.Error(Area.Run, text);
        log.Lines.Count.Should().Be(2, log.Text);
    }

    [TestMethod]
    public void UndefinedAreaIsRejectedAndWritesNoEntry()
    {
        using var log = new CapturedLog();
        FluentActions.Invoking(() => Log.AreaName((Area)99)).Should().ThrowExactly<ArgumentOutOfRangeException>();
        Log.Error((Area)99, "x");
        log.Lines.Count.Should().Be(0, log.Text);
        Log.ErrorCount.Should().Be(0);
    }

    [TestMethod]
    public void CountsTrackWarnAndErrorEntriesNotInfo()
    {
        using var log = new CapturedLog();
        Log.Info(Area.Run, "i");
        Log.Warn(Area.Run, "w");
        Log.Warn(Area.Run, "w");
        Log.Error(Area.Run, "e");
        ((Log.WarnCount, Log.ErrorCount)).Should().Be((2, 1));
    }

    [TestMethod]
    public void AreasAreTheFixedLowercaseSet()
    {
        var names = Enum.GetValues<Area>().Select(Log.AreaName).ToArray();
        names.Should().BeEquivalentTo(new[] { "run", "check", "browser", "sandbox", "combat", "render", "maps" });
    }

    [TestMethod]
    public void ThrowingSinkNeverThrowsOutOfLog()
    {
        using var _ = Log.Redirect(_ => throw new InvalidOperationException("sink broke"));
        Log.Error(Area.Run, "lost");
        Log.ErrorCount.Should().Be(1);
    }

    [TestMethod]
    public void QuoteKeepsAnArgumentOnOneLine()
    {
        Log.Quote("a\\b\"c\nd\re").Should().Be("\"a\\\\b\\\"c\\nd\\re\"");
    }

    [TestMethod]
    public void RedirectRestoresThePreviousSink()
    {
        using var outer = new CapturedLog();
        using (new CapturedLog())
        {
            Log.Info(Area.Run, "inner");
        }

        Log.Info(Area.Run, "outer");
        outer.Lines.Count.Should().Be(1);
        outer.Lines[0].Should().EndWith("outer");
    }

    [TestMethod]
    public void RedirectRestoresThePreviousCounts()
    {
        using var outer = new CapturedLog();
        Log.Warn(Area.Run, "outer");
        using (new CapturedLog())
        {
            Log.Error(Area.Run, "inner");
        }

        ((Log.WarnCount, Log.ErrorCount)).Should().Be((1, 0));
    }
}
