using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Diagnostics;
using OpenArmada.Formats;
using static OpenArmada.Tests.SodBytes;

namespace OpenArmada.Tests;

// Models and their sprite tables and team colors, through an install built in code (INV-0001).
[TestClass]
public class ModelCheckTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    const string Flip =
        "sprite_table\n@animation flip\noffset 4 1.0 step\n@auto=square\n@keyframes\n@reference=128\ngate gatetex 0 0 32 32 @anim=flip\n";

    GameFileSystem Install(params (string Path, string Content)[] files) => new(temp.MakeInstall(files));

    static string Latin1(byte[] b) => System.Text.Encoding.Latin1.GetString(b);

    [TestMethod]
    public void AnimationIsFoundByItsOwnName()
    {
        var a = ModelRules.FindAnimation(Install(("Sprites/t.spr", Flip)), "flip")!;
        a.Count.Should().Be(4);
    }

    [TestMethod]
    public void AnimationIsFoundByTheNameOfASpriteThatPlaysIt()
    {
        ModelRules.FindAnimation(Install(("Sprites/t.spr", Flip)), "gate")!.Name.Should().Be("flip");
    }

    [TestMethod]
    public void UnknownAnimationIsNotFound()
    {
        ModelRules.FindAnimation(Install(("Sprites/t.spr", Flip)), "nothing").Should().BeNull();
    }

    [TestMethod]
    public void CheckReportsAnUnknownTextureMaterialWithNodeAndName()
    {
        var files = Install(
            (
                "SOD/m.sod",
                Latin1(
                    new SodBytes(1.8f)
                        .Lighting(("lit", 1f, 1))
                        .Nodes(
                            new NodeSpec
                            {
                                Name = "hull",
                                Parent = "",
                                Mesh = Triangle("sparkly"),
                            }
                        )
                        .End()
                )
            )
        );
        var notes = new ModelKind().Check(files, "m.sod");
        notes.Single().Should().Contain("'hull'");
        notes.Single().Should().Contain("'sparkly'");
    }

    [TestMethod]
    public void CheckReportsAnUnknownLightingModel()
    {
        var files = Install(
            (
                "SOD/m.sod",
                Latin1(
                    new SodBytes(1.8f)
                        .Lighting(("lit", 1f, 9))
                        .Nodes(
                            new NodeSpec
                            {
                                Name = "hull",
                                Parent = "",
                                Mesh = Triangle(),
                            }
                        )
                        .End()
                )
            )
        );
        new ModelKind().Check(files, "m.sod").Single().Should().Contain("'lit'");
    }

    [TestMethod]
    public void AnAnimationReferenceNoTableDefinesIsUnresolvedNotANote()
    {
        var files = Install(
            (
                "SOD/m.sod",
                Latin1(
                    new SodBytes(1.8f)
                        .Lighting(("lit", 1f, 1))
                        .Nodes(
                            new NodeSpec
                            {
                                Name = "hull",
                                Parent = "",
                                Mesh = Triangle(),
                            }
                        )
                        .End((4, "hull", "spin", 0f))
                )
            )
        );
        new ModelKind().Check(files, "m.sod").Count.Should().Be(0);
        new ModelKind().Unresolved(files, "m.sod").ToArray().Should().Contain("spin");
    }

    // Two references give two identical lines; each missing animation removes its own one.
    [TestMethod]
    public void RepeatedReferenceToAMissingAnimationLeavesNoNote()
    {
        var files = Install(
            (
                "SOD/m.sod",
                Latin1(
                    new SodBytes(1.8f)
                        .Lighting(("lit", 1f, 1))
                        .Nodes(
                            new NodeSpec
                            {
                                Name = "hull",
                                Parent = "",
                                Mesh = Triangle(),
                            }
                        )
                        .End((4, "hull", "spin", 0f), (4, "hull", "spin", 0f))
                )
            )
        );
        (
            (
                new ModelKind().Check(files, "m.sod").Count,
                new ModelKind().Unresolved(files, "m.sod").Count(u => u == "spin")
            )
        )
            .Should()
            .Be((0, 1));
    }

    [TestMethod]
    public void CheckAcceptsAnAnimationReferenceASpriteTableDefines()
    {
        var files = Install(
            ("Sprites/t.spr", Flip),
            (
                "SOD/m.sod",
                Latin1(
                    new SodBytes(1.8f)
                        .Lighting(("lit", 1f, 1))
                        .Nodes(
                            new NodeSpec
                            {
                                Name = "hull",
                                Parent = "",
                                Mesh = Triangle(),
                            }
                        )
                        .End((4, "hull", "flip", 0.5f))
                )
            )
        );
        new ModelKind().Check(files, "m.sod").Count.Should().Be(0);
    }

    [TestMethod]
    public void CheckReportsAnAnimationReferenceOfAnUnknownTypeNamingTheNodeAndType()
    {
        var files = Install(
            (
                "SOD/m.sod",
                Latin1(
                    new SodBytes(1.8f)
                        .Lighting(("lit", 1f, 1))
                        .Nodes(
                            new NodeSpec
                            {
                                Name = "hull",
                                Parent = "",
                                Mesh = Triangle(),
                            }
                        )
                        .End((7, "hull", "spin", 0f))
                )
            )
        );
        var note = new ModelKind().Check(files, "m.sod").Single();
        note.Should().Contain("'hull'");
        note.Should().Contain("type 7");
    }

    [TestMethod]
    public void CheckReportsAnAnimationOfACountOfZeroFromATable()
    {
        var files = Install(
            (
                "Sprites/t.spr",
                "sprite_table\n@animation flip\noffset 0 1.0 step\n@auto=square\n@keyframes\n@reference=128\n"
            ),
            (
                "SOD/m.sod",
                Latin1(
                    new SodBytes(1.8f)
                        .Lighting(("lit", 1f, 1))
                        .Nodes(
                            new NodeSpec
                            {
                                Name = "hull",
                                Parent = "",
                                Mesh = Triangle(),
                            }
                        )
                        .End((4, "hull", "flip", 0f))
                )
            )
        );
        var note = new ModelKind().Check(files, "m.sod").Single();
        note.Should().Contain("'flip'");
        note.Should().Contain("no frames");
    }

    [TestMethod]
    public void BrokenModelIsReportedForThatModelAndTheCheckGoesOn()
    {
        var bad = Triangle() with { Corners = new[] { (0, 0), (1, 1), (50, 2) } };
        var files = Install(
            (
                "SOD/bad.sod",
                Latin1(
                    new SodBytes(1.8f)
                        .Lighting(("lit", 1f, 1))
                        .Nodes(
                            new NodeSpec
                            {
                                Name = "hull",
                                Parent = "",
                                Mesh = bad,
                            },
                            new NodeSpec { Name = "lost", Parent = "nowhere" }
                        )
                        .End()
                )
            ),
            (
                "SOD/ok.sod",
                Latin1(
                    new SodBytes(1.8f)
                        .Lighting(("lit", 1f, 1))
                        .Nodes(
                            new NodeSpec
                            {
                                Name = "hull",
                                Parent = "",
                                Mesh = Triangle(),
                            }
                        )
                        .End()
                )
            )
        );
        using var output = new CapturedLog();
        var code = AssetCheck.Run(
            Path.GetDirectoryName(Path.GetDirectoryName(files.Find("bad.sod")!)!),
            new AssetKind[] { new ModelKind() }
        );
        code.Should().Be(0);
        output.ToString().Should().Contain("NOTE models/bad.sod: node 'hull': a face corner uses vertex 50");
        output.ToString().Should().Contain("NOTE models/bad.sod: node 'lost' names the parent 'nowhere'");
        output.ToString().Should().Contain("models: 2 loaded");
    }

    static byte[] Model(params NodeSpec[] nodes) => new SodBytes(1.8f).Lighting(("lit", 1f, 1)).Nodes(nodes).End();

    [TestMethod]
    public void LightingMaterialOfAnotherModelIsFoundByName()
    {
        // Lighting materials are global by name in the game: a model may use one another model defines.
        var files = Install(
            (
                "SOD/a.sod",
                Latin1(
                    new SodBytes(1.8f)
                        .Lighting(("shared", 1f, 2))
                        .Nodes(
                            new NodeSpec
                            {
                                Name = "hull",
                                Parent = "",
                                Mesh = Triangle(lighting: "shared"),
                            }
                        )
                        .End()
                )
            ),
            (
                "SOD/b.sod",
                Latin1(
                    Model(
                        new NodeSpec
                        {
                            Name = "hull",
                            Parent = "",
                            Mesh = Triangle(lighting: "shared"),
                        }
                    )
                )
            )
        );
        var b = (Sod)new ModelKind().Load(files, "b.sod");
        ModelRules.FindLightingMaterial(files, b, "shared")!.Model.Should().Be(2);
        new ModelKind().Check(files, "b.sod").Count.Should().Be(0);
    }

    // The game loads the override copy of a model, never the stock copy it replaces, so the override's
    // material is the one other models find.
    [TestMethod]
    public void LightingMaterialOfAnOverrideModelWinsOverTheStockCopy()
    {
        var files = Install(
            ("SOD/a.sod", Latin1(new SodBytes(1.8f).Lighting(("shared", 1f, 1)).Nodes().End())),
            ("addon/a.sod", Latin1(new SodBytes(1.8f).Lighting(("shared", 1f, 2)).Nodes().End())),
            (
                "SOD/b.sod",
                Latin1(
                    Model(
                        new NodeSpec
                        {
                            Name = "hull",
                            Parent = "",
                            Mesh = Triangle(lighting: "shared"),
                        }
                    )
                )
            )
        );
        var b = (Sod)new ModelKind().Load(files, "b.sod");
        ModelRules.FindLightingMaterial(files, b, "shared")!.Model.Should().Be(2);
    }

    // A software-renderer copy behind a main model of its name is never loaded by the game, so a material
    // only that copy defines is defined nowhere.
    [TestMethod]
    public void LightingMaterialOnlyAShadowedSoftwareCopyDefinesIsNotFound()
    {
        var files = Install(
            ("SOD/a.sod", Latin1(Model())),
            ("SOD/Software/a.sod", Latin1(new SodBytes(1.8f).Lighting(("soft", 1f, 2)).Nodes().End())),
            (
                "SOD/b.sod",
                Latin1(
                    Model(
                        new NodeSpec
                        {
                            Name = "hull",
                            Parent = "",
                            Mesh = Triangle(lighting: "soft"),
                        }
                    )
                )
            )
        );
        var b = (Sod)new ModelKind().Load(files, "b.sod");
        ModelRules.FindLightingMaterial(files, b, "soft").Should().BeNull();
    }

    [TestMethod]
    public void EmptyLightingMaterialNameIsNoMaterialEvenWhenTheModelDefinesOneNamedThat()
    {
        var files = Install(
            (
                "SOD/m.sod",
                Latin1(
                    new SodBytes(1.8f)
                        .Lighting(("", 1f, 2))
                        .Nodes(
                            new NodeSpec
                            {
                                Name = "hull",
                                Parent = "",
                                Mesh = Triangle(lighting: ""),
                            }
                        )
                        .End()
                )
            )
        );
        var sod = (Sod)new ModelKind().Load(files, "m.sod");
        ModelRules.FindLightingMaterial(files, sod, "").Should().BeNull();
        string.Join("\n", ModelRules.Analyze(files, sod).Problems).Should().Contain("name no lighting material");
    }

    [TestMethod]
    public void LightingMaterialNoModelDefinesIsReportedWithNodeAndName()
    {
        var files = Install(
            (
                "SOD/m.sod",
                Latin1(
                    Model(
                        new NodeSpec
                        {
                            Name = "hull",
                            Parent = "",
                            Mesh = Triangle(lighting: "ghost"),
                        }
                    )
                )
            )
        );
        var note = new ModelKind().Check(files, "m.sod").Single();
        note.Should().Contain("'hull'");
        note.Should().Contain("'ghost'");
    }

    [TestMethod]
    public void GroupsNamingNoLightingMaterialAreReportedOncePerModel()
    {
        // The game gives such a group its default material; the engine stands in for it and says so once.
        var files = Install(
            (
                "SOD/m.sod",
                Latin1(
                    Model(
                        new NodeSpec
                        {
                            Name = "a",
                            Parent = "",
                            Mesh = Triangle(lighting: ""),
                        },
                        new NodeSpec
                        {
                            Name = "b",
                            Parent = "",
                            Mesh = Triangle(lighting: ""),
                        }
                    )
                )
            )
        );
        var note = new ModelKind().Check(files, "m.sod").Single();
        note.Should().Contain("2 groups");
        note.Should().Contain("no lighting material");
    }

    [TestMethod]
    public void UnknownSpriteTextureMaterialIsReportedWithTableAndSprite()
    {
        var files = Install(
            (
                "Sprites/t.spr",
                "sprite_table\n@tmaterial=sparkly\ngate gatetex 0 0 32 32\n@tmaterial=additive\nok gatetex 0 0 32 32\n"
            )
        );
        var notes = new SpriteTableKind()
            .Check(files, "Sprites/t.spr")
            .Where(n => n.Contains("texture material"))
            .ToList();
        notes.Count.Should().Be(1);
        notes[0].Should().Contain("'sparkly'");
        notes[0].Should().Contain("'gate'");
        notes[0].Should().Contain("t.spr");
    }

    [TestMethod]
    public void TeamColorNotesReachTheAssetCheck()
    {
        var files = Install(("addon/teamcolor.odf", "red = 1 0\n"));
        var kind = new TeamColorKind();
        var notes = kind.Check(files, kind.Enumerate(files).Single());
        notes.Any(n => n.Contains("'red'")).Should().BeTrue();
    }

    [TestMethod]
    public void MissingTeamColorFileIsReportedByTheAssetCheck()
    {
        var files = Install();
        var kind = new TeamColorKind();
        kind.Check(files, kind.Enumerate(files).Single()).Any(n => n.Contains("teamcolor.odf")).Should().BeTrue();
    }

    GameFileSystem InstallWithCompressedTeamColors() =>
        Install(("addon/x.zfs", Latin1(ZfsBuilder.Build(0, ZfsBuilder.M("teamcolor.odf", "red = 1 0 0\n", 2)))));

    [TestMethod]
    public void ReadOfACompressedTeamColorFileIsAllBlackWithOneProblemNamingFileAndReason()
    {
        var team = TeamColors.Read(InstallWithCompressedTeamColors());
        TeamColors.SlotNames.Count.Should().Be(27);
        TeamColors.SlotNames.All(s => team.Color(s) == Vector3.Zero).Should().BeTrue();
        team.ReadProblem!.Cause.Should().Be(TeamColorReadCause.Unsupported);
        team.ReadProblem.Text.Should().Contain("teamcolor.odf");
        team.ReadProblem.Text.Should().Contain("compressed");
        team.Notes.Count.Should().Be(0);
        // The model preview's problems line and its log entry: the read problem alone, a WARN like the asset check's.
        team.Findings.Should().Equal((Level.Warn, team.ReadProblem.Text));
    }

    // Windows has no POSIX file modes; MSTest reports the test as skipped there.
    [TestMethod, System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void ReadOfATeamColorFileThatFailsToReadIsAnErrorNamingFileAndReason()
    {
        if (System.OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("needs POSIX file modes");
        }

        var root = temp.MakeInstall(("addon/teamcolor.odf", "red = 1 0 0\n"));
        var locked = Path.Combine(root, "addon", "teamcolor.odf");
        File.SetUnixFileMode(locked, UnixFileMode.None);
        // Root reads a file whatever its mode (container CI), so the fault cannot be staged there.
        try
        {
            File.ReadAllBytes(locked);
            Assert.Inconclusive("the file stays readable (running as root)");
        }
        catch (System.UnauthorizedAccessException) { }

        var team = TeamColors.Read(new GameFileSystem(root));

        TeamColors.SlotNames.All(s => team.Color(s) == Vector3.Zero).Should().BeTrue();
        team.ReadProblem!.Cause.Should().Be(TeamColorReadCause.Unreadable);
        team.ReadProblem.Text.Should().Contain("teamcolor.odf");
        team.ReadProblem.Text.Should().Contain(locked);
        team.Findings.Should().Equal((Level.Error, team.ReadProblem.Text));
    }

    [TestMethod]
    public void ReadOfAMissingTeamColorFileKeepsTheMissingFileNote()
    {
        var team = TeamColors.Read(Install());
        team.ReadProblem.Should().BeNull();
        team.Notes.Single().Should().Be("teamcolor.odf not found: every team color is black");
        team.Findings.Should().Equal((Level.Warn, "teamcolor.odf not found: every team color is black"));
    }

    [TestMethod]
    public void ReadOfAReadableTeamColorFileHasNoProblem()
    {
        var team = TeamColors.Read(Install(("addon/teamcolor.odf", "red = 1 0 0\n")));
        team.ReadProblem.Should().BeNull();
        team.Color("red").Should().Be(new Vector3(1f, 0f, 0f));
        team.Findings.Should().BeEmpty();
    }

    [TestMethod]
    public void ReadOfATeamColorFileWithASlotNoteFindsTheNoteAsAWarn()
    {
        var team = TeamColors.Read(Install(("addon/teamcolor.odf", "red = 1 0\n")));
        team.Findings.Should().ContainSingle().Which.Should().Be((Level.Warn, team.Notes.Single()));
    }

    [TestMethod]
    public void AnIncludeCycleOfTheTeamColorFileIsAnErrorFindingWithTheReadersText()
    {
        var team = TeamColors.Read(
            Install(
                ("addon/teamcolor.odf", "#include \"a.odf\"\nred = 1 0 0\n"),
                ("addon/a.odf", "#include \"teamcolor.odf\"\n")
            )
        );
        team.Findings.Should().Equal((Level.Error, "include cycle a.odf -> teamcolor.odf -> a.odf"));
        team.Color("red").Should().Be(new Vector3(1f, 0f, 0f));
        team.Notes.Should().BeEmpty();
    }

    [TestMethod]
    public void ATeamColorChainTooDeepIsAnErrorFindingWithTheReadersText()
    {
        var chain = Enumerable
            .Range(1, 65)
            .Select(i => ($"addon/d{i}.odf", $"#include \"d{i + 1}.odf\"\n"))
            .Prepend(("addon/teamcolor.odf", "#include \"d1.odf\"\nred = 1 0 0\n"))
            .ToArray();
        var team = TeamColors.Read(Install(chain));
        team.Findings.Should().Equal((Level.Error, "include chain deeper than 64 at 'd64.odf'"));
    }

    [TestMethod]
    public void AnIncludeOfTheTeamColorFileThatCannotBeReadIsAnErrorFindingWithTheReadersText()
    {
        var files = Install(
            ("addon/teamcolor.odf", "#include \"b.odf\"\nred = 1 0 0\n"),
            ("addon/x.zfs", Latin1(ZfsBuilder.Build(0, ZfsBuilder.M("b.odf", "blue = 0 0 1\n", 2))))
        );
        var team = TeamColors.Read(files);
        team.Findings.Should().ContainSingle();
        team.Findings[0].Level.Should().Be(Level.Error);
        team.Findings[0].Text.Should().StartWith("include 'b.odf' cannot be read (included by teamcolor.odf): ");
        team.Findings[0].Text.Should().Contain("compressed");
    }

    [TestMethod]
    public void AMissingIncludeOfTheTeamColorFileIsAWarnFindingWithTheReadersText()
    {
        var team = TeamColors.Read(Install(("addon/teamcolor.odf", "#include \"gone.odf\"\nred = 1 0 0\n")));
        team.Findings.Should().Equal((Level.Warn, "include 'gone.odf' not found (included by teamcolor.odf)"));
    }

    [TestMethod]
    public void AnUnrecognizedLineOfTheTeamColorFileIsAWarnFindingNamingTheFile()
    {
        var team = TeamColors.Read(
            Install(
                ("addon/teamcolor.odf", "#include \"a.odf\"\nred = 1 0 0\njunk\n"),
                ("addon/a.odf", "blue = 0 0 1\nmore junk\n")
            )
        );
        team.Findings.Should()
            .Equal(
                (Level.Warn, "teamcolor.odf: line 3: not a key = value line: junk"),
                (Level.Warn, "a.odf: line 2: not a key = value line: more junk")
            );
    }

    [TestMethod]
    public void AnUnrecognizedLineOfAnIncludeNamedLikeALineKeepsTheIncludeName()
    {
        var team = TeamColors.Read(
            Install(("addon/teamcolor.odf", "#include \"line 9.odf\"\n"), ("addon/line 9.odf", "junk\n"))
        );
        team.Findings.Should().Equal((Level.Warn, "line 9.odf: line 1: not a key = value line: junk"));
    }

    // The definitions kind reports teamcolor.odf's chain findings (INV-0002: once); the team-color asset keeps its own notes.
    [TestMethod]
    [DataRow("#include \"gone.odf\"\nred = 1 0\n")]
    [DataRow("junk\nred = 1 0\n")]
    [DataRow("#include \"a.odf\"\nred = 1 0\n")]
    public void TeamColorCheckReturnsNoChainFindingAndKeepsTheSlotNote(string odf)
    {
        var files = Install(("addon/teamcolor.odf", odf), ("addon/a.odf", "#include \"teamcolor.odf\"\n"));
        var kind = new TeamColorKind();
        TeamColors.Read(files).Findings.Count.Should().Be(2, "the chain finding and the slot note");
        kind.Check(files, kind.Enumerate(files).Single())
            .Should()
            .Equal("teamcolor.odf: color 'red' (key 'red') is not at least three numbers: black");
    }

    [TestMethod]
    public void AssetCheckReportsATeamColorIncludeCycleUnderTheDefinitionsAlone()
    {
        var game = temp.MakeInstall(
            ("addon/teamcolor.odf", "#include \"a.odf\"\nred = 1 0 0\n"),
            ("addon/a.odf", "#include \"teamcolor.odf\"\n")
        );
        using var log = new CapturedLog();

        AssetCheck.Run(game, [new DefinitionKind(), new TeamColorKind()]);

        var cycle = log.Lines.Where(l => l.Contains("include cycle")).ToList();
        cycle.Should().HaveCount(2, log.Text);
        cycle.Should().AllSatisfy(l => l.Should().Contain($" ERROR check: FAIL {DefinitionKind.KindName}/"));
        log.Text.Should().NotContain($"{TeamColorKind.KindName}/teamcolor.odf:");
    }

    [TestMethod]
    public void AssetCheckStillReportsACompressedTeamColorFileUnsupported()
    {
        var files = InstallWithCompressedTeamColors();
        var kind = new TeamColorKind();
        var e = FluentActions
            .Invoking(() => kind.Check(files, kind.Enumerate(files).Single()))
            .Should()
            .ThrowExactly<OpenArmada.Formats.UnsupportedFormatException>()
            .Which;
        e.Message.Should().Contain("compressed archive entry");
    }

    [TestMethod]
    public void AnimationReferenceToAMissingNodeIsReported()
    {
        var files = Install(
            ("Sprites/t.spr", Flip),
            (
                "SOD/m.sod",
                Latin1(
                    new SodBytes(1.8f)
                        .Lighting(("lit", 1f, 1))
                        .Nodes(
                            new NodeSpec
                            {
                                Name = "hull",
                                Parent = "",
                                Mesh = Triangle(),
                            }
                        )
                        .End((4, "gone", "flip", 0f))
                )
            )
        );
        new ModelKind().Check(files, "m.sod").Single().Should().Contain("'gone'");
    }

    [TestMethod]
    public void AnimationReferenceToANodeWithoutAMeshIsReported()
    {
        var files = Install(
            ("Sprites/t.spr", Flip),
            (
                "SOD/m.sod",
                Latin1(
                    new SodBytes(1.8f)
                        .Lighting(("lit", 1f, 1))
                        .Nodes(new NodeSpec { Name = "pivot", Parent = "" })
                        .End((4, "pivot", "flip", 0f))
                )
            )
        );
        new ModelKind().Check(files, "m.sod").Single().Should().Contain("'pivot'");
    }

    [TestMethod]
    public void AnimationReferenceDrivesEveryNodeOfThatName()
    {
        var files = Install(
            ("Sprites/t.spr", Flip),
            (
                "SOD/m.sod",
                Latin1(
                    new SodBytes(1.8f)
                        .Lighting(("lit", 1f, 1))
                        .Nodes(
                            new NodeSpec
                            {
                                Name = "hull",
                                Parent = "",
                                Mesh = Triangle(),
                            },
                            new NodeSpec
                            {
                                Name = "hull",
                                Parent = "",
                                Mesh = Triangle(),
                            }
                        )
                        .End((4, "hull", "flip", 0f))
                )
            )
        );
        var analysis = ModelRules.Analyze(files, (Sod)new ModelKind().Load(files, "m.sod"));
        analysis.Runs.Count.Should().Be(2);
    }

    [TestMethod]
    public void LightingModelByteZeroOfAnOldFileIsReportedWithItsRealByte()
    {
        var files = Install(
            (
                "SOD/m.sod",
                Latin1(
                    new SodBytes(1.4f)
                        .TextureMaterials()
                        .Lighting(("old", 1f, 0))
                        .Nodes(
                            new NodeSpec
                            {
                                Name = "hull",
                                Parent = "",
                                Mesh = Triangle("default", "", "old"),
                            }
                        )
                        .End()
                )
            )
        );
        var note = new ModelKind().Check(files, "m.sod").Single();
        note.Should().Contain("'old'");
        note.Should().Contain("byte 0");
    }

    [TestMethod]
    public void TeamColorsReadEveryNamedSlot()
    {
        var team = TeamColors.Load(Install(("addon/teamcolor.odf", "red = 1.0 0.0 0.0\nblue = 0 0.4 1\n")));
        team.Color("red").Should().Be(new Vector3(1f, 0f, 0f));
        team.Color("Blue").Should().Be(new Vector3(0f, 0.4f, 1f));
    }

    // A color number parses as every definition number does: one f or F suffix, no more.
    [TestMethod]
    public void ColorNumbersTakeOneFloatSuffixOfEitherCase()
    {
        var team = TeamColors.Load(Install(("addon/teamcolor.odf", "red = 1F 0f 0.5F\nblue = 1ff 0 0\n")));
        team.Color("red").Should().Be(new Vector3(1f, 0f, 0.5f));
        team.Color("blue").Should().Be(Vector3.Zero);
        team.Notes.Any(n => n.Contains("'blue'")).Should().BeTrue();
        team.Notes.Any(n => n.Contains("'red'")).Should().BeFalse();
    }

    [TestMethod]
    public void TokensAfterTheFirstThreeNumbersAreIgnored()
    {
        var team = TeamColors.Load(Install(("addon/teamcolor.odf", "red = 1 0 0 0.5\n")));
        team.Color("red").Should().Be(new Vector3(1f, 0f, 0f));
        team.Notes.Any(n => n.Contains("'red'")).Should().BeFalse();
    }

    [TestMethod]
    public void SlotTakesTheFirstKeyThatStartsWithItsName()
    {
        var team = TeamColors.Load(
            Install(("addon/teamcolor.odf", "redish = 1 0 0\nred = 0 1 0\nBLUEgreen = 0 0 1\n"))
        );
        team.Color("red").Should().Be(new Vector3(1f, 0f, 0f));
        team.Color("blue").Should().Be(new Vector3(0f, 0f, 1f));
    }

    [TestMethod]
    public void SlotIgnoresAShorterKeyAndAKeyThatOnlyEndsInItsName()
    {
        var team = TeamColors.Load(Install(("addon/teamcolor.odf", "re = 1 0 0\nbrickred = 0 1 0\n")));
        team.Color("red").Should().Be(Vector3.Zero);
        team.Color("brickred").Should().Be(new Vector3(0f, 1f, 0f));
    }

    [TestMethod]
    public void StockShapedFileGivesNoNoteAndBlackForItsThreeMissingSlots()
    {
        // The stock file's shape, built from the slot names (INV-0001): every slot but these three, plus `entity`.
        string[] missing = { "alien", "burntsienna", "cerulean" };
        var given = TeamColors.SlotNames.Where(n => !missing.Contains(n)).ToList();
        var odf =
            string.Concat(given.Select((n, i) => System.FormattableString.Invariant($"{n} = {i / 100f:0.00} 0.5 1\n")))
            + "entity = 0.8 0.8 0.8\n";
        var team = TeamColors.Load(Install(("addon/teamcolor.odf", odf)));
        team.Notes.Count.Should().Be(0);
        foreach (var n in missing)
        {
            team.Color(n).Should().Be(Vector3.Zero);
        }

        for (var i = 0; i < given.Count; i++)
        {
            team.Color(given[i]).Should().Be(new Vector3(i / 100f, 0.5f, 1f), given[i]);
        }
    }

    [TestMethod]
    public void MalformedFirstMatchIsBlackAndNotedWithItsKey()
    {
        var team = TeamColors.Load(Install(("addon/teamcolor.odf", "redish = 1 0\nred = 0 1 0\n")));
        team.Color("red").Should().Be(Vector3.Zero);
        var note = team.Notes.Single();
        note.Should().Contain("'red'");
        note.Should().Contain("'redish'");
    }

    [TestMethod]
    public void TeamColorOfAnUnknownSlotFailsNamingTheSlot()
    {
        var team = TeamColors.Load(Install(("addon/teamcolor.odf", "red = 1 0 0\n")));
        var e = FluentActions.Invoking(() => team.Color("plaid")).Should().ThrowExactly<KeyNotFoundException>().Which;
        e.Message.Should().Contain("team-color slot 'plaid'");
    }

    [TestMethod]
    public void TeamColorsListTheGamesSlotsInTableOrder()
    {
        TeamColors.SlotNames.Count.Should().Be(27);
        TeamColors.SlotNames[0].Should().Be("empty");
        TeamColors.SlotNames[26].Should().Be("cerulean");
    }

    [TestMethod]
    public void SlotWithoutALineIsBlackAndNotNoted()
    {
        var team = TeamColors.Load(Install(("addon/teamcolor.odf", "red = 1 0 0\n")));
        team.Color("green").Should().Be(Vector3.Zero);
        team.Notes.Count.Should().Be(0);
    }

    [TestMethod]
    public void AssetCheckDoesNotReportASlotWithoutALine()
    {
        var files = Install(("addon/teamcolor.odf", "red = 1 0 0\n"));
        var kind = new TeamColorKind();
        kind.Check(files, kind.Enumerate(files).Single()).Count.Should().Be(0);
    }

    [TestMethod]
    public void MissingTeamColorFileIsNotedAndEverySlotIsBlack()
    {
        var team = TeamColors.Load(Install());
        foreach (var n in TeamColors.SlotNames)
        {
            team.Color(n).Should().Be(Vector3.Zero);
        }

        team.Notes.Single().Should().Contain("teamcolor.odf");
    }

    [TestMethod]
    public void SlotLineWithoutThreeNumbersIsNoted()
    {
        var team = TeamColors.Load(Install(("addon/teamcolor.odf", "red = 1 0\n")));
        team.Color("red").Should().Be(Vector3.Zero);
        team.Notes.Any(n => n.Contains("'red'")).Should().BeTrue();
    }
}
