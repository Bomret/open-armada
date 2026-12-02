using System.IO;
using System.Linq;
using System.Text;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using static OpenArmada.Tests.ZfsBuilder;

namespace OpenArmada.Tests;

// Archives, the index and the override layer inside GameFileSystem. Every archive and index is built
// in code (INV-0001).
[TestClass]
public class GameFileSystemArchiveTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    static string Latin1(byte[] b) => Encoding.Latin1.GetString(b);

    static string Zix(string dirs, string entries) => $"000001\n0 d:\\x x 'Disc\n----\n{dirs}\n----\n{entries}\n";

    // An install with assets.zfs (key set) and a "misc" folder, both named by the index.
    GameFileSystem Basic(params (string, string)[] more)
    {
        var files = new[]
        {
            ("assets.zfs", Latin1(Build(0x9466279b, M("a.odf", "from archive")))),
            ("misc/m.txt", "from folder"),
            ("startrek.zix", Zix("DIR: assets.zfs\nDIR: misc", "1 A.ODF\n2 M.TXT")),
        };

        return new GameFileSystem(temp.MakeInstall(files.Concat(more).ToArray()));
    }

    static string Read(GameFileSystem fs, string name) => Latin1(fs.ReadAllBytes(name));

    [TestMethod]
    public void IndexNamesResolveFromArchiveAndFolderRegardlessOfCase()
    {
        var fs = Basic();
        Read(fs, "a.ODF").Should().Be("from archive");
        Read(fs, "m.txt").Should().Be("from folder");
        fs.Faults.Count.Should().Be(0);
    }

    [TestMethod]
    public void IndexDirFolderIgnoresCaseAndSeparatorOnDisk()
    {
        var fs = new GameFileSystem(
            temp.MakeInstall(("Sounds/Music/s.wav", "tune"), ("startrek.zix", Zix("DIR: sounds\\music", "1 s.wav")))
        );
        Read(fs, "S.WAV").Should().Be("tune");
    }

    [TestMethod]
    public void IndexDirDotIsTheInstallRoot()
    {
        var fs = new GameFileSystem(temp.MakeInstall(("root.txt", "r"), ("startrek.zix", Zix("DIR: .", "1 root.txt"))));
        Read(fs, "ROOT.TXT").Should().Be("r");
        fs.Faults.Count.Should().Be(0);
    }

    [TestMethod]
    public void AddonLooseFileBeatsArchiveCopy() =>
        Read(Basic(("Addon/A.odf", "addon loose")), "a.odf").Should().Be("addon loose");

    [TestMethod]
    public void AddonArchiveBeatsIndexAssignment() =>
        Read(Basic(("addon/x.zfs", Latin1(Build(0, M("A.ODF", "addon zfs"))))), "a.odf").Should().Be("addon zfs");

    [TestMethod]
    public void AddonLooseBeatsAddonArchive() =>
        Read(Basic(("addon/a.odf", "loose"), ("addon/x.zfs", Latin1(Build(0, M("a.odf", "zfs"))))), "a.odf")
            .Should()
            .Be("loose");

    [TestMethod]
    public void NameNotInIndexFallsBackToLooseFolders()
    {
        var fs = Basic(("SOD/n.sod", "model"));
        Read(fs, "n.sod").Should().Be("model");
    }

    [TestMethod]
    public void InstallWithoutIndexLoadsLooseFilesAsBefore()
    {
        var fs = new GameFileSystem(temp.MakeInstall(("SOD/n.sod", "model")));
        Read(fs, "n.sod").Should().Be("model");
        fs.Faults.Count.Should().Be(0);
    }

    [TestMethod]
    public void BadArchiveIsReportedOnceAndOtherFilesStillLoad()
    {
        var fs = Basic(("addon/bad.zfs", "not an archive at all, but long enough to hold a header......"));
        fs.Faults.Count.Should().Be(1);
        fs.Faults[0].Should().Contain("bad.zfs");
        Read(fs, "a.odf").Should().Be("from archive");
        Read(fs, "m.txt").Should().Be("from folder");
        fs.Faults.Count.Should().Be(1);
    }

    [TestMethod]
    public void UnreadableIndexArchiveReportsOnceNotPerEntry()
    {
        var fs = new GameFileSystem(
            temp.MakeInstall(
                ("assets.zfs", "garbage garbage garbage garbage garbage"),
                ("misc/m.txt", "ok"),
                ("startrek.zix", Zix("DIR: assets.zfs\nDIR: misc", "1 a.odf\n1 b.odf\n2 m.txt"))
            )
        );
        fs.Faults.Count.Should().Be(1);
        Read(fs, "m.txt").Should().Be("ok");
    }

    [TestMethod]
    public void EntryPastEndOfArchiveIsReportedOnceAndOthersLoad()
    {
        var bytes = Build(0, M("a.odf", "a"), M("b.odf", "bb"));
        System.BitConverter.GetBytes((uint)bytes.Length).CopyTo(bytes, 28 + 4 + 36 + 16);
        var fs = new GameFileSystem(
            temp.MakeInstall(
                ("assets.zfs", Latin1(bytes)),
                ("startrek.zix", Zix("DIR: assets.zfs", "1 a.odf\n1 b.odf"))
            )
        );
        Read(fs, "a.odf").Should().Be("a");
        fs.Find("b.odf").Should().BeNull();
        fs.Faults.Count.Should().Be(1);
        fs.Faults[0].Should().Contain("b.odf");
        fs.Missing.Count.Should().Be(1); // the index line that names it
    }

    [TestMethod]
    public void IndexEntryWhoseFileIsMissingIsReportedOnceAndOthersLoad()
    {
        var fs = new GameFileSystem(
            temp.MakeInstall(("misc/m.txt", "ok"), ("startrek.zix", Zix("DIR: misc", "1 gone.txt\n1 m.txt")))
        );
        fs.Find("gone.txt").Should().BeNull();
        fs.Find("gone.txt").Should().BeNull();
        Read(fs, "m.txt").Should().Be("ok");
        fs.Missing.Count.Should().Be(1);
        fs.Missing[0].Should().Contain("gone.txt");
        fs.Faults.Count.Should().Be(0);
    }

    [TestMethod]
    public void IndexFolderEntryLongerThanSixteenCharactersResolvesAndIsNotMissing()
    {
        var fs = new GameFileSystem(
            temp.MakeInstall(
                ("Dynamic_Localized_Strings.h", "strings"),
                ("startrek.zix", Zix("DIR: .", "1 dynamic_localized_strings.h"))
            )
        );
        Read(fs, "DYNAMIC_LOCALIZED_STRINGS.H").Should().Be("strings");
        fs.Missing.Count.Should().Be(0);
    }

    [TestMethod]
    public void IndexArchiveMemberKeyedBySixteenCharactersResolvesByEitherName()
    {
        var fs = new GameFileSystem(
            temp.MakeInstall(
                ("assets.zfs", Latin1(Build(0, M("testobjectives.t", "text")))),
                ("startrek.zix", Zix("DIR: assets.zfs", "1 testobjectives.txt"))
            )
        );
        Read(fs, "testobjectives.t").Should().Be("text");
        Read(fs, "testobjectives.txt").Should().Be("text");
        fs.Missing.Count.Should().Be(0);
    }

    [TestMethod]
    public void AddonArchiveMemberAskedForByLongNameBeatsIndexCopy()
    {
        var fs = new GameFileSystem(
            temp.MakeInstall(
                ("assets.zfs", Latin1(Build(0, M("testobjectives.t", "index copy")))),
                ("addon/x.zfs", Latin1(Build(0, M("testobjectives.t", "addon copy")))),
                ("startrek.zix", Zix("DIR: assets.zfs", "1 testobjectives.txt"))
            )
        );
        Read(fs, "testobjectives.txt").Should().Be("addon copy");
    }

    [TestMethod]
    public void IndexEntryHeldOnlyInAddonIsNotMissing()
    {
        var fs = new GameFileSystem(
            temp.MakeInstall(
                ("misc/m.txt", "ok"),
                ("addon/x.txt", "addon"),
                ("startrek.zix", Zix("DIR: misc", "1 x.txt"))
            )
        );
        Read(fs, "x.txt").Should().Be("addon");
        fs.Missing.Count.Should().Be(0);
    }

    [TestMethod]
    public void ArchiveInAddonAndNamedByTheIndexIsOpenedOnce()
    {
        var bytes = Build(0, M("a.odf", "a"), M("b.odf", "bb"));
        System.BitConverter.GetBytes((uint)bytes.Length).CopyTo(bytes, 28 + 4 + 36 + 16); // b.odf past the end
        var fs = new GameFileSystem(
            temp.MakeInstall(("addon/x.zfs", Latin1(bytes)), ("startrek.zix", Zix("DIR: addon\\x.zfs", "1 a.odf")))
        );
        fs.Faults.Count.Should().Be(1);
        fs.Inventory().Count(i => i == "addon/x.zfs::a.odf").Should().Be(1);
        fs.Members("x.zfs").Count().Should().Be(1);
    }

    [TestMethod]
    public void AddonArchiveTextureIsReadByName() =>
        Read(new GameFileSystem(temp.MakeInstall(("addon/t.zfs", Latin1(Build(0, M("ship.tga", "tga")))))), "ship.tga")
            .Should()
            .Be("tga");

    [TestMethod]
    public void IndexDirThatDoesNotExistIsReportedOnce()
    {
        var fs = new GameFileSystem(temp.MakeInstall(("startrek.zix", Zix("DIR: nowhere", "1 a.txt\n1 b.txt"))));
        fs.Faults.Count.Should().Be(1);
        fs.Faults[0].Should().Contain("nowhere");
    }

    [TestMethod]
    public void BadIndexIsReportedAndLooseFilesStillLoad()
    {
        var fs = new GameFileSystem(temp.MakeInstall(("startrek.zix", "garbage"), ("SOD/n.sod", "model")));
        fs.Faults.Count.Should().Be(1);
        Read(fs, "n.sod").Should().Be("model");
    }

    [TestMethod]
    public void InventoryMarksArchiveMembers()
    {
        var fs = Basic();
        fs.Inventory().ToArray().Should().Contain("assets.zfs::a.odf");
        fs.Inventory().ToArray().Should().Contain("misc/m.txt");
    }

    [TestMethod]
    public void MembersListsAnArchiveByName()
    {
        var fs = Basic();
        fs.Members("ASSETS.ZFS").ToArray().Should().Equal(new[] { "a.odf" });
        fs.Members("nothere.zfs").Count().Should().Be(0);
    }

    [TestMethod]
    public void MissingIndexFileIsListedInTheAssetCheckAndDoesNotFailIt()
    {
        // The stock install's index names build tools that the install does not hold.
        var game = temp.MakeInstall(("misc/m.trn", "ok"), ("startrek.zix", Zix("DIR: misc", "1 gone.trn")));
        using var w = new CapturedLog();
        AssetCheck.Run(game, new AssetKind[] { new ModelKind() }).Should().Be(0);
        w.ToString().Should().Contain("MISSING index/gone.trn");
    }

    [TestMethod]
    public void FaultsSurfaceInTheAssetCheckWithoutStoppingIt()
    {
        var game = temp.MakeInstall(
            ("SOD/a.sod", "Storm3D_SW" + "\0\0\0\0"),
            ("addon/bad.zfs", "garbage garbage garbage garbage garbage garbage")
        );
        using var w = new CapturedLog();
        var code = AssetCheck.Run(game, new AssetKind[] { new ModelKind() });
        code.Should().Be(1);
        w.ToString().Should().Contain("FAIL archive/addon/bad.zfs");
        w.ToString().Should().Contain("models/a.sod");
    }

    // A mip level beside an archive member: the level is a member of the same archive.
    [TestMethod]
    public void LevelBesideAnIndexArchiveMemberIsReadFromThatArchive()
    {
        var fs = new GameFileSystem(
            temp.MakeInstall(
                ("assets.zfs", Latin1(Build(0, M("t.tga", "base"), M("t.1", "level one")))),
                ("startrek.zix", Zix("DIR: assets.zfs", "1 t.tga\n1 t.1"))
            )
        );
        Latin1(fs.ReadBeside("t.tga", "t.1")!).Should().Be("level one");
        fs.EntryBeside("t.tga", "t.1").Should().Be("assets.zfs::t.1");
        fs.ReadBeside("t.tga", "t.2").Should().BeNull();
        fs.EntryBeside("t.tga", "t.2").Should().BeNull();
    }

    // The level is taken from the member's own archive, not from a loose file of the same name elsewhere.
    [TestMethod]
    public void LevelBesideAnArchiveMemberIgnoresALooseFileOfTheSameName()
    {
        var fs = new GameFileSystem(
            temp.MakeInstall(
                ("assets.zfs", Latin1(Build(0, M("t.tga", "base")))),
                ("startrek.zix", Zix("DIR: assets.zfs", "1 t.tga")),
                ("Textures/RGB/t.1", "loose level")
            )
        );
        fs.ReadBeside("t.tga", "t.1").Should().BeNull();
    }

    // A texture of an addon archive reads its levels from the addon layer.
    [TestMethod]
    public void LevelInsideAnAddonArchiveIsReadFromTheAddonLayer()
    {
        var fs = new GameFileSystem(
            temp.MakeInstall(("addon/x.zfs", Latin1(Build(0, M("t.tga", "base"), M("t.1", "addon level")))))
        );
        Latin1(fs.ReadBeside("t.tga", "t.1")!).Should().Be("addon level");
        fs.EntryBeside("t.tga", "t.1").Should().Be("addon/x.zfs::t.1");
        fs.ReadBeside("t.tga", "t.2").Should().BeNull();
        fs.EntryBeside("t.tga", "t.2").Should().BeNull();
    }

    // A level that the addon layer lacks is not taken from the archive copy the addon texture replaces.
    [TestMethod]
    public void LevelOfAnAddonOverrideIsNotTakenFromTheArchiveItReplaces()
    {
        var fs = new GameFileSystem(
            temp.MakeInstall(
                ("assets.zfs", Latin1(Build(0, M("t.tga", "base"), M("t.1", "archive level")))),
                ("startrek.zix", Zix("DIR: assets.zfs", "1 t.tga\n1 t.1")),
                ("addon/t.tga", "override")
            )
        );
        fs.ReadBeside("t.tga", "t.1").Should().BeNull();
    }
}
