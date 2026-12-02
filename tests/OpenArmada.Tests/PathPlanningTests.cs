using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Formats;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

// The path-planning tunables and the planner's construction from an install and a plan, built in code (INV-0001).
// Every report is one per cause naming the keys (INV-0002); an unreadable header is logged once by the combat plan (INV-0005).
[TestClass]
public class PathPlanningTests
{
    const string Missing = "path planning key missing, no number, or declared as another type, the game's default used";
    const string Unusable = "path planning key has a value the planner cannot use, the game's default used";

    // every path-planning key, so a test sees no missing-key report
    const string CompleteHeader =
        "float HIGHEST_QUADTREE_GRID_RESOLUTION = 50.0;\r\nint USE_PATH_PLANNING = 1;\r\nint IMPASSABLE_TERRAIN = -1;\r\n"
        + "int DEFAULT_TERRAIN_VALUE = 100;\r\nint PERFORM_RUBBER_BANDING = 1;\r\nfloat NEBULAE_PATHING_SAFETY_COEFFICIENT = 1.8;\r\n"
        + "float ASTEROID_BELT_PATHING_COST = 201.0;\r\nfloat ASTEROID_BELT_PATHING_DISTANCE = 150.0;\r\n"
        + "float BLACKHOLE_PATHING_COST = 1000.0;\r\nfloat BLACKHOLE_PATHING_SAFETY_COEFFICIENT = 1.5;\r\n"
        + "float MAP_EDGE_EPSILON = 0.1;\r\nfloat MAP_EDGE_BUFFER = 100.0;\r\n";

    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    static GameConstants Constants(params string[] lines) =>
        GameConstants.Read("RTS_CFG.h", Encoding.ASCII.GetBytes(string.Join("\r\n", lines) + "\r\n"));

    static (PathPlanConfig Config, Gaps Gaps) Read(params string[] lines)
    {
        var gaps = new Gaps();

        return (PathPlanConfig.Read(Constants(lines), 100, gaps), gaps);
    }

    static string[] NamesOf(Gaps gaps, string cause) =>
        gaps.Entries.Where(e => e.Cause == cause).SelectMany(e => e.Names).ToArray();

    [TestMethod]
    public void EachMissingCauseCaseTakesTheDefaultAndIsReportedOnceNamingItsKey()
    {
        var (config, gaps) = Read(
            // MAP_EDGE_BUFFER is absent
            "float MAP_EDGE_EPSILON = abc;", // no number
            "int DEFAULT_TERRAIN_VALUE = 33;",
            "int ASTEROID_BELT_PATHING_COST = 7;", // declared int, read as a float
            "#define BLACKHOLE_PATHING_COST 9", // declared with #define
            "int IMPASSABLE_TERRAIN = 2.5;" // an int with a fractional literal
        );

        Assert.AreEqual(100f, config.MapEdgeBuffer);
        Assert.AreEqual(0.1f, config.MapEdgeEpsilon);
        Assert.AreEqual(1000f, config.AsteroidBeltCost);
        Assert.AreEqual(1000f, config.BlackholeCost);
        Assert.AreEqual(-1, config.ImpassableTerrain);
        Assert.AreEqual(33, config.DefaultTerrainValue, "a well-declared key is read");
        Assert.AreEqual(0, NamesOf(gaps, Unusable).Length);
        CollectionAssert.IsSubsetOf(
            new[]
            {
                "MAP_EDGE_BUFFER",
                "MAP_EDGE_EPSILON",
                "ASTEROID_BELT_PATHING_COST",
                "BLACKHOLE_PATHING_COST",
                "IMPASSABLE_TERRAIN",
            },
            NamesOf(gaps, Missing)
        );
        Assert.AreEqual(1, gaps.Entries.Count(e => e.Cause == Missing), "one report for the cause");
    }

    [TestMethod]
    public void EachUnusableCauseCaseTakesTheDefaultAndIsReportedOnceNamingItsKey()
    {
        var (config, gaps) = Read(
            "int USE_PATH_PLANNING = 3000000000;", // beyond the int range
            "float MAP_EDGE_BUFFER = 1e39;", // not finite as a float
            "float HIGHEST_QUADTREE_GRID_RESOLUTION = 0.0;" // not above 0
        );

        Assert.IsTrue(config.UsePathPlanning, "the default of USE_PATH_PLANNING");
        Assert.AreEqual(100f, config.MapEdgeBuffer);
        Assert.AreEqual(100f, config.QuadtreeResolution);
        Assert.AreEqual(1, gaps.Entries.Count(e => e.Cause == Unusable), "one report for the cause");
        CollectionAssert.AreEquivalent(
            new[] { "USE_PATH_PLANNING", "MAP_EDGE_BUFFER", "HIGHEST_QUADTREE_GRID_RESOLUTION" },
            NamesOf(gaps, Unusable)
        );
    }

    // A map with no objects over the default bounds, and an install holding the given loose files.
    (GameFileSystem Install, SandboxPlan Plan) Fixture(params (string Path, string Content)[] loose)
    {
        var install = new GameFileSystem(temp.MakeInstall(loose));
        var asset = new MapAsset
        {
            Name = "bzn/t.bzn",
            Map = Bzn.Read(new BznBuilder { Background = "" }.Build()),
            Starts = Array.Empty<MapStart>(),
            Overview = null,
            ScriptedPaths = Array.Empty<MapPath>(),
        };

        return (install, SandboxPlan.Build(asset, SandboxPlan.Definitions(install, asset), _ => true));
    }

    // An archive whose one member is stored compressed, so reading that member throws.
    static string Unreadable(string member, string content) =>
        Encoding.Latin1.GetString(ZfsBuilder.Build(0, ZfsBuilder.M(member, content, 2)));

    [TestMethod]
    public void AnUnreadableHeaderBuildsAPlannerOnDefaultsAndWritesNothingToTheLogBeyondTheCombatPlansError()
    {
        var (install, plan) = Fixture(("addon/c.zfs", Unreadable("RTS_CFG.h", "int USE_PATH_PLANNING = 1;\r\n")));
        var gapCalls = 0;

        using (var alone = new CapturedLog())
        {
            var planner = PathPlanning.Create(install, plan, 40, [], _ => gapCalls++);

            Assert.IsNotNull(planner);
            // the planner's observable tunables (the map-edge buffer and epsilon) are the game's defaults: the same
            // clamps as a planner built straight over PathPlanConfig.Game
            var reference = PathPlanner.Create(plan.Bounds, PathPlanConfig.Game with { FormationSpacing = 40 }, [])!;
            foreach (
                var goal in new[] { new Vector2(-1e6f, 1e6f), new Vector2(1e6f, -1e6f), new Vector2(-1e6f, -1e6f) }
            )
            {
                Assert.AreEqual(reference.ClampToMapEdge(goal), planner.ClampToMapEdge(goal));
            }

            Assert.AreEqual(0, gapCalls);
            Assert.AreEqual(0, alone.Lines.Count, alone.Text);
        }

        using var both = new CapturedLog();
        PathPlanning.Create(install, plan, 40, [], _ => gapCalls++);
        CombatPlan.Build(install, plan, [], MovePlan.Build(plan, [], install));

        Assert.AreEqual(0, gapCalls);
        var named = both.Lines.Where(l => l.Contains("RTS_CFG.h")).ToArray();
        Assert.AreEqual(1, named.Length, both.Text);
        StringAssert.Contains(named[0], " ERROR ");
    }

    [TestMethod]
    public void AGridTooFineForTheBoundsReturnsNoPlannerAndOneWarnAndOneGapNamingTheKey()
    {
        var (install, plan) = Fixture(("RTS_CFG.h", CompleteHeader.Replace("= 50.0;", "= 1.0;")));
        var gaps = new List<string>();
        using var log = new CapturedLog();

        var planner = PathPlanning.Create(install, plan, 40, [], gaps.Add);

        Assert.IsNull(planner);
        Assert.AreEqual(1, gaps.Count, string.Join("\n", gaps));
        StringAssert.Contains(gaps[0], "HIGHEST_QUADTREE_GRID_RESOLUTION");
        Assert.AreEqual(
            1,
            log.Lines.Count(l => l.Contains(" WARN ") && l.Contains("HIGHEST_QUADTREE_GRID_RESOLUTION")),
            log.Text
        );
    }
}
