using System;
using System.IO;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

[TestClass]
public class BmpPaletteTests
{
    // Builds an uncompressed BMP in code (INV-0001) with a 40-byte info header and 4-byte-aligned rows.
    internal static byte[] MakeBmp(int w, int h, int bpp, int compression = 0, int pixelBytes = -1)
    {
        var palette = bpp == 8 ? 1024 : 0;
        var rows = (w * bpp + 31) / 32 * 4 * Math.Abs(h);
        var data = new byte[14 + 40 + palette + (pixelBytes >= 0 ? pixelBytes : rows)];
        data[0] = (byte)'B';
        data[1] = (byte)'M';
        BitConverter.GetBytes(data.Length).CopyTo(data, 2);
        BitConverter.GetBytes(14 + 40 + palette).CopyTo(data, 10);
        BitConverter.GetBytes(40).CopyTo(data, 14);
        BitConverter.GetBytes(w).CopyTo(data, 18);
        BitConverter.GetBytes(h).CopyTo(data, 22);
        data[26] = 1;
        data[28] = (byte)bpp;
        BitConverter.GetBytes(compression).CopyTo(data, 30);

        return data;
    }

    [TestMethod]
    public void ReadsBmpHeader()
    {
        var info = Bmp.Read(MakeBmp(5, 3, 24));
        ((info.Width, info.Height, info.BitsPerPixel)).Should().Be((5, 3, 24));
    }

    [TestMethod]
    public void BottomUpAndTopDownHaveSameSize()
    {
        Bmp.Read(MakeBmp(5, -3, 24)).Height.Should().Be(3);
    }

    [TestMethod]
    public void TruncatedPixelsAreCorrupt()
    {
        FluentActions
            .Invoking(() => Bmp.Read(MakeBmp(5, 3, 24, pixelBytes: 10)))
            .Should()
            .ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void NotBmpIsCorrupt()
    {
        FluentActions.Invoking(() => Bmp.Read(new byte[60])).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void CompressedBmpIsUnsupported()
    {
        FluentActions
            .Invoking(() => Bmp.Read(MakeBmp(5, 3, 8, compression: 1)))
            .Should()
            .ThrowExactly<UnsupportedFormatException>();
    }

    [TestMethod]
    [DataRow(108)]
    [DataRow(124)]
    public void NewerInfoHeaderIsUnsupported(int headerSize)
    {
        var bytes = MakeBmp(5, 3, 24);
        BitConverter.GetBytes(headerSize).CopyTo(bytes, 14);
        FluentActions.Invoking(() => Bmp.Read(bytes)).Should().ThrowExactly<UnsupportedFormatException>();
    }

    [TestMethod]
    public void UnknownPixelDepthIsUnsupported()
    {
        FluentActions.Invoking(() => Bmp.Read(MakeBmp(5, 3, 12))).Should().ThrowExactly<UnsupportedFormatException>();
    }

    [TestMethod]
    [DataRow(0, 3)]
    [DataRow(-1, 3)]
    [DataRow(5, 0)]
    public void NonPositiveWidthOrZeroHeightIsCorrupt(int width, int height)
    {
        var e = FluentActions
            .Invoking(() => Bmp.Read(MakeBmp(width, height, 24)))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain($"{width}x{height}");
    }

    [TestMethod]
    [DataRow(14)]
    [DataRow(20)]
    [DataRow(33)]
    public void HeaderShorterThanInfoBlockIsCorrupt(int length)
    {
        var e = FluentActions
            .Invoking(() => Bmp.Read(MakeBmp(5, 3, 24)[..length]))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("cut off");
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    [DataRow(8)]
    [DataRow(32)]
    public void ReadsSizeAndDepthAtEachUncompressedDepth(int bpp)
    {
        var info = Bmp.Read(MakeBmp(5, 3, bpp));
        ((info.Width, info.Height, info.BitsPerPixel)).Should().Be((5, 3, bpp));
    }

    [TestMethod]
    public void PaletteHolds256Colors()
    {
        var bytes = new byte[768];
        bytes[3] = 10;
        bytes[4] = 20;
        bytes[5] = 30;
        var colors = Palette.Read(bytes);
        ((colors.Count, colors[1].R, colors[1].G, colors[1].B)).Should().Be((256, (byte)10, (byte)20, (byte)30));
    }

    [TestMethod]
    public void PaletteOfOtherSizeIsCorrupt()
    {
        var e = FluentActions
            .Invoking(() => Palette.Read(new byte[100]))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("100");
    }
}
