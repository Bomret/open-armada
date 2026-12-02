using System.IO;
using System.Linq;
using System.Text;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

// The RTS_CFG.h reader, with headers built in code (INV-0001).
[TestClass]
public class GameConstantsTests
{
    static GameConstants Read(params string[] lines) =>
        GameConstants.Read("RTS_CFG.h", Windows1252.Encoding.GetBytes(string.Join("\r\n", lines) + "\r\n"));

    [TestMethod]
    public void EveryFormOfDeclarationIsReadByNameWithItsNumber()
    {
        var c = Read(
            "// full line comment",
            "#include \"ART_CFG.h\"\t// trailing",
            "#define EASY_AI \"AI_Easy.dsl\"",
            "#define LIMIT 12",
            "float HEIGHT\t= 450.0;\t// tabs",
            "int BORDER = 2;",
            "float DROP = -20;",
            "float RATE = 0.5f;"
        );
        (c.TryNumber("HEIGHT", out var h, out _) ? h : double.NaN).Should().Be(450.0);
        (c.TryNumber("BORDER", out var b, out _) ? b : double.NaN).Should().Be(2.0);
        (c.TryNumber("DROP", out var d, out _) ? d : double.NaN).Should().Be(-20.0);
        (c.TryNumber("RATE", out var r, out _) ? r : double.NaN).Should().Be(0.5);
        (c.TryNumber("LIMIT", out var l, out _) ? l : double.NaN).Should().Be(12.0);
        c.Notes.Count.Should().Be(0);
        c.Includes.ToArray().Should().Equal(new[] { "ART_CFG.h" });
        c.Values.Select(v => v.Name)
            .ToArray()
            .Should()
            .Equal(new[] { "EASY_AI", "LIMIT", "HEIGHT", "BORDER", "DROP", "RATE" });
    }

    [TestMethod]
    public void ExpressionAndReferenceAreKeptAsTextWithANoteNamingTheConstant()
    {
        var c = Read(
            "float ANGLE = (3.14159/6);",
            "float CUT = 6 * ANCHOR_RADIUS;",
            "float COST = IMPASSABLE_TERRAIN;"
        );
        c.Values[0].Text.Should().Be("(3.14159/6)");
        c.Values[1].Text.Should().Be("6 * ANCHOR_RADIUS");
        c.Values[2].Text.Should().Be("IMPASSABLE_TERRAIN");
        c.Notes.Count.Should().Be(3);
        c.Notes[0].Should().Contain("ANGLE");
        c.Notes[1].Should().Contain("CUT");
        c.Notes[2].Should().Contain("COST");
        foreach (var name in new[] { "ANGLE", "CUT", "COST" })
        {
            c.TryNumber(name, out _, out var problem).Should().BeFalse();
            problem.Should().Contain("not a literal");
        }
    }

    [TestMethod]
    public void AnIdentifierValueIsTheNumberOfTheEarlierDeclarationItNames()
    {
        // 0x4f82f0 looks a name up among the declarations read so far: the install's BLACKHOLE_PATHING_COST is
        // IMPASSABLE_TERRAIN, which is -1 where it is declared before.
        var c = Read(
            "int IMPASSABLE_TERRAIN = -1;",
            "float BLACKHOLE_PATHING_COST = IMPASSABLE_TERRAIN;",
            "float LATER = AFTER;",
            "int AFTER = 5;"
        );
        c.TryNumber("BLACKHOLE_PATHING_COST", out var cost, out _).Should().BeTrue();
        cost.Should().Be(-1.0);
        c.Notes.Count(n => n.Contains("BLACKHOLE_PATHING_COST")).Should().Be(0);
        c.TryNumber("LATER", out _, out var problem).Should().BeFalse("a name declared later is not yet known");
        problem.Should().Contain("not a literal");
    }

    [TestMethod]
    public void AnIntDeclarationNamingANonIntegralConstantTakesItsTruncatedValue()
    {
        // 0x4f82f0 hands an int declaration the ftol of the named value; a float declaration keeps it
        var c = Read(
            "float RATIO = 1.5;",
            "float NEGATIVE = -2.75;",
            "int WHOLE = RATIO;",
            "int BELOW = NEGATIVE;",
            "float KEPT = RATIO;"
        );
        c.TryNumber("WHOLE", out var whole, out _).Should().BeTrue();
        whole.Should().Be(1.0);
        c.TryNumber("BELOW", out var below, out _).Should().BeTrue();
        below.Should().Be(-2.0);
        c.TryNumber("KEPT", out var kept, out _).Should().BeTrue();
        kept.Should().Be(1.5);
    }

    [TestMethod]
    public void AnUppercaseFloatSuffixIsPartOfTheLiteral()
    {
        var c = Read("float RATE = 1.0F;");
        c.TryNumber("RATE", out var r, out _).Should().BeTrue();
        r.Should().Be(1.0);
        c.Notes.Count.Should().Be(0);
    }

    [TestMethod]
    public void AnExponentFormIsPartOfTheLiteral()
    {
        var c = Read("float BIG = 1e3;", "float SMALL = 1.0e-3f;", "float NEG = -2.5E+2F;");
        c.TryNumber("BIG", out var big, out _).Should().BeTrue();
        big.Should().Be(1000.0);
        c.TryNumber("SMALL", out var small, out _).Should().BeTrue();
        small.Should().Be(0.001);
        c.TryNumber("NEG", out var neg, out _).Should().BeTrue();
        neg.Should().Be(-250.0);
        c.Notes.Count.Should().Be(0);
    }

    [TestMethod]
    public void ALeadingPlusIsPartOfTheLiteral()
    {
        var c = Read("float UP = +1.0;");
        c.TryNumber("UP", out var up, out _).Should().BeTrue();
        up.Should().Be(1.0);
        c.Notes.Count.Should().Be(0);
    }

    [TestMethod]
    public void AnIntWhoseValueIsNotAnIntegerLiteralIsKeptAsTextWithANote()
    {
        var c = Read("int A = 1e3;", "int B = 1.5;", "int C = 2f;", "int D = +4;");
        foreach (var name in new[] { "A", "B", "C" })
        {
            c.TryNumber(name, out _, out var problem).Should().BeFalse();
            problem.Should().Contain("not a literal");
        }

        c.Values[0].Text.Should().Be("1e3");
        c.Notes.Count.Should().Be(3);
        c.TryNumber("D", out var d, out _).Should().BeTrue();
        d.Should().Be(4.0);
    }

    [TestMethod]
    public void AHexLiteralIsKeptAsTextWithANote()
    {
        var c = Read("int MASK = 0x10;");
        c.Values[0].Text.Should().Be("0x10");
        c.Notes.Count.Should().Be(1);
        c.TryNumber("MASK", out _, out var problem).Should().BeFalse();
        problem.Should().Contain("not a literal");
    }

    [TestMethod]
    public void ADefineExpressionIsKeptAsTextWithANote()
    {
        var c = Read("#define X (1+2)");
        c.Values[0].Text.Should().Be("(1+2)");
        c.TryNumber("X", out _, out var problem).Should().BeFalse();
        problem.Should().Contain("not a literal");
        c.Notes.Single().Should().Contain("RTS_CFG.h:1");
    }

    [TestMethod]
    public void ADefineWithoutAValueIsAnUnrecognizedLine()
    {
        var c = Read("#define FLAG");
        c.Values.Count.Should().Be(0);
        c.Notes.Single().Should().Contain("RTS_CFG.h:1");
    }

    [TestMethod]
    public void AQuotedDefineMayHoldTwoSlashes()
    {
        var c = Read("#define URL \"http://x\"");
        c.Values[0].Text.Should().Be("http://x");
        c.Notes.Count.Should().Be(0);
    }

    [TestMethod]
    public void LookupReportsMissingAndTextualDistinctly()
    {
        var c = Read("#define EASY_AI \"AI_Easy.dsl\"");
        c.TryNumber("NOPE", out _, out var missing).Should().BeFalse();
        missing.Should().Contain("missing");
        c.TryNumber("EASY_AI", out _, out var text).Should().BeFalse();
        text.Should().Contain("text");
        c.Values[0].Text.Should().Be("AI_Easy.dsl");
    }

    [TestMethod]
    public void UnrecognizedLineMissingSemicolonAndDuplicateAreNotes()
    {
        var c = Read("float A = 1.0;", "struct x {", "float B = 2.0", "float A = 3.0;");
        c.Notes.Count.Should().Be(3);
        c.Notes[0].Should().Contain("RTS_CFG.h:2");
        c.Notes[1].Should().Contain("RTS_CFG.h:3");
        c.Notes[1].Should().Contain("';'");
        c.Notes[2].Should().Contain("RTS_CFG.h:4");
        c.Notes[2].Should().Contain("declared again");
        c.TryNumber("A", out var a, out _).Should().BeTrue();
        a.Should().Be(3.0);
        c.TryNumber("B", out var b, out _).Should().BeTrue();
        b.Should().Be(2.0);
        c.Values.Count.Should().Be(2);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("  \r\n\t\r\n")]
    public void EmptyInputFailsWithAReasonNamingTheFile(string text)
    {
        var e = FluentActions
            .Invoking(() => GameConstants.Read("RTS_CFG.h", Encoding.ASCII.GetBytes(text)))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("RTS_CFG.h");
    }

    [TestMethod]
    public void BinaryInputFailsWithAReasonNamingTheFile()
    {
        var e = FluentActions
            .Invoking(() => GameConstants.Read("RTS_CFG.h", new byte[] { 0, 1, 2, 0xFF }))
            .Should()
            .ThrowExactly<InvalidDataException>()
            .Which;
        e.Message.Should().Contain("RTS_CFG.h");
    }
}
