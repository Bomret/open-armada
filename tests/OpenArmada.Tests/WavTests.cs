using System;
using System.IO;
using System.Linq;
using System.Text;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

[TestClass]
public class WavTests
{
    // Builds a WAV in code (INV-0001). `declared` is the data chunk size the header claims; `actual` the bytes that follow.
    internal static byte[] Make(
        int rate = 22050,
        int channels = 1,
        int bits = 16,
        int format = 1,
        int declared = 8,
        int actual = 8,
        int? byteRate = null,
        int? blockAlign = null,
        int fmtSize = 16
    )
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms, Encoding.ASCII);
        w.Write("RIFF"u8.ToArray());
        w.Write(36 + actual);
        w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray());
        w.Write(fmtSize);
        w.Write((short)format);
        w.Write((short)channels);
        w.Write(rate);
        w.Write(byteRate ?? rate * channels * bits / 8);
        w.Write((short)(blockAlign ?? channels * bits / 8));
        w.Write((short)bits);
        for (var i = 16; i < fmtSize; i++)
        {
            w.Write((byte)0);
        }

        w.Write("data"u8.ToArray());
        w.Write(declared);
        w.Write(new byte[actual]);

        return ms.ToArray();
    }

    [TestMethod]
    public void ReadsFormatAndData()
    {
        var wav = Wav.Read(Make(rate: 11025, channels: 2, bits: 8, declared: 6, actual: 6));
        ((wav.SampleRate, wav.Channels, wav.BitsPerSample, wav.Data.Length)).Should().Be((11025, 2, 8, 6));
    }

    [TestMethod]
    public void SkipsOddFormatChunkExtension()
    {
        Wav.Read(Make(fmtSize: 18)).SampleRate.Should().Be(22050);
    }

    [TestMethod]
    public void OddSizedChunkBeforeDataIsSkippedWithItsPadByte()
    {
        var bytes = Make();
        var junk = new byte[] { (byte)'j', (byte)'u', (byte)'n', (byte)'k', 3, 0, 0, 0, 1, 2, 3, 0 };
        var withJunk = bytes[..36].Concat(junk).Concat(bytes[36..]).ToArray();
        Wav.Read(withJunk).Data.Length.Should().Be(8);
    }

    [TestMethod]
    public void TruncatedDataChunkIsCorrupt()
    {
        var e = FluentActions
            .Invoking(() => Wav.Read(Make(declared: 100, actual: 8)))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("100");
    }

    [TestMethod]
    public void AdpcmIsUnsupported()
    {
        FluentActions.Invoking(() => Wav.Read(Make(format: 2))).Should().ThrowExactly<UnsupportedFormatException>();
    }

    [TestMethod]
    public void UnknownFormatTagIsUnsupported()
    {
        FluentActions.Invoking(() => Wav.Read(Make(format: 0x55))).Should().ThrowExactly<UnsupportedFormatException>();
    }

    [TestMethod]
    public void SampleSizeOtherThan8Or16IsUnsupported()
    {
        FluentActions
            .Invoking(() => Wav.Read(Make(bits: 24, declared: 6, actual: 6)))
            .Should()
            .ThrowExactly<UnsupportedFormatException>();
    }

    [TestMethod]
    public void MoreThanTwoChannelsAreUnsupported()
    {
        FluentActions
            .Invoking(() => Wav.Read(Make(channels: 6, declared: 12, actual: 12)))
            .Should()
            .ThrowExactly<UnsupportedFormatException>();
    }

    [TestMethod]
    public void ByteRateDisagreeingWithFormatIsCorrupt()
    {
        FluentActions.Invoking(() => Wav.Read(Make(byteRate: 5))).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void BlockAlignDisagreeingWithFormatIsCorrupt()
    {
        FluentActions.Invoking(() => Wav.Read(Make(blockAlign: 3))).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void DataNotWholeFramesIsCorrupt()
    {
        FluentActions
            .Invoking(() => Wav.Read(Make(declared: 7, actual: 7)))
            .Should()
            .ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void ZeroChannelsIsCorrupt()
    {
        FluentActions.Invoking(() => Wav.Read(Make(channels: 0))).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void MissingDataChunkIsCorrupt()
    {
        var bytes = Make();
        FluentActions.Invoking(() => Wav.Read(bytes[..36])).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void NotRiffIsCorrupt()
    {
        FluentActions.Invoking(() => Wav.Read(new byte[40])).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void FormatChunkUnder16BytesIsCorrupt()
    {
        var e = FluentActions
            .Invoking(() => Wav.Read(Make(fmtSize: 8)))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("fmt chunk");
        e.Message.Should().Contain("8 bytes");
    }

    [TestMethod]
    public void CutOffFormatChunkIsCorrupt()
    {
        var e = FluentActions
            .Invoking(() => Wav.Read(Make()[..30]))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("fmt chunk");
        e.Message.Should().Contain("cut off");
    }

    [TestMethod]
    public void HeaderOnlyWithNoFormatChunkIsCorrupt()
    {
        var e = FluentActions
            .Invoking(() => Wav.Read(Make()[..12]))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("no fmt chunk");
    }

    // The reader documents a data chunk before the fmt chunk as malformed, so it is rejected, not read.
    [TestMethod]
    public void DataChunkBeforeFormatChunkIsCorrupt()
    {
        var bytes = Make();
        var swapped = bytes[..12].Concat(bytes[36..]).Concat(bytes[12..36]).ToArray();
        var e = FluentActions.Invoking(() => Wav.Read(swapped)).Should().ThrowExactly<InvalidDataException>().Which;
        e.Message.Should().Contain("data chunk comes before its fmt chunk");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void SampleRateOfZeroOrBelowIsCorrupt(int rate)
    {
        var e = FluentActions
            .Invoking(() => Wav.Read(Make(rate: rate)))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain($"{rate} Hz");
    }

    [TestMethod]
    public void BitDepthOfZeroIsUnsupported()
    {
        var e = FluentActions
            .Invoking(() => Wav.Read(Make(bits: 0, declared: 0, actual: 0)))
            .Should()
            .ThrowExactly<UnsupportedFormatException>()
            .Which;
        e.Message.Should().Contain("0 bits per sample");
    }
}
