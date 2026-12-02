using System.Collections.Generic;
using System.Linq;
using System.Text;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Formats;
using static OpenArmada.Tests.ZfsBuilder;

namespace OpenArmada.Tests;

[TestClass]
public class ResolvedDefinitionTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    // An install whose assets.zfs holds the definitions; `addon` files are loose in the override layer.
    internal GameFileSystem Install((string Name, string Text)[] archive, params (string Name, string Text)[] addon)
    {
        var zix = "1\n-\nDIR: assets.zfs\n-\n" + string.Concat(archive.Select(d => "1 " + d.Name + "\n"));
        var zfs = Build(0, archive.Select(d => M(d.Name, d.Text)).ToArray());

        return new GameFileSystem(
            temp.MakeInstall(
                new[] { ("assets.zfs", Encoding.Latin1.GetString(zfs)), ("startrek.zix", zix) }
                    .Concat(addon.Select(a => ("addon/" + a.Name, a.Text)))
                    .ToArray()
            )
        );
    }

    ResolvedDefinition Resolve(string name, params (string Name, string Text)[] archive) =>
        ResolvedDefinition.Resolve(Install(archive), name);

    [TestMethod]
    public void ThreeLevelChainChildWinsAndMarksOrigin()
    {
        var def = Resolve(
            "c.odf",
            ("a.odf", "hull = 1\r\nspeed = 5\r\nname = \"A\""),
            ("b.odf", "#include \"a.odf\"\r\nspeed = 6\r\nname = \"B\""),
            ("c.odf", "#include \"b.odf\"\r\nname = \"C\"")
        );
        def.GetString("name").Should().Be("C");
        def.GetInt("speed").Should().Be(6);
        def.GetInt("hull").Should().Be(1);
        def.Chain.ToArray().Should().Equal(new[] { "c.odf", "b.odf", "a.odf" });
        def.Problems.Count.Should().Be(0);
        def.Find("name")!.Origin.Should().Be(ValueOrigin.Own);
        def.Find("speed")!.Origin.Should().Be(ValueOrigin.Inherited);
        def.Find("speed")!.Source.Should().Be("b.odf");
        def.Find("hull")!.Source.Should().Be("a.odf");
    }

    [TestMethod]
    public void LaterIncludeBeatsEarlierOne()
    {
        var def = Resolve(
            "c.odf",
            ("a.odf", "x = 1"),
            ("b.odf", "x = 2"),
            ("c.odf", "#include \"a.odf\"\r\n#include \"b.odf\"")
        );
        def.GetInt("x").Should().Be(2);
    }

    [TestMethod]
    public void KeysMatchRegardlessOfCase()
    {
        var def = Resolve("a.odf", ("a.odf", "ShotDelay = 2.0f"));
        def.GetFloat("shotdelay").Should().Be(2.0f);
        def.GetFloat("SHOTDELAY").Should().Be(2.0f);
    }

    [TestMethod]
    public void IncludeNameMatchesRegardlessOfCase() =>
        Resolve("c.odf", ("a.odf", "x = 1"), ("c.odf", "#include \"A.ODF\"")).GetInt("x").Should().Be(1);

    [TestMethod]
    public void MissingKeyIsReportedForThatKey()
    {
        var e = FluentActions
            .Invoking(() => Resolve("a.odf", ("a.odf", "x = 1")).GetInt("y"))
            .Should()
            .ThrowExactly<DefinitionException>()
            .Which;
        e.Message.Should().Contain("a.odf");
        e.Message.Should().Contain("'y'");
    }

    [TestMethod]
    public void NonNumericValueAskedAsNumberIsReportedForThatKey()
    {
        var def = Resolve("a.odf", ("a.odf", "x = fast\r\ny = 3"));
        var e = FluentActions.Invoking(() => def.GetFloat("x")).Should().ThrowExactly<DefinitionException>().Which;
        e.Message.Should().Contain("'x'");
        FluentActions.Invoking(() => def.GetInt("x")).Should().ThrowExactly<DefinitionException>();
        def.GetInt("y").Should().Be(3);
    }

    [TestMethod]
    public void FractionAskedAsIntegerAndManyTokensAskedAsStringAreWrongType()
    {
        var def = Resolve("a.odf", ("a.odf", "x = 2.5\r\nl = 1 2"));
        FluentActions.Invoking(() => def.GetInt("x")).Should().ThrowExactly<DefinitionException>();
        FluentActions.Invoking(() => def.GetString("l")).Should().ThrowExactly<DefinitionException>();
    }

    [TestMethod]
    public void WholeNumberWrittenAsFloatIsAnInteger()
    {
        var def = Resolve("a.odf", ("a.odf", "a = 1.0\r\nb = 1f\r\nc = -2.0f\r\nd = 1.5"));
        def.GetInt("a").Should().Be(1);
        def.GetInt("b").Should().Be(1);
        def.GetInt("c").Should().Be(-2);
        var e = FluentActions.Invoking(() => def.GetInt("d")).Should().ThrowExactly<DefinitionException>().Which;
        e.Message.Should().Contain("is not an integer: 1.5");
    }

    [TestMethod]
    public void ListsStringsAndFloatsAsTheGameWritesThem()
    {
        var def = Resolve(
            "a.odf",
            ("a.odf", "c = 1.0 0.5f 0\r\nn = \"a b\" \"c\"\r\ntitle = \"Star Base\"\r\nwhen = 2.0f // s")
        );
        def.GetList("c").ToArray().Should().Equal(new[] { "1.0", "0.5f", "0" });
        def.GetList("n").ToArray().Should().Equal(new[] { "a b", "c" });
        def.GetString("title").Should().Be("Star Base");
        def.GetFloat("when").Should().Be(2.0f);
        float.Parse(def.GetList("c")[1].TrimEnd('f'), System.Globalization.CultureInfo.InvariantCulture)
            .Should()
            .Be(0.5f);
    }

    [TestMethod]
    public void IndexedKeysComeBackInNumericOrder()
    {
        var def = Resolve(
            "a.odf",
            ("a.odf", "weapon10 = \"j\"\r\nweapon2 = \"b\"\r\nweapon1 = \"a\"\r\nweaponry = \"x\"")
        );
        def.Indexed("weapon").Select(v => v.Tokens[0]).ToArray().Should().Equal(new[] { "a", "b", "j" });
    }

    [TestMethod]
    public void IncludeCycleIsReportedAndTerminates()
    {
        var def = Resolve("a.odf", ("a.odf", "#include \"b.odf\"\r\nx = 1"), ("b.odf", "#include \"a.odf\"\r\ny = 2"));
        def.Problems.Count.Should().Be(1);
        def.Problems[0].Should().Contain("cycle");
        def.GetInt("x").Should().Be(1);
        def.GetInt("y").Should().Be(2);
    }

    [TestMethod]
    public void MissingIncludeIsReportedForThatDefinitionOnly()
    {
        var install = Install(new[] { ("a.odf", "#include \"gone.odf\"\r\nx = 1"), ("b.odf", "y = 2") });
        var a = ResolvedDefinition.Resolve(install, "a.odf");
        a.Problems.Count.Should().Be(1);
        a.Problems[0].Should().Contain("gone.odf");
        a.GetInt("x").Should().Be(1);
        ResolvedDefinition.Resolve(install, "b.odf").Problems.Count.Should().Be(0);
    }

    [TestMethod]
    public void MissingDefinitionThrowsWithItsName()
    {
        var e = FluentActions
            .Invoking(() => Resolve("nope.odf", ("a.odf", "x = 1")))
            .Should()
            .ThrowExactly<System.IO.FileNotFoundException>()
            .Which;
        e.Message.Should().Contain("nope.odf");
    }

    [TestMethod]
    public void ABadIncludeLineStillResolvesAndIsNoted()
    {
        var def = Resolve("a.odf", ("a.odf", "#include foo.odf\r\nx = 1"));
        def.GetInt("x").Should().Be(1);
        def.Problems.Count.Should().Be(0);
        def.Notes.Count.Should().Be(1);
        def.Notes[0].Should().Contain("line 1");
    }

    [TestMethod]
    public void UnrecognizedLinesOfAnyChainMemberAreNotedWithItsName()
    {
        var def = Resolve("b.odf", ("a.odf", "x = 1\r\ngarbage line"), ("b.odf", "#include \"a.odf\""));
        def.Problems.Count.Should().Be(0);
        def.Notes.Count.Should().Be(1);
        def.Notes[0].Should().Contain("a.odf");
        def.Notes[0].Should().Contain("line 2");
    }

    [TestMethod]
    public void OverrideLayerValuesAreMarkedOverridden()
    {
        var install = Install(
            new[] { ("a.odf", "x = 1\r\ny = 1"), ("b.odf", "#include \"a.odf\"\r\nz = 1") },
            ("a.odf", "x = 9")
        );
        var def = ResolvedDefinition.Resolve(install, "b.odf");
        def.GetInt("x").Should().Be(9);
        def.Find("x")!.Origin.Should().Be(ValueOrigin.Overridden);
        def.Find("x")!.Source.Should().Be("a.odf");
        def.Find("z")!.Origin.Should().Be(ValueOrigin.Own);
        def.Has("y").Should().BeFalse("the override file replaces the archive file whole");
    }

    [TestMethod]
    public void DeepChainTerminatesWithAProblem()
    {
        var defs = Enumerable.Range(0, 300).Select(i => ($"d{i}.odf", $"#include \"d{i + 1}.odf\"")).ToArray();
        var def = Resolve("d0.odf", defs);
        (def.Problems.Count > 0).Should().BeTrue();
    }

    [TestMethod, Timeout(10000)]
    public void DoubledIncludeChainResolvesEachDefinitionOnce()
    {
        const int depth = 40;
        var defs = Enumerable
            .Range(0, depth)
            .Select(i => ($"d{i}.odf", $"#include \"d{i + 1}.odf\"\r\n#include \"d{i + 1}.odf\""))
            .ToList();
        defs.Add(($"d{depth}.odf", "x = 1"));
        var def = Resolve("d0.odf", defs.ToArray());
        def.Chain.Count.Should().Be(depth + 1);
        def.GetInt("x").Should().Be(1);
    }

    [TestMethod]
    public void IncludeWithUnreadableArchiveMemberIsReportedAndTheRestResolves()
    {
        var zix = "1\n-\nDIR: assets.zfs\n-\n1 a.odf\n1 b.odf\n";
        var zfs = Build(0, M("a.odf", "#include \"b.odf\"\r\nx = 1"), M("b.odf", "y = 2", 2));
        var files = new GameFileSystem(
            temp.MakeInstall(("assets.zfs", Encoding.Latin1.GetString(zfs)), ("startrek.zix", zix))
        );
        var def = ResolvedDefinition.Resolve(files, "a.odf");
        def.Problems.Count.Should().Be(1);
        def.Problems[0].Should().Contain("b.odf");
        def.GetInt("x").Should().Be(1);
    }

    [TestMethod]
    public void DefinitionFirstReachedAtTheDepthLimitStillResolvesItsIncludesViaAShallowerPath()
    {
        const int longChain = 62;
        var defs = new List<(string, string)>
        {
            ("root.odf", "#include \"short.odf\"\r\n#include \"long0.odf\""),
            ("short.odf", "#include \"mid.odf\""),
            ("mid.odf", "x = 1\r\n#include \"deep.odf\""),
            ("deep.odf", "y = 2"),
        };
        for (var i = 0; i < longChain; i++)
        {
            defs.Add(($"long{i}.odf", $"#include \"{(i + 1 < longChain ? $"long{i + 1}" : "mid")}.odf\""));
        }

        var def = Resolve("root.odf", defs.ToArray());
        def.GetInt("y").Should().Be(2);
        def.Chain.Count(c => c == "mid.odf").Should().Be(1);
    }

    [TestMethod]
    public void CycleBelowACutDefinitionIsListedOnceWhenAShallowerPathWalksItAgain()
    {
        const int longChain = 61;
        var defs = new List<(string, string)>
        {
            ("root.odf", "#include \"short.odf\"\r\n#include \"long0.odf\""),
            ("short.odf", "#include \"mid.odf\""),
            ("mid.odf", "x = 1\r\n#include \"deep.odf\""),
            ("deep.odf", "y = 2\r\n#include \"mid.odf\"\r\n#include \"deeper.odf\""),
            ("deeper.odf", "z = 3"),
        };
        for (var i = 0; i < longChain; i++)
        {
            defs.Add(($"long{i}.odf", $"#include \"{(i + 1 < longChain ? $"long{i + 1}" : "mid")}.odf\""));
        }

        var def = Resolve("root.odf", defs.ToArray());
        def.GetInt("z").Should().Be(3);
        def.Problems.Count(p => p.Contains("cycle")).Should().Be(1);
    }

    // The long path enters the cycle at mid, the shallower re-walk at deep: one cycle, one line.
    [TestMethod]
    public void CycleEnteredAtTwoMembersIsListedOnce()
    {
        const int longChain = 61;
        var defs = new List<(string, string)>
        {
            ("root.odf", "#include \"short.odf\"\r\n#include \"long0.odf\""),
            ("short.odf", "#include \"deep.odf\""),
            ("mid.odf", "x = 1\r\n#include \"deep.odf\""),
            ("deep.odf", "y = 2\r\n#include \"mid.odf\"\r\n#include \"deeper.odf\""),
            ("deeper.odf", "z = 3"),
        };
        for (var i = 0; i < longChain; i++)
        {
            defs.Add(($"long{i}.odf", $"#include \"{(i + 1 < longChain ? $"long{i + 1}" : "mid")}.odf\""));
        }

        var def = Resolve("root.odf", defs.ToArray());
        def.Problems.Where(p => p.Contains("cycle"))
            .ToArray()
            .Should()
            .Equal(new[] { "include cycle deep.odf -> mid.odf -> deep.odf" });
    }

    // Windows has no POSIX file modes; MSTest reports the test as skipped there.
    [TestMethod, System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void IncludeThatExistsButCannotBeReadIsReportedAndTheRestResolves()
    {
        if (System.OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("needs POSIX file modes");
        }

        var root = temp.MakeInstall(("addon/a.odf", "#include \"x.odf\"\r\nx = 1"), ("addon/x.odf", "y = 2"));
        var locked = System.IO.Path.Combine(root, "addon", "x.odf");
        System.IO.File.SetUnixFileMode(locked, System.IO.UnixFileMode.None);
        // Root reads a file whatever its mode (container CI), so the fault cannot be staged there.
        try
        {
            System.IO.File.ReadAllBytes(locked);
            Assert.Inconclusive("the file stays readable (running as root)");
        }
        catch (System.UnauthorizedAccessException) { }

        var def = ResolvedDefinition.Resolve(new GameFileSystem(root), "a.odf");
        def.Problems.Count.Should().Be(1);
        def.Problems[0].Should().Contain("x.odf");
        def.GetInt("x").Should().Be(1);
    }

    [TestMethod]
    public void IndexedKeyWithOverflowingSuffixIsListedLast()
    {
        var def = Resolve("a.odf", ("a.odf", "weapon99999999999999 = c\r\nweapon2 = b\r\nweapon1 = a"));
        def.Indexed("weapon")
            .Select(v => v.Key)
            .ToArray()
            .Should()
            .Equal(new[] { "weapon1", "weapon2", "weapon99999999999999" });
    }

    [TestMethod]
    public void DiamondIncludeResolvesTheSharedDefinitionOnce()
    {
        var def = Resolve(
            "top.odf",
            ("top.odf", "#include \"l.odf\"\r\n#include \"r.odf\""),
            ("l.odf", "#include \"base.odf\""),
            ("r.odf", "#include \"base.odf\""),
            ("base.odf", "x = 1\r\njunk line")
        );
        def.Chain.Count(c => c == "base.odf").Should().Be(1);
        def.Notes.Count.Should().Be(1);
        def.Problems.Count.Should().Be(0);
    }

    [TestMethod]
    public void NoteOfTheDefinitionItselfDoesNotRepeatItsName()
    {
        var notes = Resolve("a.odf", ("a.odf", "x = 1\r\ngarbage line")).Notes;
        notes[0].Should().Be("line 2: not a key = value line: garbage line");
    }

    [TestMethod]
    public void NonFiniteNumberAskedAsFloatIsReportedForThatKey()
    {
        var def = Resolve("a.odf", ("a.odf", "a = NaN\r\nb = Infinity\r\nc = -Infinity\r\nd = 1e999\r\ne = 1"));
        foreach (var key in new[] { "a", "b", "c", "d" })
        {
            FluentActions
                .Invoking(() => def.GetFloat(key))
                .Should()
                .ThrowExactly<DefinitionException>()
                .Which.Message.Should()
                .Contain($"'{key}'");
        }

        def.GetFloat("e").Should().Be(1f);
    }

    // The engine's rule, not confirmed against the game's reader: a repeated key in one file keeps its last value.
    [TestMethod]
    public void RepeatedKeyInOneFileKeepsTheLastValue() =>
        Resolve("a.odf", ("a.odf", "x = 1\r\nx = 2")).GetInt("x").Should().Be(2);

    // The engine's rule, not confirmed against the game's reader: includes are visited depth first, the
    // last include first, so a later include and everything it pulls in beat an earlier include's.
    [TestMethod]
    public void NestedIncludesFollowDepthFirstOrderLastIncludeFirst()
    {
        var def = Resolve(
            "c.odf",
            ("c.odf", "#include \"a.odf\"\r\n#include \"b.odf\""),
            ("a.odf", "#include \"p.odf\"\r\nx = 1"),
            ("p.odf", "y = p\r\nz = p"),
            ("b.odf", "#include \"q.odf\"\r\nx = 2"),
            ("q.odf", "y = q")
        );
        def.GetInt("x").Should().Be(2);
        def.GetString("y").Should().Be("q");
        def.GetString("z").Should().Be("p");
    }

    [TestMethod]
    public void IncludeNameWithoutQuotesIncludesNothing()
    {
        var def = Resolve("c.odf", ("a.odf", "x = 1"), ("c.odf", "#include a.odf\r\ny = 2"));
        def.GetInt("y").Should().Be(2);
        def.Has("x").Should().BeFalse();
    }

    [TestMethod]
    public void EveryListedDefinitionResolvesByItsListedNameAndAnAddonSubfolderFileIsNotListed()
    {
        var install = Install(new[] { ("a.odf", "x = 1") }, ("b.odf", "x = 2"), ("mods/s.odf", "x = 7"));
        var listed = DefinitionKind.Named(install, ".odf").ToArray();
        listed.Should().BeEquivalentTo(new[] { "a.odf", "b.odf" });
        foreach (var name in listed)
        {
            ResolvedDefinition.Resolve(install, name);
        }
    }

    // An install whose assets.zfs holds the given members, those with flags 2 compressed (no decompressor).
    GameFileSystem InstallWithCompressed(params (string Name, string Text, uint Flags)[] members) =>
        new(
            temp.MakeInstall(
                (
                    "assets.zfs",
                    Encoding.Latin1.GetString(Build(0, members.Select(m => M(m.Name, m.Text, m.Flags)).ToArray()))
                ),
                (
                    "startrek.zix",
                    "1\n-\nDIR: assets.zfs\n-\n" + string.Concat(members.Select(m => "1 " + m.Name + "\n"))
                )
            )
        );

    [TestMethod]
    public void RootDefinitionThatIsACompressedArchiveMemberThrowsItsReadFailureNotNotFound()
    {
        var install = InstallWithCompressed(("a.odf", "x = 1", 2));
        var e = FluentActions
            .Invoking(() => ResolvedDefinition.Resolve(install, "a.odf"))
            .Should()
            .ThrowExactly<UnsupportedFormatException>()
            .Which;
        e.Message.Should().Contain("a.odf");
        e.Message.Should().Contain("compressed");
    }

    // The read failure of a root is thrown, never listed: an include that fails the same way is listed in Problems.
    [TestMethod]
    public void IncludeThatIsACompressedArchiveMemberIsListedAndTheRootStillResolves()
    {
        var install = InstallWithCompressed(("b.odf", "x = 1", 2), ("a.odf", "#include \"b.odf\"\r\ny = 2", 0));
        var def = ResolvedDefinition.Resolve(install, "a.odf");
        def.GetInt("y").Should().Be(2);
        def.Problems.Count.Should().Be(1);
        def.Problems[0].Should().Contain("include 'b.odf' cannot be read (included by a.odf)");
        def.MissingIncludes.Count.Should().Be(0);
    }

    [TestMethod]
    public void TheReadFailurePredicateAcceptsTheFourReadFailureTypesAndRejectsOthers()
    {
        ResolvedDefinition.IsReadFailure(new System.IO.IOException()).Should().BeTrue();
        ResolvedDefinition.IsReadFailure(new System.IO.FileNotFoundException()).Should().BeTrue();
        ResolvedDefinition.IsReadFailure(new System.UnauthorizedAccessException()).Should().BeTrue();
        ResolvedDefinition.IsReadFailure(new OpenArmada.Formats.UnsupportedFormatException("x")).Should().BeTrue();
        ResolvedDefinition.IsReadFailure(new System.IO.InvalidDataException()).Should().BeTrue();
        ResolvedDefinition.IsReadFailure(new System.InvalidOperationException()).Should().BeFalse();
    }

    [TestMethod]
    public void NameWithWindows1252CharacterKeepsIt()
    {
        var install = new GameFileSystem(temp.MakeInstall(("addon/a.odf", "name = \"Kahless\u0092 Ship\"")));
        ResolvedDefinition.Resolve(install, "a.odf").GetString("name").Should().Be("Kahless’ Ship");
    }
}
