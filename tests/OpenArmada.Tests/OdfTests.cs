using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

[TestClass]
public class OdfTests
{
    static string[] Tokens(string text, string key) =>
        Odf.Parse(text).Entries.Single(e => e.Key == key).Tokens.ToArray();

    [TestMethod]
    public void ParsesKeyValueWithTabsAndSpaces() =>
        Tokens("maxRoll\t\t= 4.0\r\n", "maxRoll").Should().Equal(new[] { "4.0" });

    [TestMethod]
    public void QuotedStringWithSpacesIsOneToken() =>
        Tokens("unitName = \"Star Base\"", "unitName").Should().Equal(new[] { "Star Base" });

    [TestMethod]
    public void SeveralQuotedNamesAndNumbersAreSeparateTokens()
    {
        Tokens("hps = \"hp20\" \"hp21\"", "hps").Should().Equal(new[] { "hp20", "hp21" });
        Tokens("lightColor = 1.0 0.0 0.5f", "lightColor").Should().Equal(new[] { "1.0", "0.0", "0.5f" });
    }

    [TestMethod]
    public void CommentsAreDroppedButNotInsideQuotes()
    {
        var odf = Odf.Parse("// full line\r\nname = \"a//b\" // trailing\r\nshot = 2.0f//tight\r\n");
        odf.Entries.Count.Should().Be(2);
        odf.Entries[0].Tokens.ToArray().Should().Equal(new[] { "a//b" });
        odf.Entries[1].Tokens.ToArray().Should().Equal(new[] { "2.0f" });
        odf.Problems.Count.Should().Be(0);
    }

    [TestMethod]
    public void ValueContinuesOnIndentedLines()
    {
        var odf = Odf.Parse("names = \r\n\t\"a b\" \"c\"\r\n\t\"d\"\r\nnext = 1\r\n");
        odf.Entries[0].Tokens.ToArray().Should().Equal(new[] { "a b", "c", "d" });
        odf.Entries[1].Key.Should().Be("next");
    }

    [TestMethod]
    public void QuotedNamesOnFollowingLinesContinueTheValueEvenWithoutIndent()
    {
        var odf = Odf.Parse("hps = \"a\" \"b\"\r\n\"c\" \"d\"\r\n// note\r\n\"e\"\r\nnext = 1\r\n");
        odf.Entries[0].Tokens.ToArray().Should().Equal(new[] { "a", "b", "c", "d", "e" });
        odf.Problems.Count.Should().Be(0);
    }

    [TestMethod]
    public void EmptyValueIsAnEmptyList() => Tokens("names =\r\n", "names").Length.Should().Be(0);

    [TestMethod]
    public void IncludesAreListedInOrderAndSectionsAreRecorded()
    {
        var odf = Odf.Parse("#include \"a.odf\"\r\n[Builder]\r\nweapon1 = \"x\"\r\n#include \"b.odf\"\r\n");
        odf.Includes.ToArray().Should().Equal(new[] { "a.odf", "b.odf" });
        odf.Entries.Single().Section.Should().Be("Builder");
        odf.Entries.Single().Key.Should().Be("weapon1");
    }

    [TestMethod]
    [DataRow("#INCLUDE \"a.odf\"")]
    [DataRow("#Include \"a.odf\"")]
    [DataRow("#includes \"a.odf\"")]
    [DataRow("#include x \"a.odf\"")]
    [DataRow("#include \"a.odf\" \"b.odf\"")]
    public void IncludeDirectiveMatchesAsACaseInsensitivePrefixAndTakesTheFirstQuotedName(string line)
    {
        var odf = Odf.Parse(line);
        odf.Includes.ToArray().Should().Equal(new[] { "a.odf" });
        odf.Problems.Count.Should().Be(0);
    }

    [TestMethod]
    [DataRow("#includefoo")]
    [DataRow("#include foo.odf")]
    [DataRow("#include \"a.odf")]
    [DataRow("#include \"\"")]
    public void IncludeWithoutACompleteNonEmptyQuotedNameIncludesNothingAndIsOneProblem(string line)
    {
        var odf = Odf.Parse(line);
        odf.Includes.Count.Should().Be(0);
        odf.Problems.Count.Should().Be(1);
    }

    [TestMethod]
    public void UnrecognizedLinesAndUnterminatedQuotesAreReportedWithTheirLine()
    {
        var odf = Odf.Parse("a = 1\r\nthis is not a pair\r\nb = \"open\r\nc = 3\r\n");
        odf.Problems.Count.Should().Be(2);
        odf.Problems[0].Should().StartWith("line 2");
        odf.Problems[1].Should().StartWith("line 3");
        odf.Entries.Select(e => e.Key).ToArray().Should().Equal(new[] { "a", "c" });
    }
}
