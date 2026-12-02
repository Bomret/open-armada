using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Formats;

namespace OpenArmada.Tests;

// Text tables (.ldl): a synthetic key and synthetic encoded files, built in code (INV-0001).
[TestClass]
public class TextTableTests
{
    static readonly byte[] Key = Enumerable.Range(0, TextTable.KeyLength).Select(i => (byte)(i * 7 + 3)).ToArray();

    static byte[] Encode(string plain, byte[]? key = null)
    {
        var k = key ?? Key;
        var bytes = Encoding.Latin1.GetBytes(plain);
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] ^= k[i % k.Length];
        }

        return bytes;
    }

    // Reads `text` as a file named t.ldl; `others` are the importable files.
    static TextTable Read(string text, params (string Name, string Text)[] others)
    {
        var map = others.ToDictionary(o => o.Name, o => Encode(o.Text));

        return TextTable.Read("t.ldl", Encode(text), Key, n => map.GetValueOrDefault(n));
    }

    [TestMethod]
    public void NestedBlocksHoldStringEntriesAddressedByBlockPathAndKey()
    {
        var t = Read(
            "switch {\r\n  Default {\r\n    string file \"default.ldl\"\r\n  }\r\n  string a \"b\"\r\n}\r\nplain:parent { string k \"v\" }\r\n"
        );
        t.Blocks.Select(b => b.Path).ToArray().Should().Equal(new[] { "switch", "switch.Default", "plain" });
        t.Blocks[2].Parent.Should().Be("parent");
        t.Entries.Select(e => $"{e.Block}/{e.Key}/{e.Value}")
            .ToArray()
            .Should()
            .Equal(new[] { "switch.Default/file/default.ldl", "switch/a/b", "plain/k/v" });
        t.Entries[0].Line.Should().Be(3);
        t.Entries[0].File.Should().Be("t.ldl");
        t.Notes.Count.Should().Be(0);
    }

    [TestMethod]
    public void ABlockReopenedWithAnotherParentKeepsTheFirstAndNotesTheDifference()
    {
        var t = Read("b:p { string a \"1\" }\nb:q { string c \"2\" }\nb:p { }\nb { }\n");
        t.Blocks.Single().Parent.Should().Be("p");
        t.Entries.Count.Should().Be(2);
        var notes = t.Notes.Where(n => n.Contains("'b'") && n.Contains("parent")).ToList();
        notes.Count.Should().Be(1, string.Join("|", t.Notes));
        notes[0].Should().StartWith("t.ldl:2:");
    }

    [TestMethod]
    public void AHeaderWithoutASpaceBeforeTheBraceIsANoteNotABlock()
    {
        var t = Read("b{ string a \"1\" }\n");
        t.Blocks.Count.Should().Be(0);
        t.Notes.Any(n => n.StartsWith("t.ldl:1:") && n.Contains("b{")).Should().BeTrue(string.Join("|", t.Notes));
    }

    [TestMethod]
    public void CommentsOutsideQuotesTemplatesAndTheDollarEndAreHandled()
    {
        var t = Read(
            "# head\nb { # open\n string a \"x # not a comment\" # tail\n template\n string c \"d\"\n}\n$\nb { string never \"1\" }\n"
        );
        t.Entries.Select(e => e.Value).ToArray().Should().Equal(new[] { "x # not a comment", "d" });
        t.Notes.Count.Should().Be(0);
    }

    [TestMethod]
    public void QuotedValuesDecodeEscapesContinuationsAndSpanLines()
    {
        var t = Read(
            "b {\n string e \"q\\\"s\\\\t\\tn\\nz\"\n string c \"\\\r\n  long\"\n string m \"one\r\ntwo\"\n}\n"
        );
        t.Entries[0].Value.Should().Be("q\"s\\t\tn\nz");
        t.Entries[1].Value.Should().Be("  long");
        t.Entries[2].Value.Should().Be("one\r\ntwo");
    }

    [TestMethod]
    public void ByteBeyondAsciiIsReadAsWindows1252()
    {
        Read("b { string p \"Pentium®\" }").Entries.Single().Value.Should().Be("Pentium®");
        // 0x80 is the euro sign in Windows-1252 and a control character in Latin-1.
        Read("b { string p \"\u0080\" }").Entries.Single().Value.Should().Be("€");
    }

    [TestMethod]
    public void ImportLoadsTheNamedFileAtTopLevelEachDecodedOnItsOwn()
    {
        var t = Read("import \"o.ldl\"\nb { string a \"1\" }\n", ("o.ldl", "b { string o \"2\" }\n"));
        t.Entries.Select(e => e.File).ToArray().Should().Equal(new[] { "o.ldl", "t.ldl" });
        t.Blocks.Select(b => b.Path).ToArray().Should().Equal(new[] { "b" });
    }

    [TestMethod]
    public void ImportCycleTerminatesMissingImportAndImportInABlockAreNotes()
    {
        var t = Read(
            "import \"a.ldl\"\nimport \"nope.ldl\"\nb { import \"a.ldl\" }\n",
            ("a.ldl", "import \"t.ldl\"\nz { string y \"1\" }\n")
        );
        t.Entries.Count.Should().Be(1);
        t.Notes.Any(n => n.StartsWith("a.ldl:1:") && n.Contains("cycle")).Should().BeTrue(string.Join("|", t.Notes));
        t.Notes.Any(n => n.StartsWith("t.ldl:2:") && n.Contains("nope.ldl")).Should().BeTrue(string.Join("|", t.Notes));
        t.Notes.Any(n => n.StartsWith("t.ldl:3:") && n.Contains("inside a block"))
            .Should()
            .BeTrue(string.Join("|", t.Notes));
    }

    [TestMethod]
    [DataRow("/t.ldl")]
    [DataRow("\\t.ldl")]
    [DataRow("T.LDL")]
    [DataRow("//t.ldl")]
    [DataRow("\\/t.ldl")]
    public void AnImportOfTheTopFileUnderAnotherSpellingIsOneCycleNoteAndTheRestLoads(string spelling)
    {
        var t = Read($"import \"{spelling.Replace("\\", "\\\\")}\"\nb {{ string k \"v\" }}\n");
        t.Entries.Count.Should().Be(1);
        t.Notes.Count.Should().Be(1, string.Join("|", t.Notes));
        (t.Notes[0].StartsWith("t.ldl:1:") && t.Notes[0].Contains("cycle")).Should().BeTrue(t.Notes[0]);
    }

    [TestMethod]
    public void AnImportOfAnOpenFileInAFolderUnderAnotherSpellingIsACycle()
    {
        var t = Read(
            "import \"sub/x.ldl\"\nb { string k \"v\" }\n",
            ("sub/x.ldl", "import \"\\\\x.ldl\"\nimport \"X.LDL\"\n")
        );
        t.Entries.Count.Should().Be(1);
        t.Notes.Count(n => n.Contains("cycle")).Should().Be(2, string.Join("|", t.Notes));
        t.Notes.Any(n => n.StartsWith("sub/x.ldl:1:") && n.Contains("cycle"))
            .Should()
            .BeTrue(string.Join("|", t.Notes));
    }

    [TestMethod]
    public void SpellingsThatOpenDifferentFilesAreNotACycle()
    {
        var t = Read(
            "import \"./t.ldl\"\nimport \"sub/../t.ldl\"\n",
            ("./t.ldl", "b { string k \"dot\" }\n"),
            ("sub/../t.ldl", "c { string k \"dotdot\" }\n")
        );
        t.Entries.Select(e => e.Value).ToArray().Should().Equal(new[] { "dot", "dotdot" });
        t.Notes.Count.Should().Be(0, string.Join("|", t.Notes));
    }

    [TestMethod]
    public void AChainOfSixtyFiveImportsEndsWithOneNoteNamingFileLineAndTheLimit()
    {
        var files = Enumerable
            .Range(1, 65)
            .Select(i => ($"f{i}.ldl", (i < 65 ? $"import \"f{i + 1}.ldl\"\n" : "") + $"b{i} {{ string k \"{i}\" }}\n"))
            .ToArray();
        var t = Read("import \"f1.ldl\"\n", files);
        t.Notes.Count.Should().Be(1, string.Join("|", t.Notes));
        (t.Notes[0].StartsWith("f63.ldl:1:") && t.Notes[0].Contains("64")).Should().BeTrue(t.Notes[0]);
        t.Entries.Select(e => e.Value)
            .ToArray()
            .Should()
            .Equal(Enumerable.Range(1, 63).Reverse().Select(i => $"{i}").ToArray());
    }

    [TestMethod]
    public void AChainWhereEachFileImportsTheNextTwiceEndsWithOneNoteNamingFileLineAndTheFileLimit()
    {
        var files = Enumerable
            .Range(1, 20)
            .Select(i =>
                (
                    $"f{i}.ldl",
                    (i < 20 ? $"import \"f{i + 1}.ldl\"\nimport \"f{i + 1}.ldl\"\n" : "")
                        + $"b{i} {{ string k \"{i}\" }}\n"
                )
            )
            .ToArray();
        var t = Read("import \"f1.ldl\"\n", files);
        t.Notes.Count.Should().Be(1, string.Join("|", t.Notes));
        (Regex.IsMatch(t.Notes[0], @"^f\d+\.ldl:[12]:") && t.Notes[0].Contains("1024")).Should().BeTrue(t.Notes[0]);
        t.Entries.Count.Should().Be(1024);
    }

    [TestMethod]
    public void UnknownStatementsAndMalformedEntriesAreNotesWithFileAndLineAndTheRestLoads()
    {
        var t = Read("junk\nb {\n string a unquoted\n string c \"ok\"\n}\n}\nd {\n");
        t.Entries.Select(e => e.Value).ToArray().Should().Equal(new[] { "ok" });
        var notes = string.Join("|", t.Notes);
        t.Notes.Any(n => n.StartsWith("t.ldl:1:") && n.Contains("junk")).Should().BeTrue(notes);
        t.Notes.Any(n => n.StartsWith("t.ldl:3:") && n.Contains("not quoted")).Should().BeTrue(notes);
        t.Notes.Any(n => n.StartsWith("t.ldl:6:")).Should().BeTrue(notes);
        t.Notes.Any(n => n.StartsWith("t.ldl:7:") && n.Contains("not closed")).Should().BeTrue(notes);
    }

    [TestMethod]
    public void TextThatDoesNotDecodeWithTheKeyIsUnsupported()
    {
        var wrong = Key.Select(b => (byte)(b * 5 + 1)).ToArray(); // 200 decoded characters: some fall below 32
        var e = FluentActions
            .Invoking(() =>
                TextTable.Read("t.ldl", Encode("b { string a \"" + new string('a', 200) + "\" }\n"), wrong, _ => null)
            )
            .Should()
            .ThrowExactly<UnsupportedFormatException>()
            .Which;
        e.Message.Should().Contain("t.ldl");
    }

    [TestMethod]
    public void AnUnterminatedQuotedTokenIsANoteNamingFileAndLineWhereItOpens()
    {
        var t = Read("b {\n string a \"abc\n");
        t.Notes.Contains("t.ldl:2: text is not closed").Should().BeTrue(string.Join("|", t.Notes));
    }

    [TestMethod]
    public void AStringEntryCutOffAtTheEndIsANoteAndTheBlockIsLeftOpen()
    {
        var t = Read("b {\n string a");
        t.Entries.Count.Should().Be(0);
        t.Notes.Contains("t.ldl:2: 'string' entry is cut off").Should().BeTrue(string.Join("|", t.Notes));
        t.Notes.Contains("t.ldl:1: block 'b' is not closed").Should().BeTrue(string.Join("|", t.Notes));
    }

    [TestMethod]
    [DataRow("import")]
    [DataRow("import unquoted.ldl")]
    public void AnImportWithNoQuotedNameIsANote(string text)
    {
        var t = Read(text + "\n");
        t.Notes.Contains("t.ldl:1: import needs a quoted file name").Should().BeTrue(string.Join("|", t.Notes));
    }

    [TestMethod]
    public void AnImportThatDoesNotDecodeWithTheKeyIsANoteNamingItAndTheRestLoads()
    {
        var wrong = Key.Select(b => (byte)(b * 5 + 1)).ToArray();
        var imported = Encode("b { string a \"" + new string('a', 200) + "\" }\n", wrong);
        var t = TextTable.Read(
            "t.ldl",
            Encode("import \"x.ldl\"\nc { string k \"v\" }\n"),
            Key,
            n => n == "x.ldl" ? imported : null
        );
        string.Join("|", t.Entries.Select(e => $"{e.Block}/{e.Key}/{e.Value}")).Should().Be("c/k/v");
        var note = t.Notes.Single();
        note.Should().StartWith("t.ldl:1: import 'x.ldl': x.ldl: does not decode to text with the key");
    }

    [TestMethod]
    public void TheKeyIsTheFourHundredBytesAtTheKnownOffsetOfSplashExe()
    {
        var exe = new byte[TextTable.KeyOffset + TextTable.KeyLength];
        Key.CopyTo(exe, TextTable.KeyOffset);
        TextTable.KeyFrom("splash.exe", exe).Should().Equal(Key);
        var e = FluentActions
            .Invoking(() => TextTable.KeyFrom("splash.exe", exe[..^1]))
            .Should()
            .ThrowExactly<UnsupportedFormatException>()
            .Which;
        e.Message.Should().Contain("too short");
    }

    [TestMethod]
    public void AKeyOfAnotherLengthThanTheFileKeyIsUnsupported()
    {
        foreach (var key in new[] { Array.Empty<byte>(), Key[..^1] })
        {
            var e = FluentActions
                .Invoking(() => TextTable.Read("t.ldl", Encode("b { }"), key, _ => null))
                .Should()
                .ThrowExactly<UnsupportedFormatException>()
                .Which;
            e.Message.Should().Contain("400");
        }
    }

    // --- the kind: the key is read from splash.exe of the install at run time ---

    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    string Latin1(byte[] b) => Encoding.Latin1.GetString(b);

    GameFileSystem Install(bool withSplash, params (string Path, string Content)[] files)
    {
        var exe = new byte[TextTable.KeyOffset + TextTable.KeyLength];
        Key.CopyTo(exe, TextTable.KeyOffset);
        var all = files.ToList();
        if (withSplash)
        {
            all.Add(("splash.exe", Latin1(exe)));
        }

        return new GameFileSystem(temp.MakeInstall(all.ToArray()));
    }

    [TestMethod]
    public void TextTablesAreTheRootLdlFilesDecodedWithTheKeyOfSplashExe()
    {
        var files = Install(true, ("string.ldl", Latin1(Encode("b { string p \"Pentium®\" }"))), ("a/b.ldl", ""));
        var kind = new TextTableKind();
        kind.Enumerate(files).ToArray().Should().Equal(new[] { "string.ldl" });
        ((TextTable)kind.Load(files, "string.ldl")).Entries.Single().Value.Should().Be("Pentium®");
    }

    [TestMethod]
    public void TextTableImportsResolveThroughTheInstall()
    {
        var files = Install(
            true,
            ("default.ldl", Latin1(Encode("import \"string.ldl\"\n"))),
            ("string.ldl", Latin1(Encode("b { string p \"1\" }")))
        );
        ((TextTable)new TextTableKind().Load(files, "default.ldl")).Entries.Single().File.Should().Be("string.ldl");
    }

    [TestMethod]
    public void AnImportResolvesRelativeToTheFolderOfTheImportingFile()
    {
        var files = Install(
            true,
            ("default.ldl", Latin1(Encode("import \"sub/a.ldl\"\n"))),
            ("sub/a.ldl", Latin1(Encode("import \"b.ldl\"\n"))),
            ("sub/b.ldl", Latin1(Encode("b { string p \"1\" }"))),
            ("b.ldl", Latin1(Encode("b { string p \"root\" }")))
        );
        var t = (TextTable)new TextTableKind().Load(files, "default.ldl");
        t.Entries.Single().Value.Should().Be("1");
        t.Notes.Count.Should().Be(0, string.Join("|", t.Notes));
    }

    [TestMethod]
    public void AnImportOutOfTheInstallRootIsNotFoundAndBecomesANote()
    {
        // A real x.ldl sits one folder above the install root, so an import that escapes would read it.
        var exe = new byte[TextTable.KeyOffset + TextTable.KeyLength];
        Key.CopyTo(exe, TextTable.KeyOffset);
        var root = temp.MakeInstall(
            ("x.ldl", Latin1(Encode("b { string p \"escaped\" }"))),
            ("game/SOD/a.sod", ""),
            ("game/splash.exe", Latin1(exe)),
            ("game/default.ldl", Latin1(Encode("import \"..\\x.ldl\"\nimport \"../x.ldl\"\n")))
        );
        var files = new GameFileSystem(System.IO.Path.Combine(root, "game"));
        var t = (TextTable)new TextTableKind().Load(files, "default.ldl");
        ((t.Entries.Count, t.Notes.Count(n => n.Contains("not found")))).Should().Be((0, 2), string.Join("|", t.Notes));
    }

    [TestMethod]
    public void TextTablesSplashExeAndImportsAreReadFromTheInstallRootByPathNotThroughTheAddonLayer()
    {
        var exe = new byte[TextTable.KeyOffset + TextTable.KeyLength];
        Key.CopyTo(exe, TextTable.KeyOffset);
        var files = Install(
            true,
            ("default.ldl", Latin1(Encode("import \"string.ldl\"\nb { string r \"root\" }"))),
            ("string.ldl", Latin1(Encode("c { string r \"root\" }"))),
            ("addon/default.ldl", Latin1(Encode("b { string r \"addon\" }"))),
            ("addon/string.ldl", Latin1(Encode("c { string r \"addon\" }"))),
            ("addon/splash.exe", Latin1(new byte[exe.Length])),
            ("addon/only.ldl", Latin1(Encode("b { }")))
        );
        var t = (TextTable)new TextTableKind().Load(files, "default.ldl");
        t.Entries.Select(e => e.Value).ToArray().Should().Equal(new[] { "root", "root" });
        t.Notes.Count.Should().Be(0, string.Join("|", t.Notes));
        FluentActions
            .Invoking(() => new TextTableKind().Load(files, "only.ldl"))
            .Should()
            .ThrowExactly<System.IO.FileNotFoundException>();
    }

    [TestMethod]
    public void WithoutSplashExeATextTableIsUnsupportedWithThatReason()
    {
        var files = Install(false, ("string.ldl", Latin1(Encode("b { }"))));
        var e = FluentActions
            .Invoking(() => new TextTableKind().Load(files, "string.ldl"))
            .Should()
            .ThrowExactly<UnsupportedFormatException>()
            .Which;
        e.Message.Should().Contain("splash.exe");
    }
}
