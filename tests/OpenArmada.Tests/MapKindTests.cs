using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

[TestClass]
public class MapKindTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    static string S(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    static BznBuilder Sample()
    {
        var b = new BznBuilder();
        b.Objects.Add(
            new()
            {
                Class = "fbattle",
                Team = 1,
                Position = new Vector3(100, 38.5f, 200),
                Label = "ship1",
            }
        );
        b.Objects.Add(
            new()
            {
                Class = "Msun1",
                Team = 0,
                Position = new Vector3(16000, 0, 3000),
                Label = "sun",
            }
        );

        return b;
    }

    GameFileSystem Install(params (string Path, string Content)[] files) => new(temp.MakeInstall(files));

    static readonly string Mdf = "StartLocations = 2\r\nStart1 = 0 0\r\nStart2 = 117 117\r\n";

    [TestMethod]
    public void MapsListTheBznFilesOfTheBznFolder()
    {
        var fs = Install(("bzn/a.bzn", S(Sample().Build())), ("bzn/a.bmp", ""), ("other/b.bzn", ""));
        new MapKind().Enumerate(fs).ToArray().Should().Equal(new[] { "bzn/a.bzn" });
    }

    [TestMethod]
    public void MapLoadsWithStartsOverviewAndScriptedPaths()
    {
        var fs = Install(
            ("bzn/a.bzn", S(Sample().Build())),
            ("bzn/a.mdf", Mdf),
            ("bzn/a.bmp", S(BmpPaletteTests.MakeBmp(128, 128, 24))),
            ("3D_Paths/p2.pth", "1\r\n1 2 3\r\n")
        );
        var m = (MapAsset)new MapKind().Load(fs, "bzn/a.bzn");
        m.Starts.Count.Should().Be(2);
        m.Map.Bounds.FromStartCell(m.Starts[1].Cell).Should().Be((6400f, 0f));
        m.Overview.Should().Be("bzn/a.bmp");
        ((m.ScriptedPaths.Single().Name, m.ScriptedPaths.Single().Points[0]))
            .Should()
            .Be(("p2.pth", new Vector3(1, 2, 3)));
    }

    [TestMethod]
    public void MapWithoutCompanionsLoadsWithoutStartsOrOverview()
    {
        var fs = Install(("bzn/a.bzn", S(Sample().Build())));
        var m = (MapAsset)new MapKind().Load(fs, "bzn/a.bzn");
        ((m.Starts.Count, m.Overview)).Should().Be((0, (string?)null));
    }

    [TestMethod]
    public void ObjectOutsideTheBoundsIsANoteNotAFailure()
    {
        var fs = Install(("bzn/a.bzn", S(Sample().Build())));
        var notes = new MapKind().Check(fs, "bzn/a.bzn");
        notes.Count.Should().Be(1);
        notes[0].Should().Contain("sun");
        notes[0].Should().Contain("Msun1");
        notes[0].Should().Contain("16000");
    }

    [TestMethod]
    public void CorruptMapFailsItsOwnAssetAndTheOthersStillLoad()
    {
        var good = Sample().Build();
        var root = temp.MakeInstall(("bzn/good.bzn", S(good)), ("bzn/cut.bzn", S(good[..(good.Length - 5)])));
        using var output = new CapturedLog();
        var code = AssetCheck.Run(root, new AssetKind[] { new MapKind() });
        code.Should().Be(1);
        output.ToString().Should().Contain("FAIL maps/bzn/cut.bzn");
        output.ToString().Should().Contain("maps: 1 loaded");
    }

    [TestMethod]
    public void UnrecognizedTokenTypeFailsTheMapWithItsOffset()
    {
        var b = Sample();
        var good = b.Build();
        b.Extra = new() { BznBuilder.Token(99, new byte[4]) };
        var fs = Install(("bzn/a.bzn", S(b.Build())));
        var e = FluentActions
            .Invoking(() => new MapKind().Check(fs, "bzn/a.bzn"))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain($"offset {good.Length}");
    }

    [TestMethod]
    public void BrokenScriptedPathFailsTheMapNamingTheFile()
    {
        var fs = Install(("bzn/a.bzn", S(Sample().Build())), ("3D_Paths/bad.pth", "2\r\n1 2 3\r\n"));
        var e = FluentActions
            .Invoking(() => new MapKind().Load(fs, "bzn/a.bzn"))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("3D_Paths/bad.pth");
    }

    [TestMethod]
    public void MdfWithoutItsStartsFailsTheMap()
    {
        var fs = Install(("bzn/a.bzn", S(Sample().Build())), ("bzn/a.mdf", "StartLocations = 3\r\nStart1 = 1 1\r\n"));
        FluentActions.Invoking(() => new MapKind().Load(fs, "bzn/a.bzn")).Should().ThrowExactly<InvalidDataException>();
    }
}
