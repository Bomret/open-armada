using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

// The split of a Godot keycode with modifier bits, as OS.FindKeycodeFromString("Shift+G") returns it.
[TestClass]
public class KeyMaskTests
{
    const long G = 71;

    [TestMethod]
    public void ShiftGSplitsIntoGWithShiftHeld() =>
        KeyMask.Split(G | 1L << 25).Should().Be((G, true, false, false, false));

    [TestMethod]
    public void ControlAltAndMetaBitsSetTheirFlags() =>
        KeyMask.Split(G | 1L << 28 | 1L << 26 | 1L << 27).Should().Be((G, false, true, true, true));

    [TestMethod]
    public void AKeyWithoutModifiersKeepsItsCode() => KeyMask.Split(G).Should().Be((G, false, false, false, false));

    // OS.FindKeycodeFromString("Shift+Foo") gives code 0 with the Shift bit.
    [TestMethod]
    public void AnUnknownKeyWithAModifierDoesNotRead() => KeyMask.Reads("Shift+Foo", 1L << 25).Should().BeFalse();

    // OS.FindKeycodeFromString drops a modifier name it does not know: "Control+G" gives the bare G.
    [TestMethod]
    public void ADroppedModifierDoesNotRead() => KeyMask.Reads("Control+G", G).Should().BeFalse();

    [TestMethod]
    public void AChordWithEveryModifierSetReads() =>
        KeyMask.Reads("Ctrl+Shift+G", G | 1L << 25 | 1L << 28).Should().BeTrue();

    // Godot 4.7.2: KEY_ESCAPE is 4194305, KEY_A is 65, KEY_SHIFT is 4194325.
    [TestMethod]
    public void APlainKeyReads() => KeyMask.Reads("Escape", 4194305).Should().BeTrue();

    [TestMethod]
    public void APlainLetterReads() => KeyMask.Reads("A", 65).Should().BeTrue();

    // OS.FindKeycodeFromString("G+Shift") gives the Shift key: the G in front is no modifier.
    [TestMethod]
    public void AKeyNameInFrontOfAModifierDoesNotRead() => KeyMask.Reads("G+Shift", 4194325).Should().BeFalse();

    // OS.FindKeycodeFromString as Godot reads a name: the last part a key (code 0 when unknown), each part in front a
    // modifier bit (none when unknown). The keys R, A, and Shift and the modifiers Shift and Ctrl.
    static long Find(string name)
    {
        var parts = name.Split('+');
        long code = parts[^1] switch
        {
            "R" => 82,
            "A" => 65,
            "Shift" => 4194325,
            _ => 0,
        };
        foreach (var part in parts[..^1])
            code |= part switch
            {
                "Shift" => 1L << 25,
                "Ctrl" => 1L << 28,
                _ => 0,
            };

        return code;
    }

    [TestMethod]
    public void AnUnknownModifierIsNamedInTheProblem() =>
        KeyMask
            .Problem("Control+R", Find)
            .Should()
            .Be("'Control+R' is no key name: 'Control' is not a modifier Godot knows");

    [TestMethod]
    public void AnUnknownKeyIsNoKeyName() =>
        KeyMask.Problem("Shift+Foo", Find).Should().Be("'Shift+Foo' is no key name");

    [TestMethod]
    public void AChordThatReadsHasNoProblem() => KeyMask.Problem("Ctrl+Shift+R", Find).Should().BeNull();

    [TestMethod]
    public void AKeyNameInFrontOfAModifierIsNamedInTheProblem() =>
        KeyMask.Problem("G+Shift", Find).Should().Be("'G+Shift' is no key name: 'G' is not a modifier Godot knows");

    [TestMethod]
    public void AModifierGivenTwiceIsNoKeyName() =>
        KeyMask.Problem("Shift+Shift+R", Find).Should().Be("'Shift+Shift+R' is no key name");

    [TestMethod]
    [DataRow("+R")]
    [DataRow("Shift++R")]
    [DataRow("Shift+")]
    public void AKeyNameWithAnEmptyPartSaysSo(string name) =>
        KeyMask.Problem(name, Find).Should().Be($"'{name}' is no key name: it has an empty part");

    // Godot 4.7.2: KEY_RIGHT is 4194321, KEY_DOWN is 4194322.
    const long Right = 4194321;
    const long Down = 4194322;

    [TestMethod]
    public void AHeldChordThatReadsReleasedIsPressedAgain() =>
        KeyMask.ToRepress([G | 1L << 25], _ => false).ToArray().Should().Equal(new[] { G | 1L << 25 });

    [TestMethod]
    public void AHeldKeyStillPressedIsNotPressedAgain() =>
        KeyMask.ToRepress([Right, Down], code => code == Right).ToArray().Should().Equal(new[] { Down });

    // Godot's Input.IsKeyPressed reads the bare key: a held Shift+G is pressed while G is.
    [TestMethod]
    public void AHeldChordIsPolledByItsBareKey() =>
        KeyMask.ToRepress([G | 1L << 25], code => code == G).Count().Should().Be(0);
}
