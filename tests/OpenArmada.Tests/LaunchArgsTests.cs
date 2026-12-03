using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

[TestClass]
public class LaunchArgsTests
{
    [TestMethod]
    public void AFlagsValueIsTheArgumentAfterIt()
    {
        var args = new LaunchArgs(new[] { "--game", "x", "--map", "2duel" });
        args.Value("--map").Should().Be("2duel");
        args.Problems.Count.Should().Be(0);
    }

    [TestMethod]
    [DataRow("--layout", "l.jsonc")]
    [DataRow("--map", "2duel")]
    [DataRow("--check", "x")]
    [DataRow("--game", "x")]
    public void APlayOnlyFlagOutsideAPlayRunIsANoteNamingItThatStopsNothing(string flag, string value)
    {
        var args = new LaunchArgs(new[] { flag, value, "--minimized" });

        args.PlayOnly("--minimized").Should().Be("--minimized applies only to a play run (--play)");

        // a launch-argument problem stops the map sandbox from opening; this flag never does
        args.Problems.Should().BeEmpty();
    }

    [TestMethod]
    public void APlayOnlyFlagInAPlayRunIsNoNote()
    {
        var args = new LaunchArgs(new[] { "--layout", "l.jsonc", "--play", "p.play", "--minimized" });

        args.PlayOnly("--minimized").Should().BeNull();
    }

    [TestMethod]
    public void AnAbsentPlayOnlyFlagIsNoNote()
    {
        var args = new LaunchArgs(new[] { "--layout", "l.jsonc" });

        args.PlayOnly("--minimized").Should().BeNull();
    }

    [TestMethod]
    public void AnAbsentFlagHasNoValueAndNoProblem()
    {
        var args = new LaunchArgs(new[] { "--game", "x" });
        args.Value("--map").Should().BeNull();
        args.Has("--map").Should().BeFalse();
        args.Problems.Count.Should().Be(0);
    }

    [TestMethod]
    public void AFlagFollowedByAnotherFlagIsAMissingValue()
    {
        var args = new LaunchArgs(new[] { "--map", "--game", "x" });
        args.Value("--map").Should().BeNull();
        args.Has("--map").Should().BeTrue();
        args.Problems[0].Should().Contain("--map needs a value");
        args.Value("--game").Should().Be("x");
    }

    [TestMethod]
    public void ATrailingFlagIsAMissingValue()
    {
        var args = new LaunchArgs(new[] { "--game", "x", "--screenshot" });
        args.Value("--screenshot").Should().BeNull();
        args.Problems[0].Should().Contain("--screenshot needs a value");
    }

    [TestMethod]
    public void AMapWithATrailingScreenshotFlagHasItsValueAndTheScreenshotProblem()
    {
        var args = new LaunchArgs(new[] { "--map", "x", "--screenshot" });
        args.Value("--map").Should().Be("x");
        args.Value("--screenshot").Should().BeNull();
        args.Problems.Count.Should().Be(1);
        args.Problems[0].Should().Contain("--screenshot needs a value");
    }

    [TestMethod]
    public void TwoFlagsThatExcludeEachOtherAreOneProblemNamingBoth()
    {
        var args = new LaunchArgs(new[] { "--layout", "a.jsonc", "--map", "2duel" });
        args.Exclusive("--layout", "--map");
        args.Exclusive("--layout", "--map");
        args.Problems.Should().ContainSingle().Which.Should().Be("--layout and --map cannot be given together");
    }

    // --check wins over --maps; --maps wins over --map, --layout, and --play; then play, map, layout, browser.
    [TestMethod]
    [DataRow("--check --maps --play p --map m --layout l", "check")]
    [DataRow("--maps --play p --map m --layout l", "maps")]
    [DataRow("--play p --map m --layout l", "play")]
    [DataRow("--map m --layout l", "map")]
    [DataRow("--layout l", "layout")]
    [DataRow("--game g --model Fente", "browser")]
    public void TheModeFollowsTheFlagPrecedence(string args, string mode)
    {
        new LaunchArgs(args.Split(' ')).Mode().Should().Be(mode);
    }

    [TestMethod]
    public void TheModeLooksUpNoValue()
    {
        var args = new LaunchArgs(new[] { "--maps", "--map" });
        args.Mode();
        args.Problems.Count.Should().Be(0);
    }

    [TestMethod]
    [DataRow("--layout", "a.jsonc")]
    [DataRow("--map", "2duel")]
    public void OneOfTwoExclusiveFlagsIsNoProblem(string flag, string value)
    {
        var args = new LaunchArgs(new[] { flag, value });
        args.Exclusive("--layout", "--map");
        args.Problems.Count.Should().Be(0);
    }
}
