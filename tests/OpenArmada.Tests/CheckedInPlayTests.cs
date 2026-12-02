using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

// Every checked-in play script and layout reads without a problem, so a typo shows in the unit tests and not only in a
// Movie Maker run. The play-run table of the integration tests names every checked-in play script.
[TestClass]
public class CheckedInPlayTests
{
    internal static string Root()
    {
        var dir = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "OpenArmada.csproj")))
            dir = dir.Parent;

        return dir?.FullName
            ?? throw new DirectoryNotFoundException("OpenArmada.csproj not found above the test binaries");
    }

    static IEnumerable<object[]> Files(string folder, string pattern) =>
        Directory
            .GetFiles(Path.Combine(Root(), folder), pattern)
            .Order()
            .Select(f => new object[] { Path.GetFileName(f) });

    public static IEnumerable<object[]> Scripts => Files("play", "*.play");

    public static IEnumerable<object[]> Layouts => Files("layouts", "*.jsonc");

    [TestMethod]
    [DynamicData(nameof(Scripts))]
    public void ACheckedInPlayScriptReadsWithoutAProblem(string name)
    {
        var script = PlayScript.Read(Path.Combine(Root(), "play", name));

        script.Problems.ToArray().Should().Equal(new string[0]);
        script.Steps.Count.Should().NotBe(0);
    }

    [TestMethod]
    public void ThePlayRunTableNamesEveryCheckedInPlayScript() =>
        CheckedInPlayRunTests
            .Runs.Keys.Order()
            .ToArray()
            .Should()
            .Equal(Scripts.Select(s => Path.GetFileNameWithoutExtension((string)s[0])).Order().ToArray());

    // README's "Run a play script" table is the only table of the play scripts: one row per file of play/, no other.
    [TestMethod]
    public void TheReadmePlayScriptTableNamesEveryCheckedInPlayScriptAndNoOther() =>
        File.ReadLines(Path.Combine(Root(), "README.md"))
            .SkipWhile(line => line != "## Run a play script")
            .Skip(1)
            .TakeWhile(line => !line.StartsWith("## "))
            .Select(line => Regex.Match(line, @"^\| `([^`]+\.play)` \|"))
            .Where(m => m.Success)
            .Select(m => m.Groups[1].Value)
            .Order()
            .ToArray()
            .Should()
            .Equal(Scripts.Select(s => (string)s[0]).Order().ToArray());

    [TestMethod]
    [DynamicData(nameof(Layouts))]
    public void ACheckedInLayoutReadsWithoutAProblem(string name) =>
        Layout.Load(Path.Combine(Root(), "layouts", name)).Problem.Should().BeNull();
}
