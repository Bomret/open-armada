using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

// The alert bindings read from an Input.map built in code (INV-0001).
[TestClass]
public class AlertBindingsTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    // One block per stance: the key and the modifiers `+`/`-` lines name.
    static readonly string Reference =
        "# set green alert\ngreen {\n\t+ keyboard\tG\n\t- keyboard \tControl\n\t+ keyboard\tShift\n\t- keyboard\tAlt\n}\n"
        + "yellow {\n\t+ keyboard\tY\n\t- keyboard \tControl\n\t+ keyboard\tShift\n\t- keyboard\tAlt\n}\n"
        + "red {\n\t+ keyboard\tR\n\t- keyboard \tControl\n\t+ keyboard\tShift\n\t- keyboard\tAlt\n}\n"
        + "transport {\n\t+ keyboard\tT\n\t- keyboard \tControl\n\t- keyboard\tShift\n\t- keyboard\tAlt\n}\n"
        + string.Concat(
            Enumerable
                .Range(1, 6)
                .Select(n =>
                    $"fire_special_{n} {{\n\t+ keyboard\tF{n}\n\t- keyboard \tControl\n\t- keyboard\tShift\n\t- keyboard\tAlt\n}}\n"
                )
        );

    [TestMethod]
    public void TheSpecialWeaponKeysAreF1ToF6WithNoModifiers()
    {
        var (b, gaps) = Read(("Input.map", Reference));
        b.SpecialSlot(new KeyChord { Key = "F4" }).Should().Be(4);
        b.SpecialSlot(new KeyChord { Key = "f4" }).Should().Be(4);
        b.SpecialSlot(new KeyChord { Key = "F4", Shift = true }).Should().BeNull();
        b.SpecialSlot(new KeyChord { Key = "F7" }).Should().BeNull();
        b.SpecialChord(6).Should().Be(new KeyChord { Key = "F6" });
        b.SpecialChord(7).Should().BeNull();
        gaps.Count.Should().Be(0);
    }

    [TestMethod]
    public void AMissingSpecialWeaponBlockIsOneGapAndLeavesThatKeyUnbound()
    {
        var (b, gaps) = Read(("Input.map", Reference.Replace("fire_special_3 {", "other {")));
        gaps.Count.Should().Be(1);
        gaps[0].Should().Contain("fire_special_3");
        b.SpecialChord(3).Should().BeNull();
        b.SpecialSlot(new KeyChord { Key = "F4" }).Should().Be(4);
    }

    [TestMethod]
    public void TheTransportChordIsTWithNoModifiers()
    {
        var (b, gaps) = Read(("Input.map", Reference));
        b.IsTransport(new KeyChord { Key = "T" }).Should().BeTrue();
        b.IsTransport(new KeyChord { Key = "T", Shift = true }).Should().BeFalse();
        b.IsTransport(new KeyChord { Key = "G", Shift = true }).Should().BeFalse();
        b.Transport.Should().Be(new KeyChord { Key = "T" });
        gaps.Count.Should().Be(0);
    }

    [TestMethod]
    public void AMissingTransportBlockIsOneGapAndLeavesTheOrderUnbound()
    {
        var (b, gaps) = Read(("Input.map", Reference.Replace("transport {", "other {")));
        gaps.Count.Should().Be(1);
        gaps[0].Should().Contain("transport");
        b.Transport.Should().BeNull();
        b.IsTransport(new KeyChord { Key = "T" }).Should().BeFalse();
        b.For(new KeyChord { Key = "G", Shift = true }).Should().Be(AlertStance.Green);
    }

    [TestMethod]
    public void AMissingInputMapLeavesTheTransportOrderUnbound()
    {
        var (b, _) = Read(("other.txt", "x"));
        b.Transport.Should().BeNull();
    }

    (AlertBindings Bindings, List<string> Gaps) Read(params (string Path, string Content)[] files)
    {
        var gaps = new List<string>();

        return (AlertBindings.Read(new GameFileSystem(temp.MakeInstall(files)), gaps.Add), gaps);
    }

    [TestMethod]
    public void TheReferenceBindingsAreShiftGShiftYAndShiftR()
    {
        var (b, gaps) = Read(("Input.map", Reference));
        b.For(new KeyChord { Key = "G", Shift = true }).Should().Be(AlertStance.Green);
        b.For(new KeyChord { Key = "Y", Shift = true }).Should().Be(AlertStance.Yellow);
        b.For(new KeyChord { Key = "R", Shift = true }).Should().Be(AlertStance.Red);
        gaps.Count.Should().Be(0);
    }

    [TestMethod]
    public void AChordWithOtherModifiersOrAnotherKeyIsBoundToNothing()
    {
        var (b, _) = Read(("Input.map", Reference));
        b.For(new KeyChord { Key = "G" }).Should().BeNull();
        b.For(
                new KeyChord
                {
                    Key = "G",
                    Shift = true,
                    Control = true,
                }
            )
            .Should()
            .BeNull();
        b.For(
                new KeyChord
                {
                    Key = "G",
                    Shift = true,
                    Alt = true,
                }
            )
            .Should()
            .BeNull();
        b.For(new KeyChord { Key = "H", Shift = true }).Should().BeNull();
    }

    [TestMethod]
    public void AChangedBindingChangesTheKey()
    {
        var (b, _) = Read(
            ("Input.map", Reference.Replace("\tG\n", "\tF5\n").Replace("+ keyboard\tShift", "- keyboard\tShift"))
        );
        b.For(new KeyChord { Key = "F5" }).Should().Be(AlertStance.Green);
        b.For(new KeyChord { Key = "G", Shift = true }).Should().BeNull();
    }

    [TestMethod]
    public void AKeyIsMatchedWithoutRegardToCase()
    {
        var (b, _) = Read(("Input.map", Reference.Replace("\tG\n", "\tg\n")));
        b.For(new KeyChord { Key = "G", Shift = true }).Should().Be(AlertStance.Green);
    }

    [TestMethod]
    public void AMissingInputMapIsAGapAndBindsNothing()
    {
        var (b, gaps) = Read(("other.txt", "x"));
        gaps.Count.Should().Be(1);
        gaps[0].Should().Contain("Input.map");
        b.For(new KeyChord { Key = "G", Shift = true }).Should().BeNull();
    }

    [TestMethod]
    public void AMissingBindingIsAGapAndTheOthersStillWork()
    {
        var (b, gaps) = Read(("Input.map", Reference.Replace("yellow {", "other {")));
        gaps.Count.Should().Be(1);
        gaps[0].Should().Contain("yellow");
        b.For(new KeyChord { Key = "R", Shift = true }).Should().Be(AlertStance.Red);
    }

    [TestMethod]
    public void ABindingWithoutAKeyIsAGap()
    {
        var (_, gaps) = Read(("Input.map", Reference.Replace("\t+ keyboard\tR\n", "")));
        gaps.Count.Should().Be(1);
        gaps[0].Should().Contain("red");
    }

    [TestMethod]
    public void AMalformedLineInAnAlertBlockIsNamedInTheGapOfThatBinding()
    {
        var (_, gaps) = Read(("Input.map", Reference.Replace("\t+ keyboard\tR\n", "\t+ keyboard\n")));
        gaps.Count.Should().Be(1);
        gaps[0].Should().Contain("Input.map:");
        gaps[0].Should().Contain("unrecognized line '+ keyboard'");
    }

    [TestMethod]
    public void AnUnreadableInputMapIsOneErrorEntryEqualToItsGapLine()
    {
        using var log = new CapturedLog();
        var (_, gaps) = Read(("other.txt", "x"));
        log.Lines.Single().Should().EndWith(" ERROR combat: " + gaps.Single());
    }

    [TestMethod]
    public void AMissingBindingIsOneWarnEntryEqualToItsGapLine()
    {
        using var log = new CapturedLog();
        var (_, gaps) = Read(("Input.map", Reference.Replace("yellow {", "other {")));
        log.Lines.Single().Should().EndWith(" WARN combat: " + gaps.Single());
    }

    [TestMethod]
    public void AMalformedLineOutsideTheAlertBlocksIsNoGap()
    {
        var (_, gaps) = Read(("Input.map", Reference + "other {\n\tbroken\n}\n"));
        gaps.Count.Should().Be(0);
    }
}
