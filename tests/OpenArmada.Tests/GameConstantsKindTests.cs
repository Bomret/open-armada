using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

// The game constants kind over an install built in code (INV-0001).
[TestClass]
public class GameConstantsKindTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    GameFileSystem Install(params (string Path, string Content)[] files) => new(temp.MakeInstall(files));

    [TestMethod]
    public void TheKindIsFoundByDiscoveryAndListsOnlyRtsCfg()
    {
        var files = Install(
            ("RTS_CFG.h", "float A = 1.0;\n"),
            ("ART_CFG.h", "float B = 2.0;\n"),
            ("misc/aipdef.h", "x")
        );
        AssetKind.Discover().Select(k => k.Name).ToArray().Should().Contain(GameConstantsKind.KindName);
        new GameConstantsKind().Enumerate(files).ToArray().Should().Equal(new[] { "RTS_CFG.h" });
    }

    [TestMethod]
    public void LoadReadsTheOverrideCopyWhenOneWins()
    {
        var files = Install(("RTS_CFG.h", "float A = 1.0;\n"), ("addon/RTS_CFG.h", "float A = 5.0;\n"));
        GameConstantsKind.Of(files).TryNumber("A", out var a, out _).Should().BeTrue();
        a.Should().Be(5.0);
    }

    [TestMethod]
    public void AFileReachedOnlyThroughTheIndexIsFoundAndLoaded()
    {
        var zix = "000001\n0 d:\\x x 'Disc\n----\nDIR: misc\n----\n1 RTS_CFG.h\n";
        var files = Install(("startrek.zix", zix), ("misc/RTS_CFG.h", "float A = 7.0;\n"));
        new GameConstantsKind().Enumerate(files).ToArray().Should().Equal(new[] { "RTS_CFG.h" });
        GameConstantsKind.Of(files).TryNumber("A", out var a, out _).Should().BeTrue();
        a.Should().Be(7.0);
    }

    [TestMethod]
    public void AnOverrideCopyAloneIsListed()
    {
        var files = Install(("addon/RTS_CFG.h", "float A = 5.0;\n"));
        new GameConstantsKind().Enumerate(files).ToArray().Should().Equal(new[] { "RTS_CFG.h" });
    }

    [TestMethod]
    public void CheckReturnsTheNotes()
    {
        var files = Install(("RTS_CFG.h", "junk\n"));
        new GameConstantsKind().Check(files, "RTS_CFG.h").Single().Should().StartWith("RTS_CFG.h:1:");
    }

    [TestMethod]
    public void AnEmptyFileFailsTheCheckWithTheFileName()
    {
        var files = Install(("RTS_CFG.h", ""));
        var e = FluentActions
            .Invoking(() => new GameConstantsKind().Check(files, "RTS_CFG.h"))
            .Should()
            .ThrowExactly<System.IO.InvalidDataException>()
            .Which;
        e.Message.Should().Contain("RTS_CFG.h");
    }
}
