using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

// Settings files, fonts and cursors, built in code (INV-0001).
[TestClass]
public class InterfaceBinaryFormatTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    static byte[] U32(params uint[] v) => v.SelectMany(System.BitConverter.GetBytes).ToArray();

    // --- settings ---

    [TestMethod]
    public void SettingsListTheirLinesInOrderIncludingNone()
    {
        var s = SettingsFile.Read("m.set", Encoding.ASCII.GetBytes("fed1.bzn\r\nnone \r\nfed2.bzn"));
        CollectionAssert.AreEqual(new[] { "fed1.bzn", "none", "fed2.bzn" }, s.Entries.Select(e => e.Text).ToArray());
        Assert.AreEqual(2, s.Entries[1].Line);
        Assert.AreEqual(0, s.Notes.Count);
    }

    [TestMethod]
    public void SettingsLineThatIsNeitherAMissionNorNoneIsANote()
    {
        var s = SettingsFile.Read("m.set", Encoding.ASCII.GetBytes("fed1.bzn\nwhat is this\n"));
        Assert.AreEqual(2, s.Entries.Count);
        StringAssert.StartsWith(s.Notes.Single(), "m.set:2:");
    }

    [TestMethod]
    public void BinarySettingsAreUnsupportedNotCorrupt() =>
        Assert.ThrowsExactly<UnsupportedFormatException>(() =>
            SettingsFile.Read(
                "shell.set",
                U32(0, 0, 0, 1).Concat(Encoding.ASCII.GetBytes("Player")).Concat(new byte[10]).ToArray()
            )
        );

    [TestMethod]
    [DataRow((byte)8)]
    [DataRow((byte)14)]
    [DataRow((byte)31)]
    public void SettingsWithAControlByteOutsideTheWhitespaceSetAreUnsupported(byte control)
    {
        var e = Assert.ThrowsExactly<UnsupportedFormatException>(() =>
            SettingsFile.Read("s.set", Encoding.ASCII.GetBytes("fed1.bzn").Append(control).ToArray())
        );
        StringAssert.Contains(e.Message, "s.set");
    }

    [TestMethod]
    [DataRow((byte)9)]
    [DataRow((byte)13)]
    public void SettingsWithATabOrCarriageReturnRead(byte control)
    {
        var s = SettingsFile.Read("s.set", Encoding.ASCII.GetBytes("fed1.bzn").Append(control).ToArray());
        Assert.AreEqual("fed1.bzn", s.Entries.Single().Text);
    }

    [TestMethod]
    public void EmptySettingsFileReadsWithNoEntries()
    {
        var s = SettingsFile.Read("s.set", []);
        Assert.AreEqual(0, s.Entries.Count);
        Assert.AreEqual(0, s.Notes.Count);
    }

    // --- fonts ---

    // 256 glyphs of height 2; glyph i has width (i == 65 ? 3 : 0): the letter A is 3x2 with ink at (0,0) and (2,1).
    // aWidth: the width of the letter A (its pixel bytes then all 0); lastWidth: the width glyph 255 declares
    // while it writes no pixel bytes at all, so its run passes the end of the file.
    static byte[] Font(uint count = 256, uint height = 2, int truncate = 0, uint aWidth = 3, uint lastWidth = 0)
    {
        var data = new List<byte>(U32(0x2e31, count, height, 0xff));
        var table = data.Count;
        data.AddRange(new byte[count * 4]);
        for (var i = 0; i < count; i++)
        {
            var offset = U32((uint)data.Count);
            for (var k = 0; k < 4; k++)
            {
                data[table + i * 4 + k] = offset[k];
            }

            if (i == 65)
            {
                data.AddRange(U32(aWidth));
                data.AddRange(aWidth == 3 ? new byte[] { 0, 255, 255, 255, 255, 0 } : new byte[aWidth * height]);
            }
            else if (i == 255 && lastWidth != 0)
            {
                data.AddRange(U32(lastWidth));
            }
            else
            {
                data.AddRange(U32(0));
            }
        }

        return data.Take(data.Count - truncate).ToArray();
    }

    [TestMethod]
    public void FontDecodesGlyphsByCode()
    {
        var f = BitmapFont.Read("f.fnt", Font());
        Assert.AreEqual(2, f.Height);
        Assert.AreEqual(256, f.Glyphs.Count);
        var a = f.Glyphs[65];
        Assert.AreEqual(3, a.Width);
        CollectionAssert.AreEqual(new byte[] { 0, 255, 255, 255, 255, 0 }, a.Pixels);
        Assert.AreEqual(255, f.Transparent);
        Assert.AreEqual(0, f.Glyphs[66].Width);
    }

    [TestMethod]
    public void FontWithMoreGlyphsThanOneByteHoldsIsUnsupported() =>
        Assert.ThrowsExactly<UnsupportedFormatException>(() => BitmapFont.Read("j.fnt", Font(count: 300)));

    [TestMethod]
    public void FontWithACorruptGlyphCountIsCorruptNotUnsupported()
    {
        Assert.ThrowsExactly<InvalidDataException>(() => BitmapFont.Read("f.fnt", Font(count: 0)));
        Assert.ThrowsExactly<InvalidDataException>(() =>
            BitmapFont.Read("f.fnt", U32(0x2e31, 0xFFFFFFF0, 2, 0xff).Concat(new byte[64]).ToArray())
        );
    }

    [TestMethod]
    public void TruncatedFontIsCorrupt() =>
        Assert.ThrowsExactly<InvalidDataException>(() => BitmapFont.Read("f.fnt", Font(truncate: 3)));

    [TestMethod]
    public void FontTallerThan64IsCorrupt()
    {
        var e = Assert.ThrowsExactly<InvalidDataException>(() => BitmapFont.Read("f.fnt", Font(height: 65)));
        StringAssert.Contains(e.Message, "f.fnt");
        Assert.AreEqual(64, BitmapFont.Read("f.fnt", Font(height: 64, aWidth: 0)).Height);
    }

    [TestMethod]
    public void FontWithAGlyphWiderThan64IsCorrupt()
    {
        var e = Assert.ThrowsExactly<InvalidDataException>(() => BitmapFont.Read("f.fnt", Font(aWidth: 65)));
        StringAssert.Contains(e.Message, "glyph 65");
        Assert.AreEqual(64, BitmapFont.Read("f.fnt", Font(aWidth: 64)).Glyphs[65].Width);
    }

    [TestMethod]
    public void FontWithAPixelRunPastTheEndIsCorrupt()
    {
        var e = Assert.ThrowsExactly<InvalidDataException>(() => BitmapFont.Read("f.fnt", Font(lastWidth: 64)));
        StringAssert.Contains(e.Message, "glyph 255");
        StringAssert.Contains(e.Message, "runs past the end of the file");
    }

    [TestMethod]
    public void FontWithoutItsVersionIsCorrupt() =>
        Assert.ThrowsExactly<InvalidDataException>(() => BitmapFont.Read("f.fnt", new byte[40]));

    // --- cursors ---

    // A 2x2 8-bit cursor: palette 0 = red, 1 = blue; rows bottom-up "blue red" then "red red"; AND mask
    // marks the top right pixel transparent.
    static byte[] Cursor(
        ushort hotX = 1,
        ushort hotY = 0,
        ushort type = 2,
        ushort bits = 8,
        uint headerSize = 40,
        bool twoImages = false,
        uint colorCount = 2,
        int rows = 2,
        int width = 2,
        int? dibWidth = null,
        uint compression = 0,
        byte pixelIndex = 0,
        int truncate = 0,
        ushort? images = null
    )
    {
        // header size, width, double height (image plus mask)
        var dib = new List<byte>(U32(headerSize, (uint)(dibWidth ?? width), (uint)(rows * 2)));
        dib.AddRange(System.BitConverter.GetBytes((ushort)1));
        dib.AddRange(System.BitConverter.GetBytes(bits));
        dib.AddRange(U32(compression, 0, 0, 0, colorCount, 0));
        dib.AddRange(new byte[] { 0, 0, 255, 0, 255, 0, 0, 0 }); // BGRA: red, blue
        if (width == 2 && rows == 2)
        {
            // csharpier-ignore-start
            dib.AddRange(new byte[] { 1, 0, 0, 0 });            // bottom row: blue, red (rows padded to 4)
            dib.AddRange(new byte[] { pixelIndex, 0, 0, 0 });   // top row: red, red
            dib.AddRange(new byte[] { 0x00, 0, 0, 0 });         // AND mask bottom row: opaque
            dib.AddRange(new byte[] { 0x40, 0, 0, 0 });         // AND mask top row: second pixel transparent
            // csharpier-ignore-end
        }
        else
        {
            // Any other geometry: every pixel is palette index 0, every mask bit clear.
            var rowBytes = (width + 3) / 4 * 4;
            dib.AddRange(new byte[rowBytes * rows]);
            dib.AddRange(new byte[(width + 31) / 32 * 4 * rows]);
        }

        dib.RemoveRange(dib.Count - truncate, truncate);
        var head = new List<byte>
        {
            0,
            0,
            (byte)type,
            (byte)(type >> 8),
            (byte)(images ?? (twoImages ? 2 : 1)),
            0,
            (byte)width,
            (byte)rows,
            2,
            0,
        };
        head.AddRange(System.BitConverter.GetBytes(hotX));
        head.AddRange(System.BitConverter.GetBytes(hotY));
        head.AddRange(U32((uint)dib.Count, twoImages ? 38u : 22u));
        if (twoImages)
        {
            head.AddRange(head.Skip(6).Take(16).ToArray()); // a second entry naming the same image
        }

        return head.Concat(dib).ToArray();
    }

    [TestMethod]
    public void CursorWithACorruptHeaderSizeIsCorruptNotACrash()
    {
        foreach (var size in new uint[] { 0xFFFFFF00, 0x7FFFFFF0, 39, 5000 })
        {
            var e = Assert.ThrowsExactly<InvalidDataException>(
                () => CursorImage.Read("c.cur", Cursor(headerSize: size)),
                $"header size {size}"
            );
            StringAssert.Contains(e.Message, "c.cur");
        }
    }

    // A colour count with the high bit set reads as unsigned, so it is clamped to 256 like any count above 256.
    // The 2x1 geometry puts the first pixel read 2 bytes before the array on a signed count.
    [TestMethod]
    public void CursorWithAHighBitColorCountIsCutOffNotAnIndexError()
    {
        var e = Assert.ThrowsExactly<InvalidDataException>(() =>
            CursorImage.Read("c.cur", Cursor(rows: 1, colorCount: 0xFFFFFFF0))
        );
        StringAssert.Contains(e.Message, "c.cur");
        StringAssert.Contains(e.Message, "image data is cut off");
    }

    [TestMethod]
    public void CursorColorCountOfZeroOrAboveTheMaximumReadsAs256AndTheTwoEntryPaletteIsCutOff()
    {
        foreach (var count in new uint[] { 0, 257, 0x80000000, 0xFFFFFFFF })
        {
            var e = Assert.ThrowsExactly<InvalidDataException>(
                () => CursorImage.Read("c.cur", Cursor(rows: 1, colorCount: count)),
                $"count {count}"
            );
            StringAssert.Contains(e.Message, "image data is cut off");
        }

        Assert.AreEqual(2, CursorImage.Read("c.cur", Cursor(rows: 1, colorCount: 2)).Width);
    }

    [TestMethod]
    public void CursorShorterThanItsFirstEntryIsCorrupt()
    {
        var e = Assert.ThrowsExactly<InvalidDataException>(() =>
            CursorImage.Read("c.cur", Cursor().Take(21).ToArray())
        );
        StringAssert.Contains(e.Message, "c.cur");
        StringAssert.Contains(e.Message, "cut off before the first image entry");
    }

    [TestMethod]
    public void CursorWithNoImagesIsCorrupt()
    {
        var e = Assert.ThrowsExactly<InvalidDataException>(() => CursorImage.Read("c.cur", Cursor(images: 0)));
        StringAssert.Contains(e.Message, "c.cur");
        StringAssert.Contains(e.Message, "no images");
    }

    [TestMethod]
    public void CursorWhoseBitmapSizeDiffersFromItsDirectoryEntryIsCorrupt()
    {
        var e = Assert.ThrowsExactly<InvalidDataException>(() => CursorImage.Read("c.cur", Cursor(dibWidth: 3)));
        StringAssert.Contains(e.Message, "c.cur");
        StringAssert.Contains(e.Message, "image size differs from its directory entry");
    }

    [TestMethod]
    public void CursorPixelPastItsPaletteIsCorrupt()
    {
        var e = Assert.ThrowsExactly<InvalidDataException>(() => CursorImage.Read("c.cur", Cursor(pixelIndex: 2)));
        StringAssert.Contains(e.Message, "c.cur");
        StringAssert.Contains(e.Message, "palette index 2 of 2");
    }

    [TestMethod]
    public void CursorWithACutOffMaskIsCorrupt()
    {
        var e = Assert.ThrowsExactly<InvalidDataException>(() => CursorImage.Read("c.cur", Cursor(truncate: 4)));
        StringAssert.Contains(e.Message, "c.cur");
        StringAssert.Contains(e.Message, "image data is cut off");
    }

    [TestMethod]
    public void CompressedCursorIsUnsupported()
    {
        var e = Assert.ThrowsExactly<UnsupportedFormatException>(() =>
            CursorImage.Read("c.cur", Cursor(compression: 1))
        );
        StringAssert.Contains(e.Message, "c.cur");
        StringAssert.Contains(e.Message, "only uncompressed 8-bit is decoded");
    }

    [TestMethod]
    public void CursorSizeByteOfZeroReadsAs256()
    {
        var wide = CursorImage.Read("c.cur", Cursor(width: 256, rows: 1));
        Assert.AreEqual((256, 1), (wide.Width, wide.Height));
        var tall = CursorImage.Read("c.cur", Cursor(rows: 256));
        Assert.AreEqual((2, 256), (tall.Width, tall.Height));
    }

    [TestMethod]
    public void CursorWithAHighBitColorCountIsOneFailEntryOfTheAssetCheck()
    {
        var game = temp.MakeInstall(
            ("cursors/bad.cur", Encoding.Latin1.GetString(Cursor(rows: 1, colorCount: 0xFFFFFFF0)))
        );
        using var log = new CapturedLog();
        Assert.AreEqual(1, OpenArmada.Assets.AssetCheck.Run(game, [new OpenArmada.Assets.CursorKind()]));
        var fails = log.Lines.Where(l => l.Contains("FAIL cursors/")).ToList();
        Assert.AreEqual(1, fails.Count, log.Text);
        StringAssert.Contains(fails[0], "cursors/bad.cur");
        StringAssert.Contains(fails[0], "image data is cut off");
    }

    [TestMethod]
    public void CursorWithSeveralImagesNotesThatOnlyTheFirstIsRead()
    {
        var c = CursorImage.Read("c.cur", Cursor(twoImages: true));
        StringAssert.Contains(c.Notes.Single(), "2 images");
        Assert.AreEqual(0, CursorImage.Read("c.cur", Cursor()).Notes.Count);
    }

    [TestMethod]
    public void CursorHotspotOutsideTheImageIsANote() =>
        StringAssert.Contains(CursorImage.Read("c.cur", Cursor(hotX: 5)).Notes.Single(), "hotspot");

    [TestMethod]
    public void CursorDecodesPixelsMaskAndHotspot()
    {
        var c = CursorImage.Read("c.cur", Cursor());
        Assert.AreEqual((2, 2, 1, 0), (c.Width, c.Height, c.HotspotX, c.HotspotY));
        // csharpier-ignore
        CollectionAssert.AreEqual(new byte[]
        {
            255, 0, 0, 255,  255, 0, 0, 0,   // top row: red, red but transparent
            0, 0, 255, 255,  255, 0, 0, 255, // bottom row: blue, red
        }, c.Rgba);
    }

    [TestMethod]
    public void CursorOfAnotherDepthIsUnsupported() =>
        Assert.ThrowsExactly<UnsupportedFormatException>(() => CursorImage.Read("c.cur", Cursor(bits: 24)));

    [TestMethod]
    public void IconIsNotACursorAndTruncationIsCorrupt()
    {
        Assert.ThrowsExactly<InvalidDataException>(() => CursorImage.Read("c.cur", Cursor(type: 1)));
        Assert.ThrowsExactly<InvalidDataException>(() => CursorImage.Read("c.cur", Cursor().Take(60).ToArray()));
    }
}
