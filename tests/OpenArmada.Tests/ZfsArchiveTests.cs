using System;
using System.IO;
using System.Linq;
using System.Text;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using static OpenArmada.Tests.ZfsBuilder;

namespace OpenArmada.Tests;

[TestClass]
public class ZfsArchiveTests
{
    static string Text(byte[] b) => Encoding.Latin1.GetString(b);

    [TestMethod]
    public void KeyedDataWithTrailingRemainderReturnsOriginalBytes()
    {
        // 7 bytes: one XORed word plus 3 plain trailing bytes.
        var zfs = ZfsArchive.Open(Build(0x9466279b, M("a.txt", "abcdefg"), M("b.txt", "xy")));
        Text(zfs.Read("A.TXT")).Should().Be("abcdefg");
        Text(zfs.Read("b.txt")).Should().Be("xy");
    }

    [TestMethod]
    public void KeyZeroReturnsDataUnchanged()
    {
        var bytes = Build(0, M("a.txt", "abcdefgh"));
        var zfs = ZfsArchive.Open(bytes);
        Text(zfs.Read("a.txt")).Should().Be("abcdefgh");
        Text(bytes).Should().Contain("abcdefgh");
    }

    [TestMethod]
    public void ManyMembersSpanChainedBlocks()
    {
        var members = Enumerable.Range(0, 250).Select(i => M($"f{i}.txt", $"v{i}")).ToArray();
        var zfs = ZfsArchive.Open(Build(7, members));
        zfs.Names.Count().Should().Be(250);
        Text(zfs.Read("f249.txt")).Should().Be("v249");
    }

    [TestMethod]
    public void DeletedEntryIsSkipped()
    {
        var zfs = ZfsArchive.Open(Build(0, M("a.txt", "a"), M("gone.txt", "b", 1)));
        zfs.Names.ToArray().Should().Equal(new[] { "a.txt" });
    }

    [TestMethod]
    public void CompressedEntryIsUnsupported()
    {
        var zfs = ZfsArchive.Open(Build(0, M("c.txt", "zz", 2 | (10u << 8))));
        FluentActions.Invoking(() => zfs.Read("c.txt")).Should().ThrowExactly<UnsupportedFormatException>();
    }

    [TestMethod]
    public void UnknownFlagBitsAreReportedAndEntrySkipped()
    {
        var zfs = ZfsArchive.Open(Build(0, M("a.txt", "a"), M("odd.txt", "b", 8)));
        zfs.Names.ToArray().Should().Equal(new[] { "a.txt" });
        zfs.Faults.Count.Should().Be(1);
        zfs.Faults[0].Should().Contain("odd.txt");
    }

    [TestMethod]
    public void BadHeaderIsUnreadable()
    {
        foreach (var (at, value) in new[] { (4, 2u), (8, 15u), (12, 99u) })
        {
            var bytes = Build(0, M("a.txt", "a"));
            BitConverter.GetBytes(value).CopyTo(bytes, at);
            FluentActions.Invoking(() => ZfsArchive.Open(bytes)).Should().ThrowExactly<InvalidDataException>();
        }

        FluentActions.Invoking(() => ZfsArchive.Open(new byte[10])).Should().ThrowExactly<InvalidDataException>();
        FluentActions
            .Invoking(() => ZfsArchive.Open(Encoding.ASCII.GetBytes("NOPE" + new string('x', 40))))
            .Should()
            .ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void CutOffBlockChainIsUnreadable()
    {
        var bytes = Build(0, Enumerable.Range(0, 150).Select(i => M($"f{i}", "a")).ToArray());
        FluentActions
            .Invoking(() => ZfsArchive.Open(bytes[..(28 + 0xE14 + 100)]))
            .Should()
            .ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void ChainLoopIsUnreadable()
    {
        var bytes = Build(0, M("a.txt", "a"));
        BitConverter.GetBytes(28u).CopyTo(bytes, 28); // block points at itself
        FluentActions.Invoking(() => ZfsArchive.Open(bytes)).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void ChainEndingBeforeTheHeaderCountIsUnreadable()
    {
        var bytes = Build(0, Enumerable.Range(0, 150).Select(i => M($"f{i}", "a")).ToArray());
        BitConverter.GetBytes(0u).CopyTo(bytes, 28); // first block says "last", header counts two
        FluentActions.Invoking(() => ZfsArchive.Open(bytes)).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void ChainContinuingPastTheHeaderCountIsUnreadable()
    {
        var bytes = Build(0, Enumerable.Range(0, 150).Select(i => M($"f{i}", "a")).ToArray());
        BitConverter.GetBytes(99u).CopyTo(bytes, 16); // header counts one block, the chain has two
        FluentActions.Invoking(() => ZfsArchive.Open(bytes)).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void FirstBlockInsideTheHeaderIsUnreadable()
    {
        var bytes = Build(0, M("a.txt", "a"));
        BitConverter.GetBytes(4u).CopyTo(bytes, 24);
        FluentActions.Invoking(() => ZfsArchive.Open(bytes)).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    [Timeout(10000)]
    public void SelfPointingBlockWithHugeFileCountIsUnreadablePromptly()
    {
        var bytes = Build(0, M("a.txt", "a"));
        BitConverter.GetBytes(uint.MaxValue - 1).CopyTo(bytes, 16);
        BitConverter.GetBytes(28u).CopyTo(bytes, 28);
        FluentActions.Invoking(() => ZfsArchive.Open(bytes)).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void HugeFileCountDoesNotAllocate()
    {
        var bytes = Build(0, M("a.txt", "a"));
        BitConverter.GetBytes(uint.MaxValue).CopyTo(bytes, 16);
        FluentActions.Invoking(() => ZfsArchive.Open(bytes)).Should().ThrowExactly<InvalidDataException>();
    }

    [TestMethod]
    public void EntryPastEndIsReportedOnceAndOthersLoad()
    {
        var bytes = Build(0, M("a.txt", "a"), M("b.txt", "bb"));
        BitConverter.GetBytes((uint)bytes.Length - 1).CopyTo(bytes, 28 + 4 + 36 + 16); // b.txt offset
        var zfs = ZfsArchive.Open(bytes);
        zfs.Names.ToArray().Should().Equal(new[] { "a.txt" });
        zfs.Faults.Count.Should().Be(1);
        zfs.Faults[0].Should().Contain("b.txt");
        Text(zfs.Read("a.txt")).Should().Be("a");
    }

    [TestMethod]
    public void BuilderRefusesNameOver16Bytes()
    {
        var e = FluentActions
            .Invoking(() => Build(0, M("seventeen-chars.x", "a")))
            .Should()
            .ThrowExactly<ArgumentException>()
            .Which;
        e.Message.Should().Contain("seventeen-chars.x");
        e.Message.Should().Contain("over 16 bytes");
    }

    [TestMethod]
    public void DuplicateKeepsFirstAndListsOneFault()
    {
        var zfs = ZfsArchive.Open(Build(0, M("a.txt", "first"), M("A.TXT", "second")));
        zfs.Names.ToArray().Should().Equal(new[] { "a.txt" });
        Text(zfs.Read("a.txt")).Should().Be("first");
        zfs.Faults.Count.Should().Be(1);
        zfs.Faults[0].Should().Contain("A.TXT");
        zfs.Faults[0].Should().Contain("listed twice");
    }

    [TestMethod]
    public void ExactCaseDuplicateKeepsTheFirstEntryAndListsOneFault()
    {
        var zfs = ZfsArchive.Open(Build(0, M("a.txt", "first"), M("a.txt", "second")));
        zfs.Names.ToArray().Should().Equal(new[] { "a.txt" });
        Text(zfs.Read("a.txt")).Should().Be("first");
        zfs.Faults.Count.Should().Be(1);
        zfs.Faults[0].Should().Contain("a.txt");
        zfs.Faults[0].Should().Contain("listed twice");
    }

    [TestMethod]
    public void SixteenByteNameWithoutNulReadsWhole()
    {
        const string name = "sixteen-chars.ab";
        name.Length.Should().Be(16);
        var zfs = ZfsArchive.Open(Build(0, M(name, "whole")));
        zfs.Contains(name).Should().BeTrue();
        Text(zfs.Read(name)).Should().Be("whole");
        zfs.Faults.Count.Should().Be(0);
    }

    [TestMethod]
    public void UnnamedEntryEndsItsBlock()
    {
        var zfs = ZfsArchive.Open(Build(0, M("a.txt", "a"), M("", "x"), M("c.txt", "c")));
        zfs.Names.ToArray().Should().Equal(new[] { "a.txt" });
        zfs.Faults.Count.Should().Be(0);
    }

    [TestMethod]
    [DataRow(0x08u)]
    [DataRow(0x10u)]
    [DataRow(0x80u)]
    [DataRow(0x100u)]
    public void UncompressedEntryWithUnknownFlagBitsIsReportedAndSkipped(uint flags)
    {
        var zfs = ZfsArchive.Open(Build(0, M("bad.txt", "b", flags), M("ok.txt", "o")));
        zfs.Names.ToArray().Should().Equal(new[] { "ok.txt" });
        zfs.Faults.Count.Should().Be(1);
        zfs.Faults[0].Should().Contain("bad.txt");
        zfs.Faults[0].Should().Contain("unknown flag bits");
    }

    [TestMethod]
    public void CompressedEntryWithHighBitsIsListed()
    {
        var zfs = ZfsArchive.Open(Build(0, M("c.bin", "c", 0x102)));
        zfs.Contains("c.bin").Should().BeTrue();
        zfs.Faults.Count.Should().Be(0);
        var e = FluentActions
            .Invoking(() => zfs.Read("c.bin"))
            .Should()
            .ThrowExactly<UnsupportedFormatException>()
            .Which;
        e.Message.Should().Contain("c.bin");
        e.Message.Should().Contain("compressed archive entry");
    }

    [TestMethod]
    public void ReadOfUnknownMemberThrows() =>
        FluentActions
            .Invoking(() => ZfsArchive.Open(Build(0)).Read("x"))
            .Should()
            .ThrowExactly<FileNotFoundException>();
}
