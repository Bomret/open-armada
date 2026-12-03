using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The unit history agrees with the state dump (ADR 0013): one sandbox fight in code (INV-0001) runs every rule that
// records a change, and at each dump step the value of every recorded field but the motion (position, velocity, and
// orientation), rebuilt from a unit's history, equals the value the dump writes. No change shows the same old and new
// value. The fight is a few scenes far apart in z, so no scene's units reach another's.
[TestClass]
public class UnitHistoryRebuildTests
{
    sealed record Spec(
        string Label,
        int Team,
        float X,
        float Z,
        CombatProfile Profile,
        bool Mobile = false,
        bool Flies = false,
        StartingState? Start = null,
        float ModelRadius = 0
    );

    // The model's damage group: the crew chain and the system nodes, so the dump's damage field shows nodes.
    internal static readonly Sod DamageModel = new()
    {
        Version = 1.8f,
        Nodes =
        [
            new Sod.Node { Name = "root" },
            new Sod.Node { Name = "damage", Parent = "root" },
            new Sod.Node { Name = "crew", Parent = "damage" },
            new Sod.Node { Name = "crew1", Parent = "crew" },
            new Sod.Node { Name = "engines", Parent = "damage" },
            new Sod.Node { Name = "life", Parent = "damage" },
            new Sod.Node { Name = "sensors", Parent = "damage" },
            new Sod.Node { Name = "target", Parent = "damage" },
            new Sod.Node { Name = "shields", Parent = "damage" },
        ],
    };

    static readonly RaceValues Strong = Race with { BoardingStrength = 2 };

    static SystemProfile[] AllSystems(float repairTime = 10) =>
        [
            Sys("Engines", repairTime: repairTime),
            Sys("LifeSupport", repairTime: repairTime),
            Sys("Weapons", repairTime: repairTime),
            Sys("ShieldGenerator", repairTime: repairTime),
            Sys("Sensors", repairTime: repairTime),
        ];

    static SpecialWeaponProfile HoldingBeam() =>
        new()
        {
            Slot = 4,
            Range = 300,
            EnergyCost = 50,
            TargetRange = 300,
            LifeSpan = 30,
            BoardingSize = 20,
            BoardingInterval = 1,
            BoardingDelay = 1,
        };

    static SpecialWeaponProfile Assimilator() =>
        new()
        {
            Kind = SpecialWeaponKind.AutoAssimilator,
            Name = "Auto Assimilator",
            Slot = 3,
            Range = 400,
            EnergyCost = 10,
            CrewRate = 5,
            TargetRange = 0,
            LifeSpan = 0,
            BoardingSize = 0,
            BoardingInterval = 0,
            BoardingDelay = 0,
        };

    static WeaponProfile Gun() => Weapon(Beam(damage: 40, life: 0.1f), delay: 1, range: 300);

    // The scenes, one per group of rules. Scene z: 0 a fight to the removal of its target, 2000 a transport that captures,
    // 4000 a Holding Beam, 6000 an Auto-Assimilator, 8000 regain, repair, and life-support loss, 10000 a black hole
    // (a ship pulled, a station inside its horizon swallowed), 12000 an obstacle and the end of move orders, 14000 two
    // ships that collide.
    static Spec[] Specs() =>
        [
            new("hunter", 1, 0, 0, Profile([Gun()], systems: AllSystems()), Mobile: true, Flies: true),
            new(
                "prey",
                2,
                200,
                0,
                Profile(maxHealth: 60, hull: 50, shieldRate: 5, systems: AllSystems(), crew: 100),
                Mobile: true
            ),
            new("boarder", 1, 0, 2000, Profile(maxHealth: 0, race: Strong, raceName: "fed")),
            new("victim", 2, 100, 2000, Profile([Weapon(range: 10)], maxHealth: 0, crew: 40, raceName: "klingon")),
            new(
                "cube",
                1,
                0,
                4000,
                Profile(maxSpecialEnergy: 1000, crew: 100, maximumCrew: 100) with
                {
                    SpecialWeapons = [HoldingBeam()],
                }
            ),
            new(
                "held",
                2,
                100,
                4000,
                Profile(maxHealth: 100, crew: 50, maximumCrew: 100, systems: AllSystems()),
                Mobile: true,
                Flies: true
            ),
            new(
                "borg",
                1,
                0,
                6000,
                Profile(crew: 50, maximumCrew: 100, maxSpecialEnergy: 1000, raceName: "borg") with
                {
                    SpecialWeapons = [Assimilator()],
                }
            ),
            new("mark", 2, 100, 6000, Profile(crew: 12, maximumCrew: 100, raceName: "klingon")),
            new(
                "regen",
                1,
                0,
                8000,
                Profile(
                    maxHealth: 100,
                    shieldRate: 20,
                    maxSpecialEnergy: 50,
                    specialEnergyRate: 5,
                    systems: [Sys("Engines", repairTime: 0.5f), Sys("ShieldGenerator", repairTime: 0.5f)]
                ),
                Mobile: true,
                Start: new StartingState { Shields = 0.5, DestroyedSystems = ["Engines", "ShieldGenerator"] }
            ),
            new(
                "leaky",
                1,
                100,
                8000,
                Profile(crew: 1.05f, systems: [Sys("LifeSupport", repairTime: 0)], lifeSupportLoss: 0),
                Start: new StartingState { DestroyedSystems = ["LifeSupport"] }
            ),
            new(
                "wreck",
                1,
                0,
                10050,
                Profile(systems: [Sys("Engines")]),
                Mobile: true,
                Flies: true,
                Start: new StartingState { Crew = 0 },
                ModelRadius: 10
            ),
            new("mote", 1, 0, 10003, Profile()),
            new("diver", 1, 0, 12100, Profile(systems: [Sys("Engines")]), Mobile: true, Flies: true, ModelRadius: 10),
            new("runner", 1, 500, 12000, Profile(systems: [Sys("Engines")]), Mobile: true, Flies: true),
            new(
                "drifter",
                1,
                800,
                12000,
                Profile(systems: [Sys("Engines")]),
                Mobile: true,
                Start: new StartingState { DestroyedSystems = ["Engines"] }
            ),
            new("rammer", 1, 0, 14000, Profile(systems: [Sys("Engines")]), Mobile: true, Flies: true, ModelRadius: 10),
            new("rammed", 1, 0, 14012, Profile(systems: [Sys("Engines")]), Mobile: true, Flies: true, ModelRadius: 10),
            new("wing1", 1, 0, 16000, Profile(systems: [Sys("Engines")]), Mobile: true, Flies: true),
            new("wing2", 1, 60, 16000, Profile(systems: [Sys("Engines")]), Mobile: true, Flies: true),
        ];

    sealed class Fight
    {
        public required CombatWorld World { get; init; }
        public required PlayState Play { get; init; }
        public required Dictionary<string, PlacedObject> Units { get; init; }
        public required Dictionary<string, string> NameOfTag { get; init; }

        public void Tick(int count)
        {
            for (var i = 0; i < count; i++)
            {
                World.Step(CombatWorld.Tick);
            }
        }
    }

    static Fight Build()
    {
        var specs = Specs();
        var units = specs.ToDictionary(s => s.Label, s => Placed(s.Label, s.Team, s.X, s.Z) with { Start = s.Start });
        var poses = new UnitPoses(units.Values);
        var world = new CombatWorld(
            poses,
            specs.Select(s => new CombatUnit
            {
                Unit = units[s.Label],
                Profile = s.Profile,
                DefinitionName = s.Label + ".odf",
                Radius = 0,
                ModelRadius = s.ModelRadius,
                Mobile = s.Mobile,
                Motion = s.Flies
                    ? FlightFixtures.Cruiser(units[s.Label].Position, 0, impulse: 100, tooClose: 25)
                    : null,
                Model = DamageModel,
            }),
            1,
            new Random(7).NextDouble,
            (_, _, pose) => pose.Position,
            recordHistory: true
        )
        {
            BlackHoles =
            [
                new BlackHole
                {
                    Object = Placed("hole", 0, 0, 10000),
                    Center = new Vector3(0, 0, 10000),
                    GravityRadius = 100,
                    EventRadius = 5,
                    GravityForce = 0.5f,
                    Rotation = 0.02f,
                },
            ],
            Obstacles = [new Obstacle(new Vector3(0, 0, 12200), 100)],
        };
        var tags = world.Tags();
        var names = new UnitNames(units.Values, tags);

        return new Fight
        {
            World = world,
            Units = units,
            NameOfTag = tags.ToDictionary(t => t.Value, t => names.Name(t.Key)),
            Play = new PlayState(names, poses.Pose, world.Units.ToList(), _ => DamageModel, history: world.History),
        };
    }

    static readonly MapBounds GroupBounds = new()
    {
        MinX = -20000,
        MaxX = 20000,
        MinY = -100,
        MaxY = 100,
        MinZ = -20000,
        MaxZ = 20000,
    };

    // The orders of the fight, given between steps: the fight's attack, the transport, the two special weapons, an alert
    // stance and its change back, the moves, and a group move of two ships.
    static void Orders(Fight f, int chunk)
    {
        var u = f.Units;
        var w = f.World;
        switch (chunk)
        {
            case 0:
                w.Attack(u["hunter"], u["prey"]);
                w.Attack(u["victim"], u["boarder"]);
                w.Transport(u["boarder"], u["victim"]);
                w.SpecialWeapon(u["cube"], 4, u["held"]);
                w.Move(u["held"], -1000, 4000);
                w.SpecialWeapon(u["borg"], 3, u["mark"]);
                w.Move(u["diver"], 0, 12150);
                w.Move(u["runner"], 550, 12000);
                w.Move(u["drifter"], 5000, 12000);
                w.GroupMove([u["wing1"], u["wing2"]], new Vector2(300, 16400), 40, 38.5f, GroupBounds);
                w.SetAlert(u["leaky"], AlertStance.Green);
                break;
            case 3:
                w.SetAlert(u["leaky"], AlertStance.Red);
                w.SpecialWeapon(u["borg"], 3, null);
                w.CancelTransport(u["boarder"]);
                break;
        }
    }

    static readonly string[] Motion = ["pos", "vel", "pitch", "yaw", "roll"];

    static string F2(string value) =>
        float.Parse(value, CultureInfo.InvariantCulture).ToString("F2", CultureInfo.InvariantCulture);

    // The dump's value of each recorded field but the motion, as the history's rebuilt values print them there.
    static SortedDictionary<string, string> Expected(
        IReadOnlyDictionary<string, string> rebuilt,
        IReadOnlyDictionary<string, string> nameOfTag
    )
    {
        string Unit(string tag) => tag == "none" ? tag : nameOfTag[tag];
        var expected = new SortedDictionary<string, string>
        {
            ["team"] = rebuilt["team"],
            ["race"] = rebuilt["race"],
            ["shields"] = F2(rebuilt["shields"]),
            ["crew"] = F2(rebuilt["crew"]),
            ["special"] = F2(rebuilt["special"]),
            ["derelict"] = rebuilt["derelict"],
            ["immobile"] = rebuilt["immobile"],
            ["coasting"] = rebuilt["coasting"],
            ["destroyed"] = rebuilt["destroyed"],
            ["dying"] = rebuilt["dying"],
            ["alert"] = rebuilt["alert"],
            ["order"] = Unit(rebuilt["order"]),
            ["target"] = Unit(rebuilt["target"]),
            ["move"] = rebuilt["move"] == "none" ? "none" : string.Join(',', rebuilt["move"].Split(',').Select(F2)),
            ["shieldDown"] = rebuilt["shieldDown"],
            ["damage"] = rebuilt["damage"],
        };
        foreach (var system in SystemNames.All.Where(rebuilt.ContainsKey))
        {
            expected[system] =
                F2(rebuilt[system]) + "/" + (rebuilt[system + ".destroyed"] == "true" ? "destroyed" : "intact");
        }

        return expected;
    }

    // The dump line's fields but the name and the motion; a system's value is its hit points and its state, and the special
    // energy its current value.
    static SortedDictionary<string, string> Written(string line)
    {
        var fields = new SortedDictionary<string, string>();
        foreach (var token in line.Split(' ').Skip(1))
        {
            var (key, value) = (token[..token.IndexOf('=')], token[(token.IndexOf('=') + 1)..]);
            if (Motion.Contains(key))
                continue;
            if (key == "special")
            {
                value = value.Split('/')[0];
            }
            else if (SystemNames.All.Contains(key))
            {
                var parts = value.Split('/');
                value = parts[0] + "/" + parts[2];
            }

            fields[key] = value;
        }

        return fields;
    }

    static Dictionary<string, string> Rebuilt(UnitHistory history, string tag)
    {
        var values = new Dictionary<string, string>();
        foreach (var change in history.ChangesOf(tag))
        {
            foreach (var field in change.Fields)
            {
                values[field.Field] = field.New;
            }
        }

        return values;
    }

    [TestMethod]
    public void ARunThroughEveryRuleRebuildsEachRecordedFieldButTheMotionFromTheHistoryAsEachDumpStepWritesIt()
    {
        var fight = Build();
        var disagreements = new List<string>();
        var compared = 0;
        for (var chunk = 0; chunk < 30; chunk++)
        {
            Orders(fight, chunk);
            fight.Tick(25);
            var lines = fight.Play.Dump().Split('\n').Where(l => l.Contains(" team=")).ToArray();
            lines.Should().HaveCount(fight.Units.Count);
            foreach (var line in lines)
            {
                var name = line.Split(' ')[0];
                var tag = fight.NameOfTag.Single(t => t.Value == name).Key;
                var written = Written(line);
                var expected = Expected(Rebuilt(fight.World.History!, tag), fight.NameOfTag);
                foreach (var key in written.Keys.Union(expected.Keys).Order())
                {
                    compared++;
                    var (a, b) = (
                        written.GetValueOrDefault(key, "<missing>"),
                        expected.GetValueOrDefault(key, "<missing>")
                    );
                    if (a != b)
                        disagreements.Add($"step {chunk} {name} {key}: dump {a}, history {b}");
                }
            }
        }

        compared.Should().BeGreaterThan(1000);
        disagreements.Should().BeEmpty();
    }

    [TestMethod]
    public void NoChangeOfTheFightShowsTheSameOldAndNewValue()
    {
        var fight = Build();
        for (var chunk = 0; chunk < 30; chunk++)
        {
            Orders(fight, chunk);
            fight.Tick(25);
        }

        var same = fight
            .NameOfTag.Keys.SelectMany(tag => fight.World.History!.ChangesOf(tag))
            .SelectMany(c => c.Fields.Select(f => (Change: c, Field: f)))
            .Where(p => p.Change.Kind != ChangeKind.Enter && p.Field.Old == p.Field.New)
            .Select(p => $"{p.Change} {p.Field.Field}")
            .ToList();

        same.Should().BeEmpty();
    }

    [TestMethod]
    public void TheFightReachesEveryKindOfChangeThatARuleRecords()
    {
        var fight = Build();
        for (var chunk = 0; chunk < 30; chunk++)
        {
            Orders(fight, chunk);
            fight.Tick(25);
        }

        var seen = fight
            .NameOfTag.Keys.SelectMany(tag => fight.World.History!.ChangesOf(tag))
            .Select(c => c.Kind)
            .Distinct()
            .Order()
            .ToList();

        seen.Should().Equal(Enum.GetValues<ChangeKind>());
    }

    [TestMethod]
    public void TheFightRecordsTheGroupMoveCauseOfBothShipsOfItsGroupMove()
    {
        var fight = Build();
        Orders(fight, 0);

        var tags = fight.NameOfTag.Where(t => t.Value is "wing1" or "wing2").Select(t => t.Key).ToList();
        var causes = tags.SelectMany(t => fight.World.History!.ChangesOf(t)).Where(c => c.Kind == ChangeKind.Order);

        causes.Should().HaveCount(2).And.OnlyContain(c => c.Cause.Root == CauseRoot.GroupMove);
    }
}
