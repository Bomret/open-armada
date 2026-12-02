using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

[TestClass]
public class InterfaceKindTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    GameFileSystem Install(params (string Path, string Content)[] files) => new(temp.MakeInstall(files));

    [TestMethod]
    public void InterfaceConfigurationsAreTheGuiFilesOfMiscAndIncludesResolveThere()
    {
        var files = Install(
            ("misc/gui_fed.cfg", "#include \"gui_glob.cfg\"\nb = \"é\"\n"),
            ("misc/gui_glob.cfg", "a = 1\n"),
            ("misc/other.cfg", "x"),
            ("CCA.cfg", "int x;")
        );
        var kind = new InterfaceConfigKind();
        kind.Enumerate(files).ToArray().Should().BeEquivalentTo(new[] { "misc/gui_fed.cfg", "misc/gui_glob.cfg" });
        var cfg = (InterfaceConfig)kind.Load(files, "misc/gui_fed.cfg");
        cfg.Entries.Select(e => e.Key).ToArray().Should().Equal(new[] { "a", "b" });
        cfg.Entries[1].Values[0].Should().Be("é"); // Windows-1252 byte 0xE9
    }

    [TestMethod]
    public void AnAddonCopyOfAConfigurationOrOfItsIncludeWinsOverTheMiscCopy()
    {
        var files = Install(
            ("misc/gui_fed.cfg", "#include \"gui_glob.cfg\"\na = 1\n"),
            ("misc/gui_glob.cfg", "g = 1\n"),
            ("addon/gui_glob.cfg", "g = 2\n"),
            ("addon/gui_fed.cfg", "#include \"gui_glob.cfg\"\na = 3\n")
        );
        var cfg = (InterfaceConfig)new InterfaceConfigKind().Load(files, "misc/gui_fed.cfg");
        cfg.Entries.Select(e => e.Values[0]).ToArray().Should().Equal(new[] { "2", "3" });
    }

    [TestMethod]
    public void InterfaceConfigurationCheckReturnsItsNotes()
    {
        var files = Install(("misc/gui_fed.cfg", "a = 1\njunk\n"));
        new InterfaceConfigKind().Check(files, "misc/gui_fed.cfg").Single().Should().StartWith("gui_fed.cfg:2:");
    }

    [TestMethod]
    public void MapsAreTheRootMapFilesDecodedAsWindows1252()
    {
        var files = Install(
            ("label.map", "m {\n + t {café}\n}\n"),
            ("Input.map", "a {\n + k v\n}\n"),
            ("misc/x.map", "")
        );
        var kind = new KeyMapKind();
        kind.Enumerate(files).ToArray().Should().BeEquivalentTo(new[] { "label.map", "Input.map" });
        ((MapFile)kind.Load(files, "label.map")).Entries.Single().Value.Should().Be("café");
    }

    [TestMethod]
    public void MapCheckReturnsNotesWithTheFileName()
    {
        var files = Install(("label.map", "junk\n"));
        new KeyMapKind().Check(files, "label.map").Single().Should().StartWith("label.map:1:");
    }

    [TestMethod]
    public void SettingsAreTheRootSetFiles()
    {
        var files = Install(("mshell.set", "fed1.bzn\n"), ("shell.set", "x"));
        var kind = new SettingsKind();
        kind.Enumerate(files).ToArray().Should().BeEquivalentTo(new[] { "mshell.set", "shell.set" });
        ((SettingsFile)kind.Load(files, "mshell.set")).Entries.Count.Should().Be(1);
    }

    [TestMethod]
    public void FontsAreTheRootFntFilesInAnyCase()
    {
        var files = Install(("BZONE.FNT", ""), ("other.txt", ""));
        new FontKind().Enumerate(files).ToArray().Should().Equal(new[] { "BZONE.FNT" });
    }

    [TestMethod]
    public void CursorsAreTheCurFilesOfTheCursorsFolder()
    {
        var files = Install(("cursors/cursor1.cur", ""), ("cursor_x.cur", ""));
        new CursorKind().Enumerate(files).ToArray().Should().Equal(new[] { "cursors/cursor1.cur" });
    }

    [TestMethod]
    public void KindsAreFoundByDiscovery()
    {
        var names = AssetKind.Discover().Select(k => k.Name).ToArray();
        foreach (
            var n in new[]
            {
                InterfaceConfigKind.KindName,
                SettingsKind.KindName,
                TextTableKind.KindName,
                KeyMapKind.KindName,
                FontKind.KindName,
                CursorKind.KindName,
            }
        )
        {
            names.Should().Contain(n);
        }
    }
}
