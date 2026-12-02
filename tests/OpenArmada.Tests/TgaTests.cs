using System;
using System.IO;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

[TestClass]
public class TgaTests
{
    // Builds an uncompressed TGA in code (INV-0001): type 2 = true color, type 1 = color-mapped (256 entries of 24 bits).
    internal static byte[] Make(int w, int h, int bpp, byte type = 2, int pixelBytes = -1, int idLength = 0)
    {
        var mapped = type == 1;
        var header = new byte[18];
        header[0] = (byte)idLength;
        header[1] = (byte)(mapped ? 1 : 0);
        header[2] = type;
        if (mapped)
        {
            header[5] = 0;
            header[6] = 1;
            header[7] = 24;
        } // 256 entries, 24 bits each

        header[12] = (byte)w;
        header[13] = (byte)(w >> 8);
        header[14] = (byte)h;
        header[15] = (byte)(h >> 8);
        header[16] = (byte)bpp;
        var map = mapped ? 768 : 0;
        var pixels = pixelBytes >= 0 ? pixelBytes : w * h * bpp / 8;
        var all = new byte[18 + idLength + map + pixels];
        header.CopyTo(all, 0);

        return all;
    }

    [TestMethod]
    public void ReadsTrueColorHeader()
    {
        var info = Tga.Read(Make(4, 2, 24));
        ((info.Width, info.Height, info.BitsPerPixel, info.Indexed)).Should().Be((4, 2, 24, false));
    }

    [TestMethod]
    public void ReadsColorMappedHeader()
    {
        var info = Tga.Read(Make(4, 4, 8, type: 1));
        ((info.Width, info.Height, info.BitsPerPixel, info.Indexed)).Should().Be((4, 4, 8, true));
    }

    [TestMethod]
    public void TruncatedPixelDataIsCorrupt()
    {
        FluentActions
            .Invoking(() => Tga.Read(Make(4, 4, 24, pixelBytes: 10)))
            .Should()
            .ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void ShortHeaderIsCorrupt()
    {
        FluentActions.Invoking(() => Tga.Read(new byte[5])).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void UnknownImageTypeIsUnsupported()
    {
        var bytes = Make(4, 4, 24);
        bytes[2] = 10; // run-length true color
        FluentActions.Invoking(() => Tga.Read(bytes)).Should().ThrowExactly<UnsupportedFormatException>();
    }

    [TestMethod]
    public void ZeroSizeIsCorrupt()
    {
        FluentActions.Invoking(() => Tga.Read(Make(0, 4, 24))).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void ColorMappedWithoutColorMapIsCorrupt()
    {
        var bytes = Make(4, 4, 8, type: 1);
        bytes[1] = 0;
        FluentActions.Invoking(() => Tga.Read(bytes)).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void ColorMapEntriesOtherThan24BitsAreUnsupported()
    {
        var bytes = Make(4, 4, 8, type: 1);
        bytes[7] = 16;
        FluentActions.Invoking(() => Tga.Read(bytes)).Should().ThrowExactly<UnsupportedFormatException>();
    }

    [TestMethod]
    public void CutOffColorMapIsCorrupt()
    {
        FluentActions
            .Invoking(() => Tga.Read(Make(4, 4, 8, type: 1)[..100]))
            .Should()
            .ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void UnknownPixelDepthIsUnsupported()
    {
        FluentActions.Invoking(() => Tga.Read(Make(2, 2, 12))).Should().ThrowExactly<UnsupportedFormatException>();
    }

    [TestMethod]
    public void ColorMappedImageOtherThan8BitIsUnsupported()
    {
        var e = FluentActions
            .Invoking(() => Tga.Read(Make(4, 4, 16, type: 1)))
            .Should()
            .ThrowExactly<UnsupportedFormatException>()
            .Which;
        e.Message.Should().Contain("16 bits per pixel");
    }

    [TestMethod]
    public void ReadsTrueColor32BitHeader()
    {
        var info = Tga.Read(Make(4, 2, 32));
        ((info.Width, info.Height, info.BitsPerPixel, info.Indexed)).Should().Be((4, 2, 32, false));
    }

    [TestMethod]
    public void ImageIdCountsInTheSizeTheFileNeeds()
    {
        var info = Tga.Read(Make(4, 2, 24, idLength: 7));
        ((info.Width, info.Height)).Should().Be((4, 2));
    }

    [TestMethod]
    public void FileOneByteShortOfHeaderIdAndPixelsIsCutOff()
    {
        var bytes = Make(4, 2, 24, idLength: 7)[..^1];
        var e = FluentActions.Invoking(() => Tga.Read(bytes)).Should().ThrowExactly<InvalidDataException>().Which;
        e.Message.Should().Contain("cut off");
    }
}
