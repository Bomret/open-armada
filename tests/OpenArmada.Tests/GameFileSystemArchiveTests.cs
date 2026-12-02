using System.IO;
using System.Linq;
using System.Text;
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
        Assert.AreEqual("from archive", Read(fs, "a.ODF"));
        Assert.AreEqual("from folder", Read(fs, "m.txt"));
        Assert.AreEqual(0, fs.Faults.Count);
    }

    [TestMethod]
    public void IndexDirFolderIgnoresCaseAndSeparatorOnDisk()
    {
        var fs = new GameFileSystem(
            temp.MakeInstall(("Sounds/Music/s.wav", "tune"), ("startrek.zix", Zix("DIR: sounds\\music", "1 s.wav")))
        );
        Assert.AreEqual("tune", Read(fs, "S.WAV"));
    }

    [TestMethod]
    public void IndexDirDotIsTheInstallRoot()
    {
        var fs = new GameFileSystem(temp.MakeInstall(("root.txt", "r"), ("startrek.zix", Zix("DIR: .", "1 root.txt"))));
        Assert.AreEqual("r", Read(fs, "ROOT.TXT"));
        Assert.AreEqual(0, fs.Faults.Count);
    }

    [TestMethod]
    public void AddonLooseFileBeatsArchiveCopy() =>
        Assert.AreEqual("addon loose", Read(Basic(("Addon/A.odf", "addon loose")), "a.odf"));

    [TestMethod]
    public void AddonArchiveBeatsIndexAssignment() =>
        Assert.AreEqual("addon zfs", Read(Basic(("addon/x.zfs", Latin1(Build(0, M("A.ODF", "addon zfs"))))), "a.odf"));

    [TestMethod]
    public void AddonLooseBeatsAddonArchive() =>
        Assert.AreEqual(
            "loose",
            Read(Basic(("addon/a.odf", "loose"), ("addon/x.zfs", Latin1(Build(0, M("a.odf", "zfs"))))), "a.odf")
        );

    [TestMethod]
    public void NameNotInIndexFallsBackToLooseFolders()
    {
        var fs = Basic(("SOD/n.sod", "model"));
        Assert.AreEqual("model", Read(fs, "n.sod"));
    }

    [TestMethod]
    public void InstallWithoutIndexLoadsLooseFilesAsBefore()
    {
        var fs = new GameFileSystem(temp.MakeInstall(("SOD/n.sod", "model")));
        Assert.AreEqual("model", Read(fs, "n.sod"));
        Assert.AreEqual(0, fs.Faults.Count);
    }

    [TestMethod]
    public void BadArchiveIsReportedOnceAndOtherFilesStillLoad()
    {
        var fs = Basic(("addon/bad.zfs", "not an archive at all, but long enough to hold a header......"));
        Assert.AreEqual(1, fs.Faults.Count);
        StringAssert.Contains(fs.Faults[0], "bad.zfs");
        Assert.AreEqual("from archive", Read(fs, "a.odf"));
        Assert.AreEqual("from folder", Read(fs, "m.txt"));
        Assert.AreEqual(1, fs.Faults.Count);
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
        Assert.AreEqual(1, fs.Faults.Count);
        Assert.AreEqual("ok", Read(fs, "m.txt"));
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
        Assert.AreEqual("a", Read(fs, "a.odf"));
        Assert.IsNull(fs.Find("b.odf"));
        Assert.AreEqual(1, fs.Faults.Count);
        StringAssert.Contains(fs.Faults[0], "b.odf");
        Assert.AreEqual(1, fs.Missing.Count); // the index line that names it
    }

    [TestMethod]
    public void IndexEntryWhoseFileIsMissingIsReportedOnceAndOthersLoad()
    {
        var fs = new GameFileSystem(
            temp.MakeInstall(("misc/m.txt", "ok"), ("startrek.zix", Zix("DIR: misc", "1 gone.txt\n1 m.txt")))
        );
        Assert.IsNull(fs.Find("gone.txt"));
        Assert.IsNull(fs.Find("gone.txt"));
        Assert.AreEqual("ok", Read(fs, "m.txt"));
        Assert.AreEqual(1, fs.Missing.Count);
        StringAssert.Contains(fs.Missing[0], "gone.txt");
        Assert.AreEqual(0, fs.Faults.Count);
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
        Assert.AreEqual("strings", Read(fs, "DYNAMIC_LOCALIZED_STRINGS.H"));
        Assert.AreEqual(0, fs.Missing.Count);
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
        Assert.AreEqual("text", Read(fs, "testobjectives.t"));
        Assert.AreEqual("text", Read(fs, "testobjectives.txt"));
        Assert.AreEqual(0, fs.Missing.Count);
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
        Assert.AreEqual("addon copy", Read(fs, "testobjectives.txt"));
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
        Assert.AreEqual("addon", Read(fs, "x.txt"));
        Assert.AreEqual(0, fs.Missing.Count);
    }

    [TestMethod]
    public void ArchiveInAddonAndNamedByTheIndexIsOpenedOnce()
    {
        var bytes = Build(0, M("a.odf", "a"), M("b.odf", "bb"));
        System.BitConverter.GetBytes((uint)bytes.Length).CopyTo(bytes, 28 + 4 + 36 + 16); // b.odf past the end
        var fs = new GameFileSystem(
            temp.MakeInstall(("addon/x.zfs", Latin1(bytes)), ("startrek.zix", Zix("DIR: addon\\x.zfs", "1 a.odf")))
        );
        Assert.AreEqual(1, fs.Faults.Count);
        Assert.AreEqual(1, fs.Inventory().Count(i => i == "addon/x.zfs::a.odf"));
        Assert.AreEqual(1, fs.Members("x.zfs").Count());
    }

    [TestMethod]
    public void AddonArchiveTextureIsReadByName() =>
        Assert.AreEqual(
            "tga",
            Read(
                new GameFileSystem(temp.MakeInstall(("addon/t.zfs", Latin1(Build(0, M("ship.tga", "tga")))))),
                "ship.tga"
            )
        );

    [TestMethod]
    public void IndexDirThatDoesNotExistIsReportedOnce()
    {
        var fs = new GameFileSystem(temp.MakeInstall(("startrek.zix", Zix("DIR: nowhere", "1 a.txt\n1 b.txt"))));
        Assert.AreEqual(1, fs.Faults.Count);
        StringAssert.Contains(fs.Faults[0], "nowhere");
    }

    [TestMethod]
    public void BadIndexIsReportedAndLooseFilesStillLoad()
    {
        var fs = new GameFileSystem(temp.MakeInstall(("startrek.zix", "garbage"), ("SOD/n.sod", "model")));
        Assert.AreEqual(1, fs.Faults.Count);
        Assert.AreEqual("model", Read(fs, "n.sod"));
    }

    [TestMethod]
    public void InventoryMarksArchiveMembers()
    {
        var fs = Basic();
        CollectionAssert.Contains(fs.Inventory().ToArray(), "assets.zfs::a.odf");
        CollectionAssert.Contains(fs.Inventory().ToArray(), "misc/m.txt");
    }

    [TestMethod]
    public void MembersListsAnArchiveByName()
    {
        var fs = Basic();
        CollectionAssert.AreEqual(new[] { "a.odf" }, fs.Members("ASSETS.ZFS").ToArray());
        Assert.AreEqual(0, fs.Members("nothere.zfs").Count());
    }

    [TestMethod]
    public void MissingIndexFileIsListedInTheAssetCheckAndDoesNotFailIt()
    {
        // The stock install's index names build tools that the install does not hold.
        var game = temp.MakeInstall(("misc/m.trn", "ok"), ("startrek.zix", Zix("DIR: misc", "1 gone.trn")));
        using var w = new CapturedLog();
        Assert.AreEqual(0, AssetCheck.Run(game, new AssetKind[] { new ModelKind() }));
        StringAssert.Contains(w.ToString(), "MISSING index/gone.trn");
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
        Assert.AreEqual(1, code);
        StringAssert.Contains(w.ToString(), "FAIL archive/addon/bad.zfs");
        StringAssert.Contains(w.ToString(), "models/a.sod");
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
        Assert.AreEqual("level one", Latin1(fs.ReadBeside("t.tga", "t.1")!));
        Assert.AreEqual("assets.zfs::t.1", fs.EntryBeside("t.tga", "t.1"));
        Assert.IsNull(fs.ReadBeside("t.tga", "t.2"));
        Assert.IsNull(fs.EntryBeside("t.tga", "t.2"));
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
        Assert.IsNull(fs.ReadBeside("t.tga", "t.1"));
    }

    // A texture of an addon archive reads its levels from the addon layer.
    [TestMethod]
    public void LevelInsideAnAddonArchiveIsReadFromTheAddonLayer()
    {
        var fs = new GameFileSystem(
            temp.MakeInstall(("addon/x.zfs", Latin1(Build(0, M("t.tga", "base"), M("t.1", "addon level")))))
        );
        Assert.AreEqual("addon level", Latin1(fs.ReadBeside("t.tga", "t.1")!));
        Assert.AreEqual("addon/x.zfs::t.1", fs.EntryBeside("t.tga", "t.1"));
        Assert.IsNull(fs.ReadBeside("t.tga", "t.2"));
        Assert.IsNull(fs.EntryBeside("t.tga", "t.2"));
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
        Assert.IsNull(fs.ReadBeside("t.tga", "t.1"));
    }
}
