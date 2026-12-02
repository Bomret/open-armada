using System.IO;
using System.Linq;
using System.Text;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

[TestClass]
public class ImageSoundKindTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    // Binary fixtures go through TempInstall's one-byte-per-char text.
    static string S(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    string Dir(params (string Path, byte[] Bytes)[] files) =>
        temp.MakeInstall(files.Select(f => (f.Path, S(f.Bytes))).ToArray());

    GameFileSystem Install(params (string Path, byte[] Bytes)[] files) => new(Dir(files));

    static byte[] Tga(int size) => TgaTests.Make(size, size, 24);

    [TestMethod]
    public void TexturesListBothFoldersWithoutMipLevels()
    {
        var fs = Install(
            ("Textures/RGB/a.tga", Tga(8)),
            ("Textures/RGB/a.1", Tga(4)),
            ("Textures/Index8/b.TGA", TgaTests.Make(4, 4, 8, 1))
        );
        new TextureKind().Enumerate(fs).ToArray().Should().BeEquivalentTo(new[] { "a.tga", "b.TGA" });
    }

    [TestMethod]
    public void EightBitTextureShadowedByFullColorOneIsListedWithItsFolder()
    {
        var fs = Install(
            ("Textures/RGB/a.tga", Tga(8)),
            ("Textures/Index8/a.tga", TgaTests.Make(8, 8, 8, 1)),
            ("Textures/Index8/a.1", TgaTests.Make(4, 4, 8, 1))
        );
        var kind = new TextureKind();
        kind.Enumerate(fs).ToArray().Should().BeEquivalentTo(new[] { "a.tga", "Textures/Index8/a.tga" });
        var t = (TextureAsset)kind.Load(fs, "Textures/Index8/a.tga");
        ((t.Base.Info.Indexed, t.Mips.Count)).Should().Be((true, 1));
    }

    // A level in a format the reader does not read, such as run-length true color (type 10).
    static byte[] UnsupportedLevel(int size)
    {
        var bytes = Tga(size);
        bytes[2] = 10;

        return bytes;
    }

    [TestMethod]
    public void UnsupportedMipLevelIsReportedNamingTheLevel()
    {
        var fs = Install(("Textures/RGB/a.tga", Tga(8)), ("Textures/RGB/a.1", UnsupportedLevel(4)));
        var e = FluentActions
            .Invoking(() => new TextureKind().Load(fs, "a.tga"))
            .Should()
            .ThrowExactly<UnsupportedFormatException>()
            .Which;
        e.Message.Should().StartWith("a.1: ");
        e.Message.Should().Contain("TGA image type 10");
    }

    [TestMethod]
    public void UnsupportedLaterMipLevelNamesThatLevel()
    {
        var fs = Install(
            ("Textures/RGB/a.tga", Tga(8)),
            ("Textures/RGB/a.1", Tga(4)),
            ("Textures/RGB/a.2", UnsupportedLevel(2))
        );
        var e = FluentActions
            .Invoking(() => new TextureKind().Load(fs, "a.tga"))
            .Should()
            .ThrowExactly<UnsupportedFormatException>()
            .Which;
        e.Message.Should().StartWith("a.2: ");
    }

    [TestMethod]
    public void ReadsListTheBaseAndEachLevelOfAGoodChain()
    {
        var fs = Install(("Textures/RGB/a.tga", Tga(8)), ("Textures/RGB/a.1", Tga(4)), ("Textures/RGB/a.2", Tga(2)));
        new TextureKind()
            .Reads(fs, "a.tga")
            .ToArray()
            .Should()
            .Equal(new[] { "Textures/RGB/a.tga", "Textures/RGB/a.1", "Textures/RGB/a.2" });
    }

    [TestMethod]
    public void ReadsSkipAMipChainThatFailsAndListOnlyTheBase()
    {
        var fs = Install(
            ("Textures/RGB/a.tga", Tga(8)),
            ("Textures/RGB/a.1", Tga(4)),
            ("Textures/RGB/a.2", UnsupportedLevel(2))
        );
        new TextureKind().Reads(fs, "a.tga").ToArray().Should().Equal(new[] { "Textures/RGB/a.tga" });
    }

    // The classification agrees with the texture: a level that ends the chain by its size is not loaded.
    [TestMethod]
    public void LevelThatEndsTheChainBySizeIsClassifiedKnownButNotLoaded()
    {
        using var w = new CapturedLog();
        AssetCheck.Run(
            Dir(("Textures/RGB/a.tga", Tga(8)), ("Textures/RGB/a.1", Tga(4)), ("Textures/RGB/a.2", Tga(3))),
            new AssetKind[] { new TextureKind() }
        );
        w.ToString().Should().Contain("NOT LOADED Textures/RGB/a.2: texture extras");
    }

    // The asset check's decode step loads the texture Check just loaded; that load reads no file again.
    [TestMethod]
    public void SecondLoadOfTheSameTextureReturnsTheFirstLoad()
    {
        var fs = Install(("Textures/RGB/a.tga", Tga(8)), ("Textures/RGB/a.1", Tga(4)));
        var kind = new TextureKind();
        kind.Load(fs, "a.tga").Should().BeSameAs(kind.Load(fs, "a.tga"));
    }

    [TestMethod]
    public void TextureOfTheSameNameInAnotherInstallIsLoadedFromThatInstall()
    {
        var kind = new TextureKind();
        kind.Load(Install(("Textures/RGB/a.tga", Tga(8))), "a.tga");
        ((TextureAsset)kind.Load(Install(("Textures/RGB/a.tga", Tga(4))), "a.tga")).Base.Info.Width.Should().Be(4);
    }

    // An override texture takes its mip levels from the override layer, never the stock texture's levels.
    [TestMethod]
    public void OverrideTextureReadsNoMipLevelOfTheStockTexture()
    {
        var fs = Install(("addon/a.tga", Tga(8)), ("Textures/RGB/a.tga", Tga(16)), ("Textures/RGB/a.1", Tga(4)));
        ((TextureAsset)new TextureKind().Load(fs, "a.tga")).Mips.Count.Should().Be(0);
    }

    [TestMethod]
    public void TextureHoldsItsMipLevelsInOrder()
    {
        var fs = Install(("Textures/RGB/a.tga", Tga(8)), ("Textures/RGB/a.1", Tga(4)), ("Textures/RGB/a.2", Tga(2)));
        var t = (TextureAsset)new TextureKind().Load(fs, "a.tga");
        t.Mips.Select(m => m.Name).ToArray().Should().Equal(new[] { "a.1", "a.2" });
    }

    [TestMethod]
    public void MipLevelsStopAtTheFirstMissingSuffixUpToNine()
    {
        var files = new[] { ("Textures/RGB/a.tga", Tga(512)) }.Concat(
            new[] { 1, 2, 3, 4, 6 }.Select(i => ($"Textures/RGB/a.{i}", Tga(512 >> i)))
        );
        var t = (TextureAsset)new TextureKind().Load(Install(files.ToArray()), "a.tga");
        t.Mips.Count.Should().Be(4);
    }

    [TestMethod]
    public void NineMipLevelsAreAllRead()
    {
        var files = new[] { ("Textures/RGB/a.tga", Tga(512)) }.Concat(
            Enumerable.Range(1, 9).Select(i => ($"Textures/RGB/a.{i}", Tga(512 >> i)))
        );
        var t = (TextureAsset)new TextureKind().Load(Install(files.ToArray()), "a.tga");
        t.Mips.Count.Should().Be(9);
    }

    [TestMethod]
    public void MipChainEndsAtTheFirstLevelNotHalfTheSizeOfThePrevious()
    {
        // The install ships such files (a 32x32 base with a 128x128 level 1): level 1 and the ones after it are no part of the texture.
        var fs = Install(
            ("Textures/RGB/a.tga", Tga(8)),
            ("Textures/RGB/a.1", Tga(4)),
            ("Textures/RGB/a.2", Tga(3)),
            ("Textures/RGB/a.3", Tga(1))
        );
        var t = (TextureAsset)new TextureKind().Load(fs, "a.tga");
        t.Mips.Select(m => m.Name).ToArray().Should().Equal(new[] { "a.1" });
    }

    [TestMethod]
    public void MipChainMismatchIsANoteNamingLevelSizeAndExpectedSize()
    {
        var fs = Install(("Textures/RGB/a.tga", Tga(8)), ("Textures/RGB/a.1", Tga(3)));
        var t = (TextureAsset)new TextureKind().Load(fs, "a.tga");
        t.Notes.Single().Should().Be("level a.1 is 3x3, expected 4x4");
    }

    [TestMethod]
    public void MipChainMismatchIsPrintedAsANoteAndDoesNotFailTheCheck()
    {
        var dir = Dir(("Textures/RGB/a.tga", Tga(8)), ("Textures/RGB/a.1", Tga(3)));
        using var output = new CapturedLog();
        var code = AssetCheck.Run(dir, new AssetKind[] { new TextureKind() });
        output.ToString().Should().Contain("NOTE textures/a.tga: level a.1 is 3x3, expected 4x4");
        output.ToString().Should().Contain("textures: 1 loaded, 0 unsupported, 0 failed");
        code.Should().Be(0);
    }

    [TestMethod]
    public void NoteIsPrintedEvenWhenTheDecoderRejectsTheTexture()
    {
        var dir = Dir(("Textures/RGB/a.tga", Tga(8)), ("Textures/RGB/a.1", Tga(3)));
        using var output = new CapturedLog();
        var code = AssetCheck.Run(
            dir,
            new AssetKind[] { new TextureKind() },
            (kind, files, name) => throw new InvalidDataException("Godot cannot decode it")
        );
        output.ToString().Should().Contain("NOTE textures/a.tga: level a.1 is 3x3, expected 4x4");
        output.ToString().Should().Contain("FAIL textures/a.tga: Godot cannot decode it");
        code.Should().Be(1);
    }

    [TestMethod]
    public void NonSquareMipChainKeepsASideAtOneAndKeepsHalving()
    {
        var fs = Install(
            ("Textures/RGB/a.tga", TgaTests.Make(8, 2, 24)),
            ("Textures/RGB/a.1", TgaTests.Make(4, 1, 24)),
            ("Textures/RGB/a.2", TgaTests.Make(2, 1, 24)),
            ("Textures/RGB/a.3", TgaTests.Make(1, 1, 24))
        );
        var t = (TextureAsset)new TextureKind().Load(fs, "a.tga");
        t.Mips.Count.Should().Be(3);
    }

    [TestMethod]
    public void DecoderThatThrowsFailsOnlyItsAsset()
    {
        var dir = Dir(("sounds/ok.wav", WavTests.Make()), ("sounds/godot-rejects.wav", WavTests.Make()));
        using var output = new CapturedLog();
        var code = AssetCheck.Run(
            dir,
            new AssetKind[] { new SoundKind() },
            (kind, files, name) =>
            {
                if (name.Contains("godot-rejects"))
                    throw new InvalidDataException("Godot cannot decode it (ErrFileCorrupt)");
            }
        );
        output.ToString().Should().Contain("FAIL sounds/sounds/godot-rejects.wav: Godot cannot decode it");
        output.ToString().Should().Contain("sounds: 1 loaded, 0 unsupported, 1 failed");
        code.Should().Be(1);
    }

    [TestMethod]
    public void DecoderDoesNotRunOnAnAssetTheReaderRejected()
    {
        var dir = Dir(("sounds/cut.wav", WavTests.Make(declared: 100)));
        var decoded = 0;
        AssetCheck.Run(dir, new AssetKind[] { new SoundKind() }, (kind, files, name) => decoded++);
        decoded.Should().Be(0);
    }

    [TestMethod]
    public void RootSplashBitmapBelongsToTheBitmapsKind()
    {
        var bmp = BmpPaletteTests.MakeBmp(2, 2, 24);
        var fs = Install(("splash.bmp", bmp), ("other.bmp", bmp));
        var kind = new BitmapKind();
        kind.Enumerate(fs).ToArray().Should().Equal(new[] { "splash.bmp" });
        ((OpenArmada.Formats.BmpInfo)kind.Load(fs, "splash.bmp")).Width.Should().Be(2);
    }

    [TestMethod]
    public void BaseOnlyLoadIgnoresMipLevels()
    {
        var fs = Install(("Textures/RGB/a.tga", Tga(8)), ("Textures/RGB/a.1", new byte[4]));
        new TextureKind().LoadBase(fs, "a.tga").Info.Width.Should().Be(8);
    }

    [TestMethod]
    public void CorruptMipLevelNamesTheLevel()
    {
        var fs = Install(("Textures/RGB/a.tga", Tga(8)), ("Textures/RGB/a.1", new byte[4]));
        var e = FluentActions
            .Invoking(() => new TextureKind().Load(fs, "a.tga"))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("a.1");
    }

    [TestMethod]
    public void MipLevelsComeFromTheFolderOfTheTexture()
    {
        var fs = Install(
            ("Textures/Index8/a.tga", TgaTests.Make(8, 8, 8, 1)),
            ("Textures/Index8/a.1", TgaTests.Make(4, 4, 8, 1))
        );
        ((TextureAsset)new TextureKind().Load(fs, "a.tga")).Mips.Count.Should().Be(1);
    }

    [TestMethod]
    public void BitmapsListEveryFolderBelowBitmapsAndBzn()
    {
        var bmp = BmpPaletteTests.MakeBmp(2, 2, 24);
        var fs = Install(
            ("bitmaps/a/x.bmp", bmp),
            ("bitmaps/a/deep/y.BMP", bmp),
            ("bzn/m.bmp", bmp),
            ("bmp/launcher.bmp", bmp),
            ("Textures/RGB/z.bmp", bmp)
        );
        new BitmapKind()
            .Enumerate(fs)
            .ToArray()
            .Should()
            .BeEquivalentTo(new[] { "bitmaps/a/x.bmp", "bitmaps/a/deep/y.BMP", "bzn/m.bmp" });
    }

    [TestMethod]
    public void BitmapLoadsByItsNameWithFolder()
    {
        var fs = Install(("bitmaps/a/x.bmp", BmpPaletteTests.MakeBmp(2, 2, 24)));
        ((OpenArmada.Formats.BmpInfo)new BitmapKind().Load(fs, "bitmaps/a/x.bmp")).Width.Should().Be(2);
    }

    [TestMethod]
    public void PalettesListRootAndTextureFolder()
    {
        var pal = new byte[768];
        var fs = Install(("Armada.pal", pal), ("Textures/RGB/StarTrek.pal", pal), ("Textures/Index8/other.pal", pal));
        new PaletteKind().Enumerate(fs).ToArray().Should().BeEquivalentTo(new[] { "Armada.pal", "StarTrek.pal" });
        ((System.Collections.Generic.IReadOnlyList<(byte, byte, byte)>)new PaletteKind().Load(fs, "StarTrek.pal"))
            .Count.Should()
            .Be(256);
    }

    [TestMethod]
    public void SoundsListEverySubfolderOfSounds()
    {
        var wav = WavTests.Make();
        var fs = Install(
            ("sounds/effects/a.wav", wav),
            ("sounds/voiceover/ingame/b.WAV", wav),
            ("wav/launcher.wav", wav)
        );
        new SoundKind()
            .Enumerate(fs)
            .ToArray()
            .Should()
            .BeEquivalentTo(new[] { "sounds/effects/a.wav", "sounds/voiceover/ingame/b.WAV" });
    }

    [TestMethod]
    public void BrokenSoundIsReportedAloneAndTheRestLoad()
    {
        var dir = Dir(
            ("sounds/ok.wav", WavTests.Make()),
            ("sounds/cut.wav", WavTests.Make(declared: 100)),
            ("sounds/adpcm.wav", WavTests.Make(format: 2))
        );
        using var output = new CapturedLog();
        var code = AssetCheck.Run(dir, new AssetKind[] { new SoundKind() });
        var text = output.ToString();
        text.Should().Contain("FAIL sounds/sounds/cut.wav");
        text.Should().Contain("UNSUPPORTED sounds/sounds/adpcm.wav");
        text.Should().Contain("sounds: 1 loaded, 1 unsupported, 1 failed");
        code.Should().NotBe(0);
    }
}
