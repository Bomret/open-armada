using System.IO;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;

namespace OpenArmada.Tests;

// Reading a layout's JSONC text into the map asset the sandbox plans; fixtures are text built in code (INV-0001).
[TestClass]
public class LayoutTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    const string Minimal = """
        {
          "bounds": { "minX": 0, "maxX": 1000, "minZ": -500, "maxZ": 500 },
          "objects": [
            { "class": "fbattle", "team": 1, "position": [10, 20, 30] },
            { "class": "kbattle", "team": 2, "position": [-10, 0, 5.5] }
          ]
        }
        """;

    [TestMethod]
    public void ALayoutReadsIntoAMapAssetWithItsObjectsAndBounds()
    {
        var read = Layout.Read("layouts/duel.jsonc", Minimal);
        read.Problem.Should().BeNull();
        var map = read.Asset!.Map;
        map.Objects.Count.Should().Be(2);
        map.Objects[0].Class.Should().Be("fbattle");
        map.Objects[0].Team.Should().Be(1);
        map.Objects[0].Position.Should().Be(new Vector3(10, 20, 30));
        map.Objects[1].Class.Should().Be("kbattle");
        map.Objects[1].Team.Should().Be(2);
        map.Objects[1].Position.Should().Be(new Vector3(-10, 0, 5.5f));
        map.Bounds.MinX.Should().Be(0);
        map.Bounds.MaxX.Should().Be(1000);
        map.Bounds.MinZ.Should().Be(-500);
        map.Bounds.MaxZ.Should().Be(500);
    }

    [TestMethod]
    public void CommentsAndTrailingCommasAreAccepted()
    {
        var read = Layout.Read(
            "a.jsonc",
            """
            // two ships
            {
              /* the playable area */
              "bounds": { "minX": 0, "maxX": 10, "minZ": 0, "maxZ": 10, },
              "objects": [ { "class": "fbattle", "team": 1, "position": [1, 2, 3], }, ],
            }
            """
        );
        read.Problem.Should().BeNull();
        read.Asset!.Map.Objects.Count.Should().Be(1);
    }

    [TestMethod]
    [DataRow("", "line 1")]
    [DataRow("{\n  \"bounds\": {\n    \"minX\": 0,,\n", "line 3")]
    [DataRow("[]", "the root: must be an object")]
    [DataRow("""{ "objects": [] }""", "the root: missing required key 'bounds'")]
    [DataRow(
        """{ "bounds": { "minX": 0, "maxX": 1, "minZ": 0, "maxZ": 1 } }""",
        "the root: missing required key 'objects'"
    )]
    [DataRow(
        """{ "bounds": { "minX": 0, "maxX": 1, "minZ": 0, "maxZ": 1 }, "objects": [], "extra": 1 }""",
        "extra: unknown key"
    )]
    [DataRow(
        """{ "bounds": { "minX": 0, "maxX": 1, "minZ": 0 }, "objects": [] }""",
        "bounds: missing required key 'maxZ'"
    )]
    [DataRow(
        """{ "bounds": { "minX": 0, "maxX": 1, "minZ": 0, "maxZ": null }, "objects": [] }""",
        "bounds.maxZ: must be a number, not null"
    )]
    [DataRow(
        """{ "bounds": { "minX": 0, "maxX": "1", "minZ": 0, "maxZ": 1 }, "objects": [] }""",
        "bounds.maxX: must be a number"
    )]
    [DataRow(
        """{ "bounds": { "minX": 1, "maxX": 1, "minZ": 0, "maxZ": 1 }, "objects": [] }""",
        "bounds.minX: 1 is not below maxX 1"
    )]
    [DataRow(
        """{ "bounds": { "minX": 0, "maxX": 1e999, "minZ": 0, "maxZ": 1 }, "objects": [] }""",
        "bounds.maxX: 1e999 is not a finite number"
    )]
    [DataRow(
        """{ "bounds": { "minX": 0, "maxX": 1, "minZ": 0, "maxZ": 1 }, "objects": {} }""",
        "objects: must be an array"
    )]
    [DataRow(
        """{ "bounds": { "minX": 0, "maxX": 1, "minZ": 0, "maxZ": 1 }, "objects": [ 1 ] }""",
        "objects[0]: must be an object"
    )]
    public void ALayoutThatCannotBeReadIsOneProblemNamingTheFileAndTheLineOrPath(string text, string where)
    {
        var read = Layout.Read("layouts/bad.jsonc", text);
        read.Asset.Should().BeNull();
        read.Problem.Should().StartWith("layout 'layouts/bad.jsonc': ");
        read.Problem.Should().Contain(where);
    }

    [TestMethod]
    [DataRow("""{ "team": 1, "position": [0, 0, 0] }""", "objects[1]: missing required key 'class'")]
    [DataRow("""{ "class": "", "team": 1, "position": [0, 0, 0] }""", "objects[1].class: must not be empty")]
    [DataRow("""{ "class": null, "team": 1, "position": [0, 0, 0] }""", "objects[1].class: must be a string, not null")]
    [DataRow("""{ "class": "x", "position": [0, 0, 0] }""", "objects[1]: missing required key 'team'")]
    [DataRow("""{ "class": "x", "team": 9, "position": [0, 0, 0] }""", "objects[1].team: team 9 is outside 0..8")]
    [DataRow("""{ "class": "x", "team": -1, "position": [0, 0, 0] }""", "objects[1].team: team -1 is outside 0..8")]
    [DataRow("""{ "class": "x", "team": 1.5, "position": [0, 0, 0] }""", "objects[1].team: must be a whole number")]
    [DataRow("""{ "class": "x", "team": 1 }""", "objects[1]: missing required key 'position'")]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0] }""",
        "objects[1].position: must be an array of 3 numbers"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": { "x": 0 } }""",
        "objects[1].position: must be an array of 3 numbers"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, null, 0] }""",
        "objects[1].position[1]: must be a number, not null"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, -1e999] }""",
        "objects[1].position[2]: -1e999 is not a finite number"
    )]
    [DataRow("""{ "class": "x", "team": 1, "position": [0, 0, 0], "hp": 5 }""", "objects[1].hp: unknown key")]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "crew": 1.5 }""",
        "objects[1].crew: 1.5 is outside 0..1"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "shields": -0.1 }""",
        "objects[1].shields: -0.1 is outside 0..1"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "crew": 1e999 }""",
        "objects[1].crew: 1e999 is not a finite number"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "crew": "half" }""",
        "objects[1].crew: must be a number"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "destroyedSystems": "Engines" }""",
        "objects[1].destroyedSystems: must be an array of system names"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "destroyedSystems": ["Sensors", "engines"] }""",
        "objects[1].destroyedSystems[1]: 'engines' is no ship system; systems: Engines, LifeSupport, Weapons, ShieldGenerator, Sensors"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "destroyedSystems": [1] }""",
        "objects[1].destroyedSystems[0]: must be a string"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "destroyedSystems": ["Weapons", "Weapons"] }""",
        "objects[1].destroyedSystems[1]: 'Weapons' is given twice"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "velocity": [1, 2] }""",
        "objects[1].velocity: must be an array of 3 numbers [x, y, z], not an array of 2"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "velocity": [1, "2", 3] }""",
        "objects[1].velocity[1]: must be a number"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "velocity": [1, 2, 1e999] }""",
        "objects[1].velocity[2]: 1e999 is not a finite number"
    )]
    public void ABadObjectIsAProblemNamingItsJsonPath(string obj, string where)
    {
        var text =
            """{ "bounds": { "minX": 0, "maxX": 1, "minZ": 0, "maxZ": 1 }, "objects": [ { "class": "a", "team": 0, "position": [0, 0, 0] }, """
            + obj
            + " ] }";
        var read = Layout.Read("l.jsonc", text);
        read.Asset.Should().BeNull();
        read.Problem![..("layout 'l.jsonc': " + where).Length].Should().Be("layout 'l.jsonc': " + where);
    }

    [TestMethod]
    public void TheMapCarriesNineTeamRecordsOfTheTeamsOwnSlot()
    {
        var teams = Layout.Read("a.jsonc", Minimal).Asset!.Map.Teams;
        teams.Count.Should().Be(9);
        teams.All(t => t.Color == 0).Should().BeTrue();
    }

    [TestMethod]
    public void ReadingTheSameLayoutTwiceGivesEqualSeedInputs()
    {
        var a = Layout.Read("layouts/duel.jsonc", Minimal).Asset!.Map;
        var b = Layout.Read("other/folder/duel.jsonc", Minimal).Asset!.Map;
        a.Description.Should().Be("duel.jsonc");
        b.Description.Should().Be(a.Description);
        b.Objects.Select(o => (o.Handle, o.Id))
            .ToList()
            .Should()
            .Equal(a.Objects.Select(o => (o.Handle, o.Id)).ToList());
    }

    [TestMethod]
    public void TwoObjectsWithIdenticalFieldsAreTwoObjectsWithTheirOwnHandleAndId()
    {
        var text = """
            { "bounds": { "minX": 0, "maxX": 1, "minZ": 0, "maxZ": 1 }, "objects": [
              { "class": "fbattle", "team": 1, "position": [0, 0, 0] },
              { "class": "fbattle", "team": 1, "position": [0, 0, 0] } ] }
            """;
        var objects = Layout.Read("a.jsonc", text).Asset!.Map.Objects;
        objects.Count.Should().Be(2);
        objects[1].Handle.Should().NotBe(objects[0].Handle);
        objects[1].Id.Should().NotBe(objects[0].Id);
    }

    [TestMethod]
    public void AMissingFileIsAProblemNamingIt()
    {
        var path = Path.Combine(temp.MakeDir(), "none.jsonc");
        var read = Layout.Load(path);
        read.Asset.Should().BeNull();
        read.Problem.Should().StartWith($"layout '{path}': cannot be read: ");
    }

    [TestMethod]
    public void ADirectoryIsAProblemNamingIt()
    {
        var dir = temp.MakeDir();
        var read = Layout.Load(dir);
        read.Asset.Should().BeNull();
        read.Problem.Should().StartWith($"layout '{dir}': cannot be read: ");
    }

    [TestMethod]
    public void AFileIsReadAndNamedByItsPath()
    {
        var path = Path.Combine(temp.MakeDir(), "duel.jsonc");
        File.WriteAllText(path, Minimal);
        var read = Layout.Load(path);
        read.Problem.Should().BeNull();
        read.Asset!.Name.Should().Be(path);
        read.Asset.Map.Description.Should().Be("duel.jsonc");
    }

    [TestMethod]
    public void ARelativeLayoutPathResolvesAgainstTheStartDirectory()
    {
        var start = Path.Combine(temp.MakeDir(), "play");
        Layout
            .Resolve(Path.Combine("..", "layouts", "a.jsonc"), start)
            .Should()
            .Be(Path.Combine(Path.GetDirectoryName(start)!, "layouts", "a.jsonc"));
    }

    [TestMethod]
    [DataRow(null, "/srv/project")]
    [DataRow("play", "/srv/project")]
    public void TheStartDirectoryIsAnAbsolutePwdElseTheCurrentDirectory(string? pwd, string start)
    {
        Layout.Start(pwd, "/srv/project").Should().Be(start);
    }

    [TestMethod]
    public void AnAbsolutePwdIsTheStartDirectory()
    {
        var pwd = Path.GetFullPath("/home/me/play");
        Layout.Start(pwd, "/srv/project").Should().Be(pwd);
    }

    [TestMethod]
    public void AnAbsoluteLayoutPathStaysUnchanged()
    {
        var path = Path.Combine(temp.MakeDir(), "a.jsonc");
        Layout.Resolve(path, Path.Combine(temp.MakeDir(), "play")).Should().Be(path);
    }

    [TestMethod]
    public void TheCheckedInExampleReadsAsTwoHostileShipsAndGodotSkipsItsFolder()
    {
        var dir = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "OpenArmada.csproj")))
            dir = dir.Parent;
        dir.Should().NotBeNull("OpenArmada.csproj not found above the test binaries");
        var layouts = Path.Combine(dir.FullName, "layouts");
        File.Exists(Path.Combine(layouts, ".gdignore")).Should().BeTrue();
        var read = Layout.Load(Path.Combine(layouts, "two-ships.jsonc"));
        read.Problem.Should().BeNull();
        var objects = read.Asset!.Map.Objects;
        objects.Count.Should().Be(2);
        OpenArmada.Sandbox.CombatRules.Hostile(objects[0].Team, objects[1].Team).Should().BeTrue();
    }

    static string WithObject(string obj, string top = "") =>
        """{ "bounds": { "minX": 0, "maxX": 1, "minZ": 0, "maxZ": 1 }, """ + top + """ "objects": [ """ + obj + " ] }";

    [TestMethod]
    public void LeftOutOptionalFieldsTakeTheirDocumentedValues()
    {
        var map = Layout
            .Read("a.jsonc", WithObject("""{ "class": "fbattle", "team": 1, "position": [0, 0, 0] }"""))
            .Asset!.Map;
        var o = map.Objects.Single();
        ((o.Right, o.Up, o.Front)).Should().Be((Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ));
        o.Label.Should().Be("fbattle");
        map.BackgroundArt.Should().Be("");
        map.Teams.All(t => t.Color == 0).Should().BeTrue();
        map.Ambient.Should().Be(new Vector3(0.35f, 0.35f, 0.4f));
    }

    [TestMethod]
    public void GivenOptionalFieldsReachTheMap()
    {
        var map = Layout
            .Read(
                "a.jsonc",
                WithObject(
                    """{ "class": "fbattle", "team": 1, "position": [0, 0, 0], "label": "flagship", "right": [0, 0, -1], "up": [0, 1, 0], "front": [1, 0, 0] }""",
                    """ "background": "bspace1.sod", "teamColors": { "1": 4, "2": 6 }, "ambient": [0.1, 0.2, 0.3], """
                )
            )
            .Asset!.Map;
        var o = map.Objects.Single();
        o.Label.Should().Be("flagship");
        ((o.Right, o.Up, o.Front)).Should().Be((new Vector3(0, 0, -1), Vector3.UnitY, Vector3.UnitX));
        map.BackgroundArt.Should().Be("bspace1.sod");
        map.Teams[1].Color.Should().Be(4);
        map.Teams[2].Color.Should().Be(6);
        map.Teams[3].Color.Should().Be(0);
        map.Ambient.Should().Be(new Vector3(0.1f, 0.2f, 0.3f));
    }

    [TestMethod]
    [DataRow("""{ "class": "x", "team": 1, "position": [0, 0, 0], "velocity": [1, -2, 3.5] }""", null, null)]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "velocity": [1, -2, 3.5], "crew": 0.5, "shields": 0.25, "destroyedSystems": ["Engines"] }""",
        0.5,
        0.25
    )]
    public void AVelocityAloneOrWithTheOtherStartingStateReachesTheMapInTheLayoutsFrame(
        string obj,
        double? crew,
        double? shields
    )
    {
        var start = Layout.Read("a.jsonc", WithObject(obj)).Asset!.Map.Objects.Single().Start!;
        start.Velocity.Should().Be(new Vector3(1, -2, 3.5f));
        start.Crew.Should().Be(crew);
        start.Shields.Should().Be(shields);
    }

    [TestMethod]
    public void AnObjectWithoutAVelocityHasNone()
    {
        var o = Layout
            .Read("a.jsonc", WithObject("""{ "class": "x", "team": 1, "position": [0, 0, 0], "crew": 1 }"""))
            .Asset!.Map.Objects.Single();
        o.Start!.Velocity.Should().BeNull();
    }

    [TestMethod]
    public void ZeroAxesReachTheMapUnchanged()
    {
        var o = Layout
            .Read(
                "a.jsonc",
                WithObject(
                    """{ "class": "x", "team": 1, "position": [0, 0, 0], "right": [0, 0, 0], "up": [0, 0, 0], "front": [0, 0, 0] }"""
                )
            )
            .Asset!.Map.Objects.Single();
        o.Right.Should().Be(Vector3.Zero);
    }

    [TestMethod]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "right": [1, 0, 0] }""",
        "objects[0]: gives right but not up, front; give all three axes or none"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "up": [0, 1, 0], "front": [0, 0, 1] }""",
        "objects[0]: gives up, front but not right; give all three axes or none"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "right": [1, 0, 0], "up": [0, 1, 0], "front": [0, 0, null] }""",
        "objects[0].front[2]: must be a number, not null"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "right": [1, 0, 0], "up": [0, 1e999, 0], "front": [0, 0, 1] }""",
        "objects[0].up[1]: 1e999 is not a finite number"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "label": 5 }""",
        "objects[0].label: must be a string, not 5"
    )]
    [DataRow(
        """{ "class": "x", "team": 1, "position": [0, 0, 0], "label": null }""",
        "objects[0].label: must be a string, not null"
    )]
    [DataRow("""{ "class": "x", "team": 1, "team": 2, "position": [0, 0, 0] }""", "objects[0].team: duplicate key")]
    public void ABadOptionalObjectFieldIsAProblemNamingItsJsonPath(string obj, string where)
    {
        Layout.Read("l.jsonc", WithObject(obj)).Problem.Should().Be("layout 'l.jsonc': " + where);
    }

    [TestMethod]
    [DataRow(""" "background": 1, """, "background: must be a string, not 1")]
    [DataRow(""" "background": null, """, "background: must be a string, not null")]
    [DataRow(""" "ambient": [1, 1], """, "ambient: must be an array of 3 numbers [x, y, z], not an array of 2")]
    [DataRow(""" "ambient": [1, 1, -1e999], """, "ambient[2]: -1e999 is not a finite number")]
    [DataRow(""" "teamColors": [1, 2], """, "teamColors: must be an object, not an array of 2")]
    [DataRow(""" "teamColors": { "9": 1 }, """, "teamColors.9: unknown key; keys here: 0, 1, 2, 3, 4, 5, 6, 7, 8")]
    [DataRow(""" "teamColors": { "1": "red" }, """, "teamColors.1: must be a whole number, not \"red\"")]
    [DataRow(""" "teamColors": { "1": 1.5 }, """, "teamColors.1: must be a whole number, not 1.5")]
    [DataRow(""" "ambient": [1, 1, 1], "ambient": [0, 0, 0], """, "ambient: duplicate key")]
    public void ABadOptionalLayoutFieldIsAProblemNamingItsJsonPath(string top, string where)
    {
        var text = WithObject("""{ "class": "x", "team": 1, "position": [0, 0, 0] }""", top);
        Layout.Read("l.jsonc", text).Problem.Should().Be("layout 'l.jsonc': " + where);
    }

    [TestMethod]
    public void AStartingStateReachesTheMapObject()
    {
        var read = Layout.Read(
            "l.jsonc",
            """
            { "bounds": { "minX": 0, "maxX": 1, "minZ": 0, "maxZ": 1 }, "objects": [
              { "class": "a", "team": 1, "position": [0, 0, 0], "crew": 0.3, "shields": 0.5, "destroyedSystems": ["Engines", "Sensors"] },
              { "class": "b", "team": 1, "position": [0, 0, 0], "crew": 0 },
              { "class": "c", "team": 1, "position": [0, 0, 0] }
            ] }
            """
        );
        read.Problem.Should().BeNull();
        var objects = read.Asset!.Map.Objects;
        objects[0].Start!.Crew!.Value.Should().BeApproximately(0.3, 1e-9);
        objects[0].Start!.Shields!.Value.Should().BeApproximately(0.5, 1e-9);
        objects[0].Start!.DestroyedSystems.ToArray().Should().Equal(new[] { "Engines", "Sensors" });
        objects[1].Start!.Crew.Should().Be(0);
        objects[1].Start!.Shields.Should().BeNull();
        objects[1].Start!.DestroyedSystems.Count.Should().Be(0);
        objects[2].Start.Should().BeNull();
    }
}
