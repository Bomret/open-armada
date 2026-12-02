using System.IO;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;

namespace OpenArmada.Tests;

[TestClass]
public class GameFileSystemTests
{
    // Per-test temp folders and installs, deleted by CleanUp; one instance per test, so nothing is shared.
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    [TestMethod]
    public void FindIgnoresCaseAndSeparatorOfRequestedName()
    {
        var fs = new GameFileSystem(temp.MakeInstall(("SOD/Fente.sod", "x")));
        fs.Find(@"SOD\Fente.sod").Should().NotBeNull();
        fs.Find("sod/FENTE.SOD").Should().NotBeNull();
    }

    [TestMethod]
    public void FindIgnoresCaseOfFoldersAndFilesOnDisk()
    {
        // On a case-sensitive file system the on-disk case differs from every request.
        var fs = new GameFileSystem(temp.MakeInstall(("SOD/Deep Dir/FeNtE.SoD", "x")));
        fs.ReadAllBytes("sod\\deep dir\\fente.sod").Length.Should().Be(1);
    }

    [TestMethod]
    public void FindReturnsNullForMissingFile()
    {
        var fs = new GameFileSystem(temp.MakeInstall());
        fs.Find("SOD/none.sod").Should().BeNull();
    }

    [TestMethod]
    public void BareNameFullColorTextureBeatsEightBit()
    {
        var fs = new GameFileSystem(temp.MakeInstall(("Textures/Index8/a.tga", "8"), ("Textures/RGB/a.tga", "rgb")));
        System.Text.Encoding.ASCII.GetString(fs.ReadAllBytes("A.TGA")).Should().Be("rgb");
    }

    [TestMethod]
    public void BareNameMainModelFolderBeatsSoftwareCopy()
    {
        var fs = new GameFileSystem(temp.MakeInstall(("SOD/Software/m.sod", "soft"), ("SOD/m.sod", "main")));
        System.Text.Encoding.ASCII.GetString(fs.ReadAllBytes("m.sod")).Should().Be("main");
    }

    [TestMethod]
    public void ListNamesFilesAcrossFoldersOnceEach()
    {
        var fs = new GameFileSystem(
            temp.MakeInstall(
                ("SOD/B.SOD", "1"),
                ("SOD/Software/b.sod", "2"),
                ("SOD/Software/c.sod", "3"),
                ("SOD/x.txt", "4")
            )
        );
        fs.List(".sod", "SOD", "SOD/Software").ToArray().Should().BeEquivalentTo(new[] { "B.SOD", "c.sod" });
    }

    [TestMethod]
    public void InventoryHoldsEveryFile()
    {
        var fs = new GameFileSystem(temp.MakeInstall(("SOD/a.sod", "1"), ("Textures/RGB/b.tga", "2")));
        fs.Inventory().ToArray().Should().BeEquivalentTo(new[] { "SOD/a.sod", "Textures/RGB/b.tga" });
    }

    [TestMethod]
    public void FolderWithoutSodIsNotAnInstall()
    {
        var dir = temp.MakeDir();
        FluentActions.Invoking(() => new GameFileSystem(dir)).Should().ThrowExactly<DirectoryNotFoundException>();
    }

    [TestMethod]
    public void SodEntryThatIsAFileIsNotAnInstall()
    {
        var dir = temp.MakeDir();
        File.WriteAllText(Path.Combine(dir, "SOD"), "x");
        FluentActions.Invoking(() => new GameFileSystem(dir)).Should().ThrowExactly<DirectoryNotFoundException>();
    }

    [TestMethod]
    public void RootThatIsAFileIsNotAnInstall()
    {
        var file = Path.Combine(temp.MakeDir(), "game");
        File.WriteAllText(file, "x");
        FluentActions.Invoking(() => new GameFileSystem(file)).Should().ThrowExactly<DirectoryNotFoundException>();
    }

    [TestMethod]
    public void BareModelNameIgnoresTextureFolders()
    {
        var fs = new GameFileSystem(temp.MakeInstall(("Textures/RGB/x.sod", "tex"), ("SOD/x.sod", "model")));
        System.Text.Encoding.ASCII.GetString(fs.ReadAllBytes("x.sod")).Should().Be("model");
    }

    [TestMethod]
    public void BareTextureNameIgnoresModelFolders()
    {
        var fs = new GameFileSystem(temp.MakeInstall(("SOD/x.tga", "model")));
        fs.Find("x.tga").Should().BeNull();
    }

    // An install at <parent>/game with a folder "SOD/Software" holding x.sod, and a file secret.txt in
    // <parent>, outside the install. Returns the install and the full path of the secret.
    (GameFileSystem Install, string Secret) InstallBesideSecret()
    {
        var parent = temp.MakeDir();
        Directory.CreateDirectory(Path.Combine(parent, "game", "SOD", "Software"));
        File.WriteAllText(Path.Combine(parent, "game", "SOD", "Software", "x.sod"), "x");
        var secret = Path.Combine(parent, "secret.txt");
        File.WriteAllText(secret, "secret");

        return (new GameFileSystem(Path.Combine(parent, "game")), secret);
    }

    // A name that leaves the install, starts at a root, is empty, or names a folder is not found by any lookup.
    // No row depends on the platform's separator: both separators are spelled out.
    [TestMethod]
    [DataRow("../secret.txt")]
    [DataRow("..\\secret.txt")]
    [DataRow("SOD/../../secret.txt")]
    [DataRow("SOD\\..\\..\\secret.txt")]
    [DataRow("SOD/Software/../../../secret.txt")]
    [DataRow("SOD/../SOD/Software/x.sod")]
    [DataRow("..")]
    [DataRow("/secret.txt")]
    [DataRow("\\secret.txt")]
    [DataRow("//secret.txt")]
    [DataRow("/x")]
    [DataRow("")]
    [DataRow("SOD")]
    [DataRow("SOD/")]
    [DataRow("SOD\\Software")]
    public void NameThatLeavesTheInstallOrIsNotAFileIsNotFound(string name)
    {
        var (fs, _) = InstallBesideSecret();
        fs.Find(name).Should().BeNull();
        fs.Entry(name).Should().BeNull();
        fs.ReadByPath(name).Should().BeNull();
        var e = FluentActions
            .Invoking(() => fs.ReadAllBytes(name))
            .Should()
            .ThrowExactly<FileNotFoundException>()
            .Which;
        e.Message.Should().Contain($"'{name}' is not in the install");
    }

    // The full path of a file outside the install is rooted on every platform (a drive letter on Windows).
    [TestMethod]
    public void RootedFullPathOfAFileOutsideTheInstallIsNotFound()
    {
        var (fs, secret) = InstallBesideSecret();
        Path.IsPathRooted(secret).Should().BeTrue();
        fs.Find(secret).Should().BeNull();
        fs.Entry(secret).Should().BeNull();
        fs.ReadByPath(secret).Should().BeNull();
        var e = FluentActions
            .Invoking(() => fs.ReadAllBytes(secret))
            .Should()
            .ThrowExactly<FileNotFoundException>()
            .Which;
        e.Message.Should().Contain("is not in the install");
    }

    // The install's own file is found by the same lookups, so the rows above fail for the name, not the setup.
    [TestMethod]
    public void FileInsideTheInstallIsFoundByEveryLookup()
    {
        var (fs, _) = InstallBesideSecret();
        fs.Find("SOD/Software/x.sod").Should().NotBeNull();
        fs.Entry("SOD/Software/x.sod").Should().NotBeNull();
        fs.ReadByPath("SOD\\Software\\x.sod").Should().NotBeNull();
        fs.ReadAllBytes("SOD/Software/x.sod").Length.Should().Be(1);
    }
}
