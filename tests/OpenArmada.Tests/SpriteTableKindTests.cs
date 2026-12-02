using System.IO;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

[TestClass]
public class SpriteTableKindTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    const string Head = "sprite_table\n";

    GameFileSystem Install(params (string Path, string Content)[] files) => new(temp.MakeInstall(files));

    [TestMethod]
    public void ListsEveryTableOfTheSpritesFolderWithItsFolder() =>
        new SpriteTableKind()
            .Enumerate(Install(("Sprites/a.spr", Head), ("Sprites/b.SPR", Head), ("Sprites/readme.txt", "x")))
            .ToArray()
            .Should()
            .BeEquivalentTo(new[] { "Sprites/a.spr", "Sprites/b.SPR" });

    [TestMethod]
    public void LoadResolvesIncludesInTheSpritesFolder()
    {
        var files = Install(("Sprites/m.spr", Head + "@include i.spr\n"), ("Sprites/i.spr", Head + "s t 0 0 1 1\n"));
        var table = (SpriteTable)new SpriteTableKind().Load(files, "Sprites/m.spr");
        table.Sprites.Single().Name.Should().Be("s");
    }

    [TestMethod]
    public void CycleFailsTheTablesInvolvedAndLeavesTheOthersLoadable()
    {
        var files = Install(
            ("Sprites/a.spr", Head + "@include b.spr\n"),
            ("Sprites/b.spr", Head + "@include a.spr\n"),
            ("Sprites/ok.spr", Head + "s t 0 0 1 1\n")
        );
        var kind = new SpriteTableKind();
        FluentActions.Invoking(() => kind.Load(files, "Sprites/a.spr")).Should().ThrowExactly<InvalidDataException>();
        ((SpriteTable)kind.Load(files, "Sprites/ok.spr")).Sprites.Count.Should().Be(1);
    }

    [TestMethod]
    public void MissingIncludeFailsTheTableNamingTheInclude()
    {
        var files = Install(("Sprites/a.spr", Head + "@include gone.spr\n"));
        var e = FluentActions
            .Invoking(() => new SpriteTableKind().Load(files, "Sprites/a.spr"))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("gone.spr");
    }

    [TestMethod]
    public void MissingTextureIsUnresolvedOnceAndNoNote()
    {
        var files = Install(
            ("Sprites/a.spr", Head + "here t_ok 0 0 1 1\nlost t_gone 0 0 1 1\nlost2 t_gone 0 0 1 1\n"),
            ("Textures/RGB/t_ok.tga", "x")
        );
        new SpriteTableKind().Check(files, "Sprites/a.spr").Count.Should().Be(0);
        new SpriteTableKind().Unresolved(files, "Sprites/a.spr").ToArray().Should().Equal(new[] { "t_gone" });
    }

    [TestMethod]
    public void AnimationOfAnotherTableOfTheInstallAnimatesTheSprite()
    {
        var files = Install(
            ("Sprites/anims.spr", Head + "@animation r\noffset 2 1 step\n@auto=row\n@keyframes\n"),
            ("Sprites/a.spr", Head + "s t 0 0 8 8 @anim=r\n"),
            ("Textures/RGB/t.tga", "x")
        );
        var table = (SpriteTable)new SpriteTableKind().Load(files, "Sprites/a.spr");
        table.Frames(table.Sprites[0]).Count.Should().Be(2);
        new SpriteTableKind().Check(files, "Sprites/a.spr").Count.Should().Be(0);
    }

    [TestMethod]
    public void IsFoundByDiscovery() => AssetKind.Discover().Any(k => k is SpriteTableKind).Should().BeTrue();
}
