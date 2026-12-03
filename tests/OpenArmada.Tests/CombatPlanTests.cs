using System;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Diagnostics;
using OpenArmada.Formats;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

// The combat profiles of a map's units, from maps and installs built in code (INV-0001).
[TestClass]
public class CombatPlanTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    const string Physics = "physicsFile = \"p.odf\"\r\n";
    const string Constants =
        "#include \"ART_CFG.h\"\r\nfloat SHIELD_DAMAGE_PROTECTION = 0.5;\r\nint SYSTEM_HITPOINTS_BONUS = 2;\r\nfloat FORMATION_SPACING = 100.0;\r\nfloat MAX_PREVENTION_ROTATION = 0.6;\r\nint cfgMaxCrew = 5000;\r\n"
        + AvoidanceConstants
        + TransporterConstants;
    const string ConstantsWithoutPrevention =
        "#include \"ART_CFG.h\"\r\nfloat SHIELD_DAMAGE_PROTECTION = 0.5;\r\nint SYSTEM_HITPOINTS_BONUS = 2;\r\nfloat FORMATION_SPACING = 100.0;\r\n"
        + AvoidanceConstants
        + TransporterConstants;

    // values that differ from the stock ones, so a test sees them read
    const string TransporterConstants =
        "float TRANSPORTER_RANGE = 800.0;\r\nfloat TRANSPORTER_DELAY = 2.0;\r\nfloat TRANSPORTER_ACTION_DELAY = 3.0;\r\nint TRANSPORTER_MAX = 7;\r\n";

    // the stock install's avoidance keys (RTS_CFG.h lines 272, 276, 280)
    const string AvoidanceConstants =
        "int OBSTACLE_AVOIDANCE = 0;\r\nfloat COLLISION_LOOK_AHEAD_TIME = 1.4;\r\nfloat COLLISION_SAFETY_MARGIN = 1.2;\r\n";
    const string ArtConstants =
        "int ST3D_CHUNK_MANAGER_MAX_CHUNKS = 1500;\r\nfloat ST3D_CHUNK_DENSITY = 0.8;\r\nfloat ST3D_CHUNK_MAX_LIFETIME = 2.75;\r\n"
        + "float ST3D_CHUNK_MAX_ANGULAR_VELOCITY = 5.0;\r\nfloat ST3D_CHUNK_MAX_VELOCITY = 70.0;\r\n";
    const string Race =
        "name = \"federation\"\r\ncrewYellowStatus = 0.4\r\ncrewRedStatus = 0.2\r\nweaponYellow = 1.5\r\n"
        + "weaponRed = 2.5\r\nrepairYellow = 1.1\r\nrepairRed = 1.2\r\nrepairStrength = 1.5\r\nboardingStrength = 1.5\r\n"
        + "crewAccumulationRate = 3.5\r\nplanetCrewAccumulationModifier = 1.5\r\n";
    const string Beam =
        "classLabel = \"cannon\"\r\nordName = \"beamo\"\r\nshotDelay = 2\r\nrange = 250\r\nhitChance = 0.7\r\n"
        + "\t\"zmama.odf\" 1.0\r\nstopToHitModifier = 0.25\r\nfireSound = \"b.wav\"\r\ncrewAffectsWeaponDelay = 1\r\n";
    const string BeamOrd =
        "classLabel = \"phaser\"\r\ndamageBase = 30\r\n\t\"zmama.odf\" 2\r\ndamageVariance = 3\r\ndamageThreshold = 20\r\n"
        + "shieldCrewModifier = 0.2\r\nhullCrewModifier = 0.3\r\nlifeSpan = 4\r\nshotSpeed = 300\r\nSprite = \"bp\"\r\n";
    const string Ship =
        Physics
        + "race = \"federation\"\r\nmaxHealth = 900\r\nshieldRate = 5\r\nshieldDelay = 3\r\ncrewCost = 100\r\n"
        + "maximumCrew = 120\r\n";

    // A loose-file marker (an empty file in the install, no races.odf) for a test of an install with no races.odf.
    const string NoRaces = "no-races";

    // A loose-file marker for a test of an install whose RTS_CFG.h names an ART_CFG.h the install lacks.
    const string NoArt = "no-art";

    // Definitions are "class" -> odf text, in addon/. The map holds one object of each class in `classes`.
    (CombatPlan Plan, SelectableUnit[] Units) Plan(
        string[] classes,
        (string Class, string Odf)[] definitions,
        params (string Path, string Content)[] loose
    )
    {
        // the install lists its races in races.odf; tests that do not bring their own list name fed.odf
        if (!loose.Any(l => l.Path is "addon/races.odf" or "addon/races.zfs" or NoRaces))
        {
            loose = loose.Append(("addon/races.odf", "numberOfRaces = 1\r\nrace0 = \"fed.odf\"\r\n")).ToArray();
        }

        // the install's RTS_CFG.h includes an ART_CFG.h; tests that do not bring their own get a full one
        if (loose.Any(l => l.Path == "RTS_CFG.h") && !loose.Any(l => l.Path is "ART_CFG.h" or NoArt))
        {
            loose = loose.Append(("ART_CFG.h", ArtConstants)).ToArray();
        }

        var install = new GameFileSystem(
            temp.MakeInstall(definitions.Select(d => ($"addon/{d.Class}.odf", d.Odf)).Concat(loose).ToArray())
        );
        var map = new BznBuilder { Background = "" };
        foreach (var c in classes)
        {
            map.Objects.Add(
                new BznBuilder.Obj
                {
                    Class = c,
                    Team = 1,
                    Position = new Vector3(1, 2, 3),
                    Label = c,
                }
            );
        }

        var asset = new MapAsset
        {
            Name = "bzn/t.bzn",
            Map = Bzn.Read(map.Build()),
            Starts = Array.Empty<MapStart>(),
            Overview = null,
            ScriptedPaths = Array.Empty<MapPath>(),
        };
        var plan = SandboxPlan.Build(asset, SandboxPlan.Definitions(install, asset), _ => true);
        var units = UnitPlan.Build(install, plan, _ => true).Units.ToArray();

        return (CombatPlan.Build(install, plan, units, MovePlan.Build(plan, units, install)), units);
    }

    // One ship "s" with the given extra keys, and the definitions every ship of these tests shares.
    (CombatPlan Plan, SelectableUnit[] Units) OneShip(string extra, params (string Class, string Odf)[] more) =>
        Plan(
            new[] { "s" },
            new[] { ("s", Ship + extra), ("fed", Race), ("beam", Beam), ("beamo", BeamOrd) }.Concat(more).ToArray(),
            ("RTS_CFG.h", Constants)
        );

    static CombatProfile ProfileOf((CombatPlan Plan, SelectableUnit[] Units) r) => r.Plan.Profiles[r.Units[0].Object];

    [TestMethod]
    public void TheTransporterValuesAndTheBoardingStrengthAreReadFromTheInstall()
    {
        var r = OneShip("");
        r.Plan.Transporter.Should().Be(new TransporterValues(800, 2, 3, 7));
        ProfileOf(r).Race.BoardingStrength.Should().Be(1.5f);
        r.Plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void TheCrewAccumulationRateAndItsPlanetModifierAreReadFromTheRace()
    {
        var race = ProfileOf(OneShip("")).Race;
        race.CrewAccumulationRate.Should().Be(3.5f);
        race.PlanetCrewAccumulationModifier.Should().Be(1.5f);
    }

    [TestMethod]
    public void TheCrewPoolCapIsCfgMaxCrewAndTheStockValueWithoutIt()
    {
        OneShip("").Plan.CrewPoolCap.Should().Be(5000);
        var r = Plan(new[] { "s" }, new[] { ("s", Ship), ("fed", Race) }, ("RTS_CFG.h", ConstantsWithoutPrevention));
        r.Plan.CrewPoolCap.Should().Be(CombatWorld.DefaultCrewPoolCap);
    }

    [TestMethod]
    public void MissingTransporterValuesAreReportedOnceEachWithTheirStandIns()
    {
        var r = Plan(
            new[] { "s", "s" },
            new[] { ("s", Ship), ("fed", Race) },
            ("RTS_CFG.h", "#include \"ART_CFG.h\"\r\nfloat TRANSPORTER_RANGE = 800.0;\r\n" + AvoidanceConstants)
        );
        r.Plan.Transporter.Should().Be(new TransporterValues(800, 1, 1, 5));
        foreach (var name in new[] { "TRANSPORTER_DELAY", "TRANSPORTER_ACTION_DELAY", "TRANSPORTER_MAX" })
        {
            var gap = r.Plan.Reports.Single(g => g.Cause.Contains(name));
            gap.Cause.Should().Contain("stand-in");
        }
    }

    [TestMethod]
    public void AMissingBoardingStrengthIsOneAndReportedOnce()
    {
        var r = Plan(
            new[] { "s", "s" },
            new[] { ("s", Ship), ("fed", Race.Replace("boardingStrength = 1.5\r\n", "")) },
            ("RTS_CFG.h", Constants)
        );
        r.Plan.Profiles[r.Units[0].Object].Race.BoardingStrength.Should().Be(1f);
        var gap = r.Plan.Reports.Single(g => g.Cause.Contains("boardingStrength"));
        gap.Cause.Should().Contain("stand-in 1 used");
    }

    [TestMethod]
    public void ABoardingStrengthThatIsNotAboveZeroTakesTheStandInAndIsReported()
    {
        var r = OneShip("", ("fed", Race.Replace("boardingStrength = 1.5", "boardingStrength = 0")));
        ProfileOf(r).Race.BoardingStrength.Should().Be(1f);
        r.Plan.Reports.Any(g => g.Cause.Contains("boardingStrength")).Should().BeTrue();
    }

    [TestMethod]
    public void TheStandInRaceCarriesABoardingStrength()
    {
        var r = Plan(
            new[] { "s" },
            new[] { ("s", Ship) },
            ("RTS_CFG.h", Constants),
            ("addon/races.odf", "numberOfRaces = 0\r\n")
        );
        ProfileOf(r).Race.BoardingStrength.Should().Be(1f);
    }

    [TestMethod]
    public void AWeaponSlotIsPairedWithTheHardpointsOfTheSameNumber()
    {
        var r = OneShip("weapon1 = \"beam\"\r\nweaponHardpoints1 = \"hp1\" \"hp2\"\r\n");
        var w = ProfileOf(r).Weapons.Single();
        w.Hardpoints.ToArray().Should().Equal(new[] { "hp1", "hp2" });
        w.ShotDelay.Should().Be(2f);
        w.Range.Should().Be(250f);
        w.StopToHitModifier.Should().Be(0.25f);
        w.CrewAffectsWeaponDelay.Should().BeTrue();
        w.FireSound.Should().Be("b.wav");
        w.Ordnance.ClassLabel.Should().Be("phaser");
        w.Ordnance.DamageBase.For("zmama.odf").Should().Be(2f);
        w.HitChance.For("zmama.odf").Should().Be(1f);
        w.Ordnance.Sprite.Should().Be("bp");
    }

    [TestMethod]
    public void TheTargetLocationFlagOfAWeaponIsRead()
    {
        var r = OneShip(
            "weapon1 = \"beam\"\r\nweaponHardpoints1 = \"hp1\"\r\nweapon2 = \"flagged\"\r\nweaponHardpoints2 = \"hp2\"\r\n",
            ("flagged", Beam + "targetLocation = 1\r\n")
        );
        var weapons = ProfileOf(r).Weapons;
        weapons.Single(w => w.Slot == 1).TargetLocation.Should().BeFalse();
        weapons.Single(w => w.Slot == 2).TargetLocation.Should().BeTrue();
        weapons.Should().OnlyContain(w => !w.Special);
    }

    static string Unrun(string weapon) => $"special weapon {weapon} is not run by the sandbox, left out";

    [TestMethod]
    public void ASpecialCannonIsLeftOutOfTheWeaponsAndReportedByName()
    {
        var r = OneShip(
            "weapon1 = \"beam\"\r\nweaponHardpoints1 = \"hp1\"\r\nweapon2 = \"pole\"\r\nweaponHardpoints2 = \"hp2\"\r\n",
            ("pole", Beam + "special = 1\r\n")
        );
        ProfileOf(r).Weapons.Single().Name.Should().Be("beam");
        ProfileOf(r).SpecialWeapons.Should().BeEmpty();
        var gap = r.Plan.Reports.Single();
        gap.Cause.Should().Be(Unrun("pole"));
        gap.Names.ToArray().Should().Equal(new[] { "s" });
    }

    const string HoldWeapon =
        "classLabel = \"toggleweapon\"\r\nordName = \"holdo\"\r\nbuttonSlot = 4\r\nrange = 300\r\nspecial = 1\r\n";
    const string HoldOrd =
        "classLabel = \"holding_bm\"\r\nspecialEnergyCost = 50\r\nlifeSpan = 30\r\ntargetRange = 310\r\n"
        + "boardingDelay = 1.5\r\nboardingInterval = 2\r\nboardingSize = 20\r\n";

    [TestMethod]
    public void ASpecialToggleWeaponWithTheHoldingBeamIsReadWithItsOrdnance()
    {
        var r = OneShip("weapon1 = \"hold\"\r\n", ("hold", HoldWeapon), ("holdo", HoldOrd));
        var hold = ProfileOf(r).SpecialWeapons.Single();
        ((hold.Slot, hold.Range, hold.EnergyCost, hold.TargetRange, hold.LifeSpan))
            .Should()
            .Be((4, 300f, 50f, 310f, 30f));
        ((hold.BoardingSize, hold.BoardingInterval, hold.BoardingDelay)).Should().Be((20f, 2f, 1.5f));
        ProfileOf(r).Weapons.Count.Should().Be(0);
        r.Plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void ASpecialWeaponIsReadWithItsNameHardpointsFireSoundBeamModelAndScales()
    {
        var r = OneShip(
            "weapon1 = \"hold\"\r\nweaponHardpoints1 = \"hp03\" \"hp05\"\r\nweapon2 = \"assim\"\r\nweaponHardpoints2 = \"hp07\"\r\n",
            ("hold", HoldWeapon + "fireSound = \"swbhb.wav\"\r\n"),
            ("holdo", HoldOrd + "shotGeometry = \"wholdbm.sod\"\r\nradiusScale = 2.5\r\nlengthScale = 5\r\n"),
            (
                "assim",
                HoldWeapon.Replace("holdo", "assimo").Replace("buttonSlot = 4", "buttonSlot = 3")
                    + "fireSound = \"swbauto.wav\"\r\n"
            ),
            (
                "assimo",
                "classLabel = \"borgbore\"\r\nspecialEnergyCost = 8\r\nspecialValue = 5\r\nattackRange = 400\r\nshotGeometry = \"wborgbor.sod\"\r\nradiusScale = 3\r\nlengthScale = 4\r\n"
            )
        );
        var specials = ProfileOf(r).SpecialWeapons;
        var hold = specials.Single(w => w.Kind == SpecialWeaponKind.HoldingBeam);
        var assimilator = specials.Single(w => w.Kind == SpecialWeaponKind.AutoAssimilator);
        ((hold.Name, hold.FireSound, hold.Geometry, hold.RadiusScale, hold.LengthScale))
            .Should()
            .Be(("hold", "swbhb.wav", "wholdbm.sod", 2.5f, 5f));
        hold.Hardpoints.ToArray().Should().Equal(new[] { "hp03", "hp05" });
        (
            (
                assimilator.Name,
                assimilator.FireSound,
                assimilator.Geometry,
                assimilator.RadiusScale,
                assimilator.LengthScale
            )
        )
            .Should()
            .Be(("assim", "swbauto.wav", "wborgbor.sod", 3f, 4f));
        assimilator.Hardpoints.ToArray().Should().Equal(new[] { "hp07" });
        r.Plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void AnAutoAssimilatorIsReadWithItsRateRangeAndCostAndNoDuration()
    {
        var r = OneShip(
            "weapon1 = \"assim\"\r\n",
            ("assim", HoldWeapon.Replace("holdo", "assimo").Replace("buttonSlot = 4", "buttonSlot = 3")),
            (
                "assimo",
                "classLabel = \"borgbore\"\r\nspecialEnergyCost = 8\r\nspecialValue = 5\r\nattackRange = 400\r\n"
                    + "duration = 9\r\n"
            )
        );
        var assimilator = ProfileOf(r).SpecialWeapons.Single();
        (
            (
                assimilator.Kind,
                assimilator.Slot,
                assimilator.Range,
                assimilator.EnergyCost,
                assimilator.CrewRate,
                assimilator.LifeSpan
            )
        )
            .Should()
            .Be((SpecialWeaponKind.AutoAssimilator, 3, 400f, 8f, 5f, 0f));
        ProfileOf(r).Weapons.Count.Should().Be(0);
        r.Plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void AToggleWeaponThatIsNotSpecialIsLeftOutWithoutAGap()
    {
        var r = OneShip(
            "weapon1 = \"plain\"\r\nweaponHardpoints1 = \"a\"\r\n",
            ("plain", HoldWeapon.Replace("special = 1", "special = 0")),
            ("holdo", HoldOrd)
        );
        ProfileOf(r).SpecialWeapons.Count.Should().Be(0);
        ProfileOf(r).Weapons.Count.Should().Be(0);
        r.Plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void ASpecialLauncherAndASpecialToggleWeaponOfAnotherOrdnanceAreLeftOutAndReported()
    {
        var r = OneShip(
            "weapon1 = \"torp\"\r\nweaponHardpoints1 = \"a\"\r\nweapon2 = \"tractor\"\r\nweaponHardpoints2 = \"b\"\r\n",
            ("torp", Beam.Replace("cannon", "launcher") + "special = 1\r\n"),
            ("tractor", HoldWeapon.Replace("holdo", "tracto")),
            ("tracto", HoldOrd.Replace("holding_bm", "tractor_bm"))
        );
        ProfileOf(r).Weapons.Should().BeEmpty();
        ProfileOf(r).SpecialWeapons.Should().BeEmpty();
        r.Plan.Reports.Select(g => g.Cause).Should().Equal(Unrun("torp"), Unrun("tractor"));
    }

    [TestMethod]
    public void OneUnrunSpecialWeaponIsOneEntryWhateverUnitsAndClassesCarryIt()
    {
        const string Carry = "weapon1 = \"pole\"\r\nweaponHardpoints1 = \"a\"\r\n";
        var r = Plan(
            new[] { "s", "s", "t" },
            new[]
            {
                ("s", Ship + Carry + "weapon2 = \"mine\"\r\nweaponHardpoints2 = \"b\"\r\n"),
                ("t", Ship + Carry),
                ("fed", Race),
                ("beamo", BeamOrd),
                ("pole", Beam + "special = 1\r\n"),
                ("mine", Beam.Replace("cannon", "launcher") + "special = 1\r\n"),
            },
            ("RTS_CFG.h", Constants)
        );
        r.Plan.Reports.Count.Should().Be(2);
        r.Plan.Reports.Single(g => g.Cause == Unrun("pole")).Names.ToArray().Should().Equal(new[] { "s", "t" });
        r.Plan.Reports.Single(g => g.Cause == Unrun("mine")).Names.ToArray().Should().Equal(new[] { "s" });
    }

    [TestMethod]
    public void OneUnrunSpecialWeaponIsOneEntryWhateverCaseItsUnitsNameItIn()
    {
        var r = Plan(
            new[] { "s", "t" },
            new[]
            {
                ("s", Ship + "weapon1 = \"pole\"\r\nweaponHardpoints1 = \"a\"\r\n"),
                ("t", Ship + "weapon1 = \"POLE\"\r\nweaponHardpoints1 = \"a\"\r\n"),
                ("fed", Race),
                ("beamo", BeamOrd),
                ("pole", Beam + "special = 1\r\n"),
            },
            ("RTS_CFG.h", Constants)
        );
        r.Plan.Reports.Count.Should().Be(1);
        r.Plan.Reports.Single(g => g.Cause == Unrun("pole")).Names.ToArray().Should().Equal(new[] { "s", "t" });
    }

    [TestMethod]
    public void ASpecialCannonWhoseOrdnanceIsTheHoldingBeamIsReadAsAHoldingBeam()
    {
        var r = OneShip(
            "weapon1 = \"hold\"\r\nweaponHardpoints1 = \"a\"\r\n",
            ("hold", HoldWeapon.Replace("toggleweapon", "cannon")),
            ("holdo", HoldOrd)
        );
        ProfileOf(r).SpecialWeapons.Single().Kind.Should().Be(SpecialWeaponKind.HoldingBeam);
        ProfileOf(r).Weapons.Should().BeEmpty();
        r.Plan.Reports.Should().BeEmpty();
    }

    [TestMethod]
    public void ASpecialWeaponWithoutAClassLabelIsReportedAndThenJudgedByItsOrdnance()
    {
        var r = OneShip(
            "weapon1 = \"bare\"\r\nweapon2 = \"barehold\"\r\n",
            ("bare", "ordName = \"beamo\"\r\nspecial = 1\r\n"),
            ("barehold", HoldWeapon.Replace("classLabel = \"toggleweapon\"\r\n", "")),
            ("holdo", HoldOrd)
        );
        ProfileOf(r).SpecialWeapons.Single().Name.Should().Be("barehold");
        ProfileOf(r).Weapons.Should().BeEmpty();
        r.Plan.Reports.Select(g => g.Cause).Should().Equal("classLabel missing, weapon left out", Unrun("bare"));
    }

    [TestMethod]
    public void AUnitWithoutASpecialWeaponReportsNoUnrunSpecialWeapon()
    {
        OneShip("weapon1 = \"beam\"\r\nweaponHardpoints1 = \"a\"\r\n").Plan.Reports.Should().BeEmpty();
    }

    [TestMethod]
    public void ASpecialWeaponWithoutReadableOrdnanceIsReportedByNameBesideTheOrdnanceGap()
    {
        var r = OneShip(
            "weapon1 = \"noord\"\r\nweapon2 = \"lost\"\r\n",
            ("noord", "classLabel = \"cannon\"\r\nspecial = 1\r\n"),
            ("lost", Beam.Replace("beamo", "gone") + "special = 1\r\n")
        );
        ProfileOf(r).Weapons.Should().BeEmpty();
        r.Plan.Reports.Select(g => g.Cause)
            .Should()
            .Equal(
                "ordName missing, weapon left out",
                Unrun("noord"),
                "ordnance definition missing, weapon left out",
                Unrun("lost")
            );
    }

    [TestMethod]
    public void ASpecialDeviceWithoutAnOrdnanceIsReportedOnlyAsUnrun()
    {
        // a cloaking device names no ordnance by design, so its missing ordName is no gap of its own
        var r = OneShip("weapon1 = \"cloak\"\r\n", ("cloak", "classLabel = \"cloakingdevice\"\r\nspecial = 1\r\n"));
        ProfileOf(r).Weapons.Should().BeEmpty();
        r.Plan.Reports.Select(g => g.Cause).Should().Equal(Unrun("cloak"));
    }

    [TestMethod]
    public void AMalformedSpecialValueIsReportedOnAWeaponOfAnyClassLabelAndTakesTheNonSpecialPath()
    {
        var r = OneShip(
            "weapon1 = \"odd\"\r\nweaponHardpoints1 = \"a\"\r\nweapon2 = \"badbeam\"\r\nweaponHardpoints2 = \"b\"\r\n",
            ("odd", "classLabel = \"special\"\r\nordName = \"beamo\"\r\nspecial = x\r\n"),
            ("badbeam", Beam + "special = x\r\n")
        );
        ProfileOf(r).Weapons.Single().Name.Should().Be("badbeam");
        var gap = r.Plan.Reports.Single();
        gap.Cause.Should().Be("special is no whole number, stand-in False used");
        gap.Names.ToArray().Should().Equal(new[] { "odd", "badbeam" });
    }

    [TestMethod]
    public void AUnitWhoseOnlyWeaponsAreUnrunSpecialWeaponsTakesNoAttackOrderAndNeverFires()
    {
        foreach (var stance in Enum.GetValues<AlertStance>())
        {
            var (world, ship, foe) = WithFoe(
                OneShip(
                    "maxSpecialEnergy = 100\r\nweapon1 = \"pole\"\r\nweaponHardpoints1 = \"a\"\r\n",
                    ("pole", Beam + "special = 1\r\n")
                )
            );
            world.State(ship)!.Alert = stance;
            world.Attack(ship, foe).Should().BeFalse(stance.ToString());
            world.Step(2).OfType<ShotFired>().Should().BeEmpty(stance.ToString());
            world.State(ship)!.SpecialEnergy.Should().Be(100, stance.ToString());
        }
    }

    [TestMethod]
    public void OrdnanceWithoutShieldKeysUsesTheDefaultGeometryAndDuration()
    {
        var o = ProfileOf(OneShip("weapon1 = \"beam\"\r\nweaponHardpoints1 = \"hp1\"\r\n")).Weapons.Single().Ordnance;

        o.ShieldGeometryName.Should().Be("xshldx01");
        o.ShieldDuration.Should().Be(0.8f);
        o.IgnoreShield.Should().BeFalse();
        o.Size.Should().Be(1f);
    }

    [TestMethod]
    public void OrdnanceShieldKeysAreRead()
    {
        var r = OneShip(
            "weapon1 = \"beam2\"\r\nweaponHardpoints1 = \"hp1\"\r\n",
            ("beam2", Beam.Replace("beamo", "ord2")),
            (
                "ord2",
                BeamOrd + "ignoreShield = 1\r\nshieldGeometryName = \"xother\"\r\nshieldDuration = 2.5\r\nsize = 3\r\n"
            )
        );

        var o = ProfileOf(r).Weapons.Single().Ordnance;

        o.IgnoreShield.Should().BeTrue();
        o.ShieldGeometryName.Should().Be("xother");
        o.ShieldDuration.Should().Be(2.5f);
        o.Size.Should().Be(3f);
    }

    [TestMethod]
    public void SlotNumbersWithGapsKeepTheirOwnHardpoints()
    {
        var r = OneShip(
            "weapon1 = \"beam\"\r\nweaponHardpoints1 = \"a\"\r\nweapon3 = \"beam\"\r\nweaponHardpoints3 = \"c\"\r\n"
                + "weaponHardpoints2 = \"b\"\r\n"
        );
        var w = ProfileOf(r).Weapons;
        w.Select(x => x.Slot).ToArray().Should().Equal(new[] { 1, 3 });
        w[1].Hardpoints.Single().Should().Be("c");
    }

    [TestMethod]
    public void AMissingWeaponDefinitionIsReportedOnceAndTheOtherWeaponsStay()
    {
        var r = OneShip(
            "weapon1 = \"nope\"\r\nweaponHardpoints1 = \"a\"\r\nweapon2 = \"beam\"\r\nweaponHardpoints2 = \"b\"\r\n"
        );
        ProfileOf(r).Weapons.Count.Should().Be(1);
        var gap = r.Plan.Reports.Single(g => g.Cause.Contains("weapon definition"));
        gap.Names.ToArray().Should().Equal(new[] { "nope" });
        gap.Count.Should().Be(1);
    }

    [TestMethod]
    public void EachGapCauseIsOneWarnEntryEqualToItsLabelLine()
    {
        using var log = new CapturedLog();
        var weapon = "weapon1 = \"nope\"\r\nweaponHardpoints1 = \"a\"\r\n";
        var r = Plan(
            new[] { "s", "t" },
            new[] { ("s", Ship + weapon), ("t", Ship + weapon), ("fed", Race) },
            ("RTS_CFG.h", Constants)
        );
        (r.Plan.Reports.Count > 0).Should().BeTrue();
        // The fixture also builds a move plan, whose own grouped report is one WARN sandbox entry.
        var combat = log.Lines.Where(l => l.Contains(" WARN combat: ")).ToList();
        combat.Count.Should().Be(r.Plan.Reports.Count, log.Text);
        for (var i = 0; i < combat.Count; i++)
        {
            combat[i].Should().Contain(r.Plan.Reports[i].Text);
        }

        Log.WarnCount.Should().Be(log.Lines.Count);
    }

    // An archive whose one member is stored compressed, so reading that member throws.
    static string Unreadable(string member, string content) =>
        Encoding.Latin1.GetString(ZfsBuilder.Build(0, ZfsBuilder.M(member, content, 2)));

    const string ArmedShip = "weapon1 = \"beam\"\r\nweaponHardpoints1 = \"a\"\r\n";

    [TestMethod]
    public void AnAssetThatCannotBeReadIsOneErrorEntryWithItsNameAndReasonAndNoWarnEntryForIt()
    {
        var weapon = ("addon/w.zfs", Unreadable("beam.odf", Beam));
        var ordnance = ("addon/o.zfs", Unreadable("beamo.odf", BeamOrd));
        var raceFile = ("addon/x.zfs", Unreadable("fed.odf", Race));
        var racesList = ("addon/races.zfs", Unreadable("races.odf", "numberOfRaces = 1\r\nrace0 = \"fed.odf\"\r\n"));
        var constants = ("addon/c.zfs", Unreadable("RTS_CFG.h", Constants));
        var ship = ("s", Ship + ArmedShip);
        var cases = new (string Name, string[] Classes, (string, string)[] Definitions, (string, string)[] Loose)[]
        {
            ("weapon definition beam", new[] { "s", "s" }, new[] { ship }, new[] { ("RTS_CFG.h", Constants), weapon }),
            (
                "ordnance definition beamo",
                new[] { "s", "s" },
                new[] { ship, ("beam", Beam) },
                new[] { ("RTS_CFG.h", Constants), ordnance }
            ),
            (
                "race definition fed.odf",
                new[] { "s", "s" },
                new[] { ship, ("beam", Beam), ("beamo", BeamOrd) },
                new[] { ("RTS_CFG.h", Constants), raceFile }
            ),
            (
                "races.odf",
                new[] { "s", "s" },
                new[] { ship, ("beam", Beam), ("beamo", BeamOrd) },
                new[] { ("RTS_CFG.h", Constants), racesList }
            ),
            (
                "RTS_CFG.h",
                new[] { "s" },
                new[] { ship, ("beam", Beam), ("beamo", BeamOrd), ("fed", Race) },
                new[] { constants }
            ),
        };
        foreach (var c in cases)
        {
            using var log = new CapturedLog();
            var r = Plan(c.Classes, c.Definitions, c.Loose);
            var errors = log.Lines.Where(l => l.Contains(" ERROR combat: " + c.Name + ": ")).ToList();
            errors.Count.Should().Be(1, c.Name + "\n" + log.Text);
            log.Lines.Any(l => l.Contains(" WARN ") && l.Contains("cannot be read")).Should().BeFalse(c.Name);
            r.Plan.Reports.Any(g => g.Cause.Contains("cannot be read")).Should().BeTrue(c.Name);
        }
    }

    [TestMethod]
    public void AMissingOrdnanceDefinitionIsReportedAndTheWeaponIsLeftOut()
    {
        var r = OneShip(
            "weapon1 = \"bad\"\r\nweaponHardpoints1 = \"a\"\r\nweapon2 = \"beam\"\r\nweaponHardpoints2 = \"b\"\r\n",
            ("bad", Beam.Replace("beamo", "gone"))
        );
        ProfileOf(r).Weapons.Single().Slot.Should().Be(2);
        var gap = r.Plan.Reports.Single(g => g.Cause.Contains("ordnance definition"));
        gap.Names.ToArray().Should().Equal(new[] { "gone" });
        gap.Count.Should().Be(1);
    }

    [TestMethod]
    public void OneMissingWeaponNamedByTwoUnitClassesIsOneCauseWithBothClasses()
    {
        var weapon = "weapon1 = \"nope\"\r\nweaponHardpoints1 = \"a\"\r\n";
        var r = Plan(
            new[] { "s", "t" },
            new[] { ("s", Ship + weapon), ("t", Ship + weapon), ("fed", Race) },
            ("RTS_CFG.h", Constants)
        );
        var gap = r.Plan.Reports.Single(g => g.Cause.Contains("weapon definition"));
        gap.Names.ToArray().Should().Equal(new[] { "nope" });
        gap.Count.Should().Be(2);
    }

    [TestMethod]
    public void AWeaponSlotNumberTooLargeForAnIntIsReportedAndTheMapStillOpens()
    {
        var r = OneShip(
            "weapon99999999999 = \"beam\"\r\nweaponHardpoints99999999999 = \"a\"\r\n"
                + "weapon1 = \"beam\"\r\nweaponHardpoints1 = \"b\"\r\n"
        );
        ProfileOf(r).Weapons.Single().Slot.Should().Be(1);
        r.Plan.Reports.Any(g => g.Names.Any(n => n.Contains("s.weapon99999999999"))).Should().BeTrue();
    }

    [TestMethod]
    public void AWeaponOfAnotherClassIsLeftOutWithoutAGap()
    {
        var r = OneShip(
            "weapon1 = \"sp\"\r\nweaponHardpoints1 = \"a\"\r\n",
            ("sp", "classLabel = \"special\"\r\nordName = \"beamo\"\r\n")
        );
        ProfileOf(r).Weapons.Count.Should().Be(0);
        r.Plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void AWeaponWithoutHardpointsIsReportedAndLeftOut()
    {
        var r = OneShip("weapon1 = \"beam\"\r\nweapon2 = \"beam\"\r\nweaponHardpoints2 = \"b\"\r\n");
        ProfileOf(r).Weapons.Single().Slot.Should().Be(2);
        r.Plan.Reports.Any(g => g.Cause == "weapon without hardpoints, weapon left out").Should().BeTrue();
    }

    static string Tiny(string delay) => Beam.Replace("shotDelay = 2", $"shotDelay = {delay}");

    [TestMethod]
    public void AShotDelayBelowAMillisecondIsRaisedAndReportedNamingTheWeaponAndItsUnit()
    {
        var r = OneShip("weapon1 = \"tiny\"\r\nweaponHardpoints1 = \"a\"\r\n", ("tiny", Tiny("0.0000001")));
        ProfileOf(r).Weapons.Single().ShotDelay.Should().Be(0.001f);
        var gap = r.Plan.Reports.Single();
        gap.Cause.Should().Contain("tiny");
        gap.Names.ToArray().Should().Equal(new[] { "s" });
    }

    [TestMethod]
    public void TwoTinyShotDelayWeaponsOnOneUnitAreEachReported()
    {
        var r = OneShip(
            "weapon1 = \"tiny1\"\r\nweaponHardpoints1 = \"a\"\r\nweapon2 = \"tiny2\"\r\nweaponHardpoints2 = \"a\"\r\n",
            ("tiny1", Tiny("0.0000001")),
            ("tiny2", Tiny("0.0000002"))
        );
        r.Plan.Reports.Count.Should().Be(2);
        r.Plan.Reports.Any(g => g.Cause.Contains("tiny1")).Should().BeTrue();
        r.Plan.Reports.Any(g => g.Cause.Contains("tiny2")).Should().BeTrue();
    }

    [TestMethod]
    public void ShotDelaysOfZeroAndOfAMillisecondOrMoreReportNothingAndStayUnchanged()
    {
        var r = OneShip(
            "weapon1 = \"zero\"\r\nweaponHardpoints1 = \"a\"\r\nweapon2 = \"ms\"\r\nweaponHardpoints2 = \"a\"\r\n",
            ("zero", Tiny("0")),
            ("ms", Tiny("0.001"))
        );
        ProfileOf(r).Weapons.Select(w => w.ShotDelay).ToArray().Should().Equal(new[] { 0f, 0.001f });
        r.Plan.Reports.Count.Should().Be(0);
    }

    // A world of the plan's one ship and a hostile unit 50 units away, at red alert.
    static (CombatWorld World, PlacedObject Ship, PlacedObject Foe) WithFoe((CombatPlan Plan, SelectableUnit[] Units) r)
    {
        var ship = r.Units[0].Object;
        var foe = CombatFixtures.Placed("foe", 2, 50);
        var world = new CombatWorld(
            new UnitPoses(new[] { ship, foe }),
            new[]
            {
                new CombatUnit
                {
                    Unit = ship,
                    Profile = ProfileOf(r),
                    DefinitionName = "s.odf",
                    Radius = 0,
                    Mobile = true,
                },
                new CombatUnit
                {
                    Unit = foe,
                    Profile = CombatFixtures.Profile(),
                    DefinitionName = "foe.odf",
                    Radius = 0,
                    Mobile = true,
                },
            },
            1,
            () => 0,
            (_, _, pose) => pose.Position
        );

        return (world, ship, foe);
    }

    [TestMethod]
    public void AShotDelayThatIsNoFiniteNumberTakesDelayOneIsReportedAndKeepsFiring()
    {
        foreach (var value in new[] { "1e999", "NaN", "Infinity" })
        {
            var r = OneShip("weapon1 = \"tiny\"\r\nweaponHardpoints1 = \"a\"\r\n", ("tiny", Tiny(value)));
            ProfileOf(r).Weapons.Single().ShotDelay.Should().Be(1f, value);
            r.Plan.Reports.Single().Cause.Should().Contain("shotDelay", value);
            var (world, ship, foe) = WithFoe(r);
            world.Attack(ship, foe).Should().BeTrue(value);
            world.Step(1.5).OfType<ShotFired>().Count().Should().Be(2, value); // shots at 0 and 1 s
        }
    }

    [TestMethod]
    public void AUnitWhoseOnlyWeaponHasNoHardpointsRefusesAnAttackOrder()
    {
        var (world, ship, foe) = WithFoe(OneShip("weapon1 = \"beam\"\r\n"));
        world.Attack(ship, foe).Should().BeFalse();
    }

    [TestMethod]
    public void AUnitWhoseOnlyWeaponHasNoHardpointsPicksNoTargetAtRed()
    {
        var (world, ship, _) = WithFoe(OneShip("weapon1 = \"beam\"\r\n"));
        world.Step(0.1);
        world.State(ship)!.Target.Should().BeNull();
    }

    [TestMethod]
    public void AMalformedOverrideIsReportedWithClassAndKeyAndTheDefaultStands()
    {
        var r = OneShip(
            "weapon1 = \"beam2\"\r\nweaponHardpoints1 = \"a\"\r\n",
            ("beam2", Beam.Replace("1.0\r\n", "lots\r\n"))
        );
        ProfileOf(r).Weapons.Single().HitChance.For("zmama.odf").Should().Be(0.7f);
        var gap = r.Plan.Reports.Single();
        gap.Names.Any(n => n.Contains("beam2") && n.Contains("hitChance")).Should().BeTrue();
    }

    [TestMethod]
    public void ProfileReadsIsHeroFromTheDefinition()
    {
        ProfileOf(OneShip("isHero = 1\r\n")).IsHero.Should().BeTrue();
        ProfileOf(OneShip("")).IsHero.Should().BeFalse();
    }

    [TestMethod]
    public void ProfileReadsTheTransportVoiceLineAndHasNoneWithoutTheKey()
    {
        ProfileOf(OneShip("eventTransport = \"picard.wav\"\r\n")).TransportVoice.Should().Be("picard.wav");
        ProfileOf(OneShip("")).TransportVoice.Should().Be("");
    }

    [TestMethod]
    public void ProfileReadsTheSpecialEnergyMaximumAndRate()
    {
        var p = ProfileOf(OneShip("maxSpecialEnergy = 1000\r\nspecialEnergyRate = 10\r\n"));
        p.MaxSpecialEnergy.Should().Be(1000f);
        p.SpecialEnergyRate.Should().Be(10f);
    }

    [TestMethod]
    public void ADefinitionWithNoSpecialEnergyHasNoneAndNoGap()
    {
        var r = OneShip("");
        var p = ProfileOf(r);
        p.MaxSpecialEnergy.Should().Be(0f);
        p.SpecialEnergyRate.Should().Be(0f);
        r.Plan.Reports.Any(g => g.Cause.Contains("pecialEnergy")).Should().BeFalse();
    }

    [TestMethod]
    public void ProfileHoldsShieldsCrewAndRaceValuesFromTheInstall()
    {
        var r = OneShip(
            "canAttack = 0\r\ndefaultGreenAlert = 1\r\nfireball = \"fb\"\r\nlifeSupportLoss = 5\r\n"
                + "maxSpecialEnergy = 1000\r\nspecialEnergyRate = 10\r\n"
        );
        var p = ProfileOf(r);
        p.MaxSpecialEnergy.Should().Be(1000f);
        p.SpecialEnergyRate.Should().Be(10f);
        p.MaxHealth.Should().Be(900f);
        p.ShieldRate.Should().Be(5f);
        p.ShieldDelay.Should().Be(3f);
        p.CrewCost.Should().Be(100f);
        p.MaximumCrew.Should().Be(120f);
        p.CanAttack.Should().BeFalse();
        p.DefaultGreenAlert.Should().BeTrue();
        p.Fireball.Should().Be("fb");
        p.LifeSupportLoss.Should().Be(5f);
        p.Race.CrewYellowStatus.Should().Be(0.4f);
        p.Race.WeaponRed.Should().Be(2.5f);
        p.Race.RepairStrength.Should().Be(1.5f);
        r.Plan.ShieldDamageProtection.Should().Be(0.5f);
        r.Plan.SystemHitpointsBonus.Should().Be(2f);
        r.Plan.FormationSpacing.Should().Be(100f);
        r.Plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void ASystemWithNoHitPointsIsAbsent()
    {
        var r = OneShip(
            "enginesHitPoints = 20\r\nenginesHitPercent = 5\r\nenginesCrewLoss = 3\r\nenginesRepairTime = 10\r\n"
                + "sensorsHitPoints = 0\r\nsensorsHitPercent = 5\r\n"
        );
        var s = ProfileOf(r).Systems.Single();
        s.Name.Should().Be("Engines");
        s.HitPoints.Should().Be(20f);
        s.RepairTime.Should().Be(10f);
    }

    [TestMethod]
    public void ASystemReadsItsSparkTimeAndTargetHardpoints()
    {
        var r = OneShip(
            "enginesHitPoints = 20\r\nenginesSparkTime = 0.25\r\nenginesTargetHardpoints = \"hp01\" \"hp02\"\r\n"
        );
        var s = ProfileOf(r).Systems.Single();
        s.SparkTime.Should().Be(0.25f);
        s.TargetHardpoints.ToArray().Should().Equal(new[] { "hp01", "hp02" });
    }

    [TestMethod]
    public void ASystemWithoutSparkTimeSparksEveryHalfSecondAndWithoutTargetHardpointsAtNone()
    {
        var s = ProfileOf(OneShip("enginesHitPoints = 20\r\n")).Systems.Single();
        s.SparkTime.Should().Be(0.5f);
        s.TargetHardpoints.Count.Should().Be(0);
    }

    [TestMethod]
    public void AMissingRaceDefinitionIsReportedAndTakesStandInValues()
    {
        var (plan, units) = Plan(
            new[] { "s" },
            new[] { ("s", Ship), ("beam", Beam), ("beamo", BeamOrd) },
            ("RTS_CFG.h", Constants)
        );
        var race = plan.Profiles[units[0].Object].Race;
        race.WeaponRed.Should().Be(1f);
        var gap = plan.Reports.Single(g => g.Cause.Contains("race definition missing"));
        gap.Names.ToArray().Should().Equal(new[] { "federation" });
    }

    [TestMethod]
    public void ARaceDefinitionNamedOnlyByRacesOdfIsFoundByItsName()
    {
        // races.odf and fedx.odf are archive members: no scan of addon/*.odf reaches them
        var (plan, units) = Plan(
            new[] { "s" },
            new[] { ("s", Ship), ("beam", Beam), ("beamo", BeamOrd) },
            ("RTS_CFG.h", Constants),
            (
                "addon/races.zfs",
                Encoding.Latin1.GetString(
                    ZfsBuilder.Build(
                        0x9466279b,
                        ZfsBuilder.M("races.odf", "numberOfRaces = 1\r\nrace0 = \"fedx.odf\"\r\n"),
                        ZfsBuilder.M("fedx.odf", Race)
                    )
                )
            )
        );
        plan.Profiles[units[0].Object].Race.WeaponRed.Should().Be(2.5f);
        plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    public void ARaceFileThatCannotBeReadIsReportedAsUnreadableNotMissing()
    {
        // fed.odf is an archive member stored compressed: races.odf lists it, but reading it throws
        var archive = Encoding.Latin1.GetString(ZfsBuilder.Build(0, ZfsBuilder.M("fed.odf", Race, 2)));
        var (plan, _) = Plan(
            new[] { "s" },
            new[] { ("s", Ship), ("beam", Beam), ("beamo", BeamOrd) },
            ("RTS_CFG.h", Constants),
            ("addon/x.zfs", archive)
        );
        plan.Reports.Count(g => g.Cause.Contains("race definition missing")).Should().Be(0);
        var gap = plan.Reports.Single(g => g.Cause.Contains("race definition cannot be read"));
        gap.Names.ToArray().Should().Equal(new[] { "federation" });
    }

    [TestMethod]
    public void AMissingRacesOdfIsReportedOnce()
    {
        var (plan, _) = Plan(
            new[] { "s", "s" },
            new[] { ("s", Ship), ("fed", Race), ("beam", Beam), ("beamo", BeamOrd) },
            ("RTS_CFG.h", Constants),
            (NoRaces, "")
        );
        var gap = plan.Reports.Single(g => g.Cause.Contains("races.odf"));
        gap.Count.Should().Be(2);
        plan.Reports.Count(g => g.Cause.Contains("race definition missing")).Should().Be(0);
    }

    [TestMethod]
    public void AMissingGameConstantIsReportedAndTakesAStandIn()
    {
        var r = Plan(new[] { "s" }, new[] { ("s", Ship), ("fed", Race) }, ("RTS_CFG.h", "int OTHER = 1;\r\n"));
        r.Plan.ShieldDamageProtection.Should().Be(1f);
        r.Plan.SystemHitpointsBonus.Should().Be(0f);
        r.Plan.Reports.Count(g => g.Cause.Contains("game constant")).Should().Be(11); // the four TRANSPORTER_ values included
        r.Plan.FormationSpacing.Should().Be(40f);
        r.Plan.Transporter.Should().Be(TransporterValues.Stock);
    }

    [TestMethod]
    public void AFormationSpacingThatIsNoPositiveNumberTakesTheGamesDefaultAndIsReportedOnce()
    {
        foreach (var value in new[] { "0", "-5", "\"wide\"", "1e40", "1e999", "-1e999" })
        {
            var r = Plan(
                new[] { "s", "s" },
                new[] { ("s", Ship), ("fed", Race) },
                (
                    "RTS_CFG.h",
                    $"float SHIELD_DAMAGE_PROTECTION = 0.5;\r\nint SYSTEM_HITPOINTS_BONUS = 2;\r\nfloat FORMATION_SPACING = {value};\r\n"
                )
            );
            r.Plan.FormationSpacing.Should().Be(40f, value);
            r.Plan.Reports.Count(g => g.Cause.Contains("FORMATION_SPACING")).Should().Be(1, value);
        }
    }

    [TestMethod]
    public void AMissingGameConstantsFileTakesTheGamesFormationSpacing()
    {
        var r = Plan(new[] { "s" }, new[] { ("s", Ship), ("fed", Race) });
        r.Plan.FormationSpacing.Should().Be(40f);
    }

    [TestMethod]
    public void MaxPreventionRotationComesFromTheInstall()
    {
        var r = Plan(new[] { "s" }, new[] { ("s", Ship), ("fed", Race) }, ("RTS_CFG.h", Constants));
        r.Plan.MaxPreventionRotation.Should().Be(0.6f);
        r.Plan.Reports.Count(g => g.Cause.Contains("MAX_PREVENTION_ROTATION")).Should().Be(0);
    }

    [TestMethod]
    public void AMissingMaxPreventionRotationTakesTheGamesDefaultAndIsReportedOnce()
    {
        var r = Plan(
            new[] { "s", "s" },
            new[] { ("s", Ship), ("fed", Race) },
            ("RTS_CFG.h", ConstantsWithoutPrevention)
        );
        r.Plan.MaxPreventionRotation.Should().Be(0.4f);
        r.Plan.Reports.Count(g => g.Cause.Contains("game constant MAX_PREVENTION_ROTATION")).Should().Be(1);
    }

    // RTS_CFG.h with one of the three constants set to the given literal.
    // The declaration is a float one, so an overflowing literal parses as a float (an int declaration would fail the
    // integer reading and count as missing).
    static string ConstantsWith(string name, string value) =>
        Regex.Replace(Constants, $@"(?:int|float) {name} = [^;]+", $"float {name} = {value}");

    [TestMethod]
    public void AShieldProtectionBonusOrRotationThatIsNoFiniteNumberTakesItsStandInAndIsReportedOnce()
    {
        foreach (var value in new[] { "1e999", "-1e999", "1e39" })
        {
            foreach (
                var name in new[] { "SHIELD_DAMAGE_PROTECTION", "SYSTEM_HITPOINTS_BONUS", "MAX_PREVENTION_ROTATION" }
            )
            {
                var r = Plan(
                    new[] { "s", "s" },
                    new[] { ("s", Ship), ("fed", Race) },
                    ("RTS_CFG.h", ConstantsWith(name, value))
                );
                var label = $"{name} = {value}";
                r.Plan.ShieldDamageProtection.Should().Be(name == "SHIELD_DAMAGE_PROTECTION" ? 1f : 0.5f, label);
                r.Plan.SystemHitpointsBonus.Should().Be(name == "SYSTEM_HITPOINTS_BONUS" ? 0f : 2f, label);
                r.Plan.MaxPreventionRotation.Should().Be(name == "MAX_PREVENTION_ROTATION" ? 0.4f : 0.6f, label);
                r.Plan.Reports.Count(g => g.Cause.Contains(name)).Should().Be(1, label);
                r.Plan.Reports.Count(g => g.Cause.Contains("game constant")).Should().Be(1, label);
                r.Plan.Reports.Single(g => g.Cause.Contains(name))
                    .Cause.Contains("is no finite number")
                    .Should()
                    .BeTrue(label);
            }
        }
    }

    // A non-finite constant is worded alike whichever reader takes it; a missing one keeps "missing or no number".
    [TestMethod]
    [DataRow("COLLISION_SAFETY_MARGIN", "1e999")]
    [DataRow("TRANSPORTER_RANGE", "-1e999")]
    [DataRow("TRANSPORTER_DELAY", "1e39")]
    public void AnAvoidanceOrTransporterConstantThatIsNoFiniteNumberIsReportedOnceAsNoFiniteNumber(
        string name,
        string value
    )
    {
        var r = Plan(
            new[] { "s", "s" },
            new[] { ("s", Ship), ("fed", Race) },
            ("RTS_CFG.h", ConstantsWith(name, value))
        );
        var gap = r.Plan.Reports.Single(g => g.Cause.Contains(name));
        gap.Cause.Should().Contain($"game constant {name} is no finite number");
    }

    [TestMethod]
    public void TheAvoidanceKeysComeFromTheInstall()
    {
        var r = Plan(new[] { "s" }, new[] { ("s", Ship), ("fed", Race) }, ("RTS_CFG.h", Constants));
        r.Plan.Avoidance.Should().Be(new AvoidanceKeys(false, 1.4f, 1.2f));
        r.Plan.Reports.Count(g => g.Cause.Contains("OBSTACLE_AVOIDANCE")).Should().Be(0);
    }

    [TestMethod]
    public void AMissingAvoidanceKeyTakesTheGamesDefaultAndIsReportedOnce()
    {
        var r = Plan(
            new[] { "s", "s" },
            new[] { ("s", Ship), ("fed", Race) },
            ("RTS_CFG.h", "#include \"ART_CFG.h\"\r\nfloat COLLISION_LOOK_AHEAD_TIME = 2.0;\r\n")
        );
        // the game's statics: on, 4.0, 1.5 (0x5fbc30, 0x5fbc34, 0x5fbc38); the key the file sets is the file's
        r.Plan.Avoidance.Should().Be(new AvoidanceKeys(true, 2f, 1.5f));
        r.Plan.Reports.Count(g => g.Cause.Contains("game constant OBSTACLE_AVOIDANCE")).Should().Be(1);
        r.Plan.Reports.Count(g => g.Cause.Contains("game constant COLLISION_SAFETY_MARGIN")).Should().Be(1);
        r.Plan.Reports.Count(g => g.Cause.Contains("game constant COLLISION_LOOK_AHEAD_TIME")).Should().Be(0);
    }

    [TestMethod]
    public void AMissingGameConstantsFileIsReportedOnce()
    {
        var r = Plan(new[] { "s" }, new[] { ("s", Ship), ("fed", Race) });
        r.Plan.Reports.Count(g => g.Cause.Contains("RTS_CFG.h")).Should().Be(1);
    }

    [TestMethod]
    public void AMissingMaximumCrewDefaultsToTheCrewCost()
    {
        // 0x4601d7: the class's maximumCrew defaults to its crewCost
        var odf = Ship.Replace("maximumCrew = 120\r\n", "");
        var r = Plan(new[] { "s" }, new[] { ("s", odf), ("fed", Race) }, ("RTS_CFG.h", Constants));
        var p = ProfileOf(r);
        p.DefinedMaximumCrew.Should().Be(100f);
        r.Plan.Reports.Any(g => g.Cause.Contains("maximumCrew")).Should().BeFalse();
    }

    [TestMethod]
    public void AMissingMaximumCrewAndACrewCostOfZeroDefinesNoMaximumCrew()
    {
        var odf = Ship.Replace("maximumCrew = 120\r\n", "").Replace("crewCost = 100", "crewCost = 0");
        var p = ProfileOf(Plan(new[] { "s" }, new[] { ("s", odf), ("fed", Race) }, ("RTS_CFG.h", Constants)));
        p.DefinedMaximumCrew.Should().Be(0f);
    }

    [TestMethod]
    public void ANegativeMaximumCrewDefinesNoMaximumCrew()
    {
        var p = ProfileOf(
            Plan(new[] { "s" }, new[] { ("s", Ship + "maximumCrew = -5\r\n"), ("fed", Race) }, ("RTS_CFG.h", Constants))
        );
        p.DefinedMaximumCrew.Should().Be(0f);
    }

    [TestMethod]
    public void AMaximumCrewOfZeroTakesAPositiveStandIn()
    {
        var r = Plan(
            new[] { "s" },
            new[] { ("s", Ship + "maximumCrew = 0\r\n"), ("fed", Race) },
            ("RTS_CFG.h", Constants)
        );
        var p = ProfileOf(r);
        p.MaximumCrew.Should().Be(100f);
        p.DefinedMaximumCrew.Should().Be(0f);
        r.Plan.Reports.Any(g => g.Cause.Contains("maximumCrew")).Should().BeTrue();
    }

    [TestMethod]
    [DataRow("maxHealth")]
    [DataRow("shieldRate")]
    [DataRow("crewCost")]
    public void AMissingShieldOrCrewValueIsReportedAndIsANumber(string key)
    {
        var odf = string.Join(
            "\r\n",
            Ship.Split("\r\n").Where(l => !l.StartsWith(key + " ", StringComparison.Ordinal))
        );
        var r = Plan(new[] { "s" }, new[] { ("s", odf), ("fed", Race) }, ("RTS_CFG.h", Constants));
        var p = ProfileOf(r);
        p.MaxHealth.Should().Be(key == "maxHealth" ? 0f : 900f);
        p.ShieldRate.Should().Be(key == "shieldRate" ? 0f : 5f);
        p.CrewCost.Should().Be(key == "crewCost" ? 1f : 100f);
        r.Plan.Reports.Any(g => g.Cause.StartsWith(key + " missing")).Should().BeTrue();
    }

    [TestMethod]
    public void AGapOfOneClassCountsEachUnitOfIt()
    {
        var odf = Ship.Replace("crewCost = 100\r\n", "");
        var r = Plan(new[] { "s", "s" }, new[] { ("s", odf), ("fed", Race) }, ("RTS_CFG.h", Constants));
        r.Plan.Reports.Single(g => g.Cause.StartsWith("crewCost missing")).Count.Should().Be(2);
    }

    // The map holds two objects of the same class, team, position, and label.
    [TestMethod]
    public void TwoIdenticalUnitsGetAProfileEach()
    {
        var r = Plan(
            new[] { "s", "s" },
            new[] { ("s", Ship), ("fed", Race), ("beam", Beam), ("beamo", BeamOrd) },
            ("RTS_CFG.h", Constants)
        );
        r.Units.Length.Should().Be(2);
        r.Units[1].Object.Should().NotBeSameAs(r.Units[0].Object);
        r.Plan.Profiles.Count.Should().Be(2);
        r.Units.All(u => r.Plan.Profiles.ContainsKey(u.Object)).Should().BeTrue();
    }

    // The debris limits: ART_CFG.h reached through RTS_CFG.h's #include (the game's compiled defaults where it lacks one).
    DebrisLimits DebrisOf(params (string Path, string Content)[] loose) =>
        Plan(new[] { "s" }, new[] { ("s", Ship), ("fed", Race) }, loose).Plan.Debris;

    [TestMethod]
    public void TheDebrisLimitsComeFromTheArtConfigurationTheGameConstantsInclude()
    {
        var limits = DebrisOf(("RTS_CFG.h", Constants), ("ART_CFG.h", ArtConstants));
        limits.MaxChunks.Should().Be(1500);
        limits.Density.Should().Be(0.8f);
        limits.MaxLifetime.Should().Be(2.75f);
        limits.MaxAngularVelocity.Should().Be(5f);
        limits.MaxVelocity.Should().Be(70f);
    }

    [TestMethod]
    public void AMissingArtConfigurationTakesTheCompiledDefaultsAndIsReportedOnce()
    {
        using var log = new CapturedLog();
        var r = Plan(new[] { "s", "s" }, new[] { ("s", Ship), ("fed", Race) }, ("RTS_CFG.h", Constants), (NoArt, ""));
        r.Plan.Debris.Should().Be(DebrisLimits.Default);
        r.Plan.Reports.Count(g => g.Cause.StartsWith("ART_CFG.h missing")).Should().Be(1);
        log.Lines.Count(l => l.Contains(" WARN combat: ") && l.Contains("ART_CFG.h")).Should().Be(1, log.Text);
    }

    [TestMethod]
    public void GameConstantsThatIncludeNoArtConfigurationTakeTheCompiledDefaultsAndReportIt()
    {
        var r = Plan(
            new[] { "s" },
            new[] { ("s", Ship), ("fed", Race) },
            ("RTS_CFG.h", "float SHIELD_DAMAGE_PROTECTION = 0.5;\r\n")
        );
        r.Plan.Debris.Should().Be(DebrisLimits.Default);
        r.Plan.Reports.Count(g => g.Cause.StartsWith("ART_CFG.h missing")).Should().Be(1);
    }

    [TestMethod]
    public void AnUnreadableArtConfigurationIsOneErrorAndTakesTheCompiledDefaults()
    {
        using var log = new CapturedLog();
        var r = Plan(
            new[] { "s" },
            new[] { ("s", Ship), ("fed", Race) },
            ("RTS_CFG.h", Constants),
            ("addon/a.zfs", Unreadable("ART_CFG.h", ArtConstants))
        );
        r.Plan.Debris.Should().Be(DebrisLimits.Default);
        log.Lines.Count(l => l.Contains(" ERROR combat: ART_CFG.h: ")).Should().Be(1, log.Text);
        r.Plan.Reports.Any(g => g.Cause.StartsWith("ART_CFG.h cannot be read")).Should().BeTrue();
    }

    [TestMethod]
    public void AMissingDebrisKeyAloneTakesItsDefaultAndTheRestAreRead()
    {
        var r = Plan(
            new[] { "s" },
            new[] { ("s", Ship), ("fed", Race) },
            ("RTS_CFG.h", Constants),
            ("ART_CFG.h", "float ST3D_CHUNK_DENSITY = 0.5;\r\n")
        );
        r.Plan.Debris.Density.Should().Be(0.5f);
        r.Plan.Debris.MaxLifetime.Should().Be(3f);
        r.Plan.Debris.MaxChunks.Should().Be(3000);
        r.Plan.Reports.Count(g => g.Cause.Contains("ST3D_CHUNK_MAX_LIFETIME")).Should().Be(1);
        r.Plan.Reports.Count(g => g.Cause.Contains("ST3D_CHUNK_DENSITY")).Should().Be(0);
    }

    // The test's ART_CFG.h with one limit's value replaced.
    static string ArtWith(string key, string value) =>
        string.Concat(
            ArtConstants
                .Split("\r\n", StringSplitOptions.RemoveEmptyEntries)
                .Select(l => (l.Contains($" {key} = ") ? $"{l[..l.IndexOf('=')]}= {value};" : l) + "\r\n")
        );

    // A literal the header can hold that is infinite as the float a limit is read into: 1e39 and its 40-digit integer
    // (a NaN or an infinity is no literal of the header, so it reads as no number).
    [TestMethod]
    [DataRow("ST3D_CHUNK_MANAGER_MAX_CHUNKS", "1000000000000000000000000000000000000000")]
    [DataRow("ST3D_CHUNK_DENSITY", "1e39")]
    [DataRow("ST3D_CHUNK_DENSITY", "-1e39")]
    [DataRow("ST3D_CHUNK_MAX_LIFETIME", "1e39")]
    [DataRow("ST3D_CHUNK_MAX_ANGULAR_VELOCITY", "-1e39")]
    [DataRow("ST3D_CHUNK_MAX_VELOCITY", "1e39")]
    public void ADebrisLimitThatIsNoFiniteNumberTakesItsDefaultAndIsReportedOnce(string key, string value)
    {
        var r = Plan(
            new[] { "s" },
            new[] { ("s", Ship), ("fed", Race) },
            ("RTS_CFG.h", Constants),
            ("ART_CFG.h", ArtWith(key, value))
        );
        var expected = DebrisLimits.Default with
        {
            MaxChunks = 1500,
            Density = 0.8f,
            MaxLifetime = 2.75f,
            MaxAngularVelocity = 5f,
            MaxVelocity = 70f,
        };
        expected = key switch
        {
            "ST3D_CHUNK_MANAGER_MAX_CHUNKS" => expected with { MaxChunks = DebrisLimits.Default.MaxChunks },
            "ST3D_CHUNK_DENSITY" => expected with { Density = DebrisLimits.Default.Density },
            "ST3D_CHUNK_MAX_LIFETIME" => expected with { MaxLifetime = DebrisLimits.Default.MaxLifetime },
            "ST3D_CHUNK_MAX_ANGULAR_VELOCITY" => expected with
            {
                MaxAngularVelocity = DebrisLimits.Default.MaxAngularVelocity,
            },
            _ => expected with { MaxVelocity = DebrisLimits.Default.MaxVelocity },
        };
        r.Plan.Debris.Should().Be(expected);
        r.Plan.Reports.Single(g => g.Cause.Contains(key))
            .Cause.Should()
            .Contain($"game constant {key} is no finite number");
    }

    // 3000000000 is above int's range, which the cap is held in.
    [TestMethod]
    [DataRow("10001")]
    [DataRow("3000000000")]
    public void ADebrisCapAboveTheMostIsReportedOnceAndTakesTheMost(string value)
    {
        var r = Plan(
            new[] { "s" },
            new[] { ("s", Ship), ("fed", Race) },
            ("RTS_CFG.h", Constants),
            ("ART_CFG.h", ArtWith("ST3D_CHUNK_MANAGER_MAX_CHUNKS", value))
        );
        r.Plan.Debris.MaxChunks.Should().Be(DebrisLimits.MostChunks);
        r.Plan.Reports.Count(g => g.Cause.Contains("ST3D_CHUNK_MANAGER_MAX_CHUNKS")).Should().Be(1);
    }

    [TestMethod]
    public void ADebrisDensityAboveTheMostIsReportedOnceAndTakesTheMost()
    {
        var r = Plan(
            new[] { "s" },
            new[] { ("s", Ship), ("fed", Race) },
            ("RTS_CFG.h", Constants),
            ("ART_CFG.h", ArtWith("ST3D_CHUNK_DENSITY", "16777216.0"))
        );
        r.Plan.Debris.Density.Should().Be(DebrisLimits.MostDensity);
        r.Plan.Reports.Count(g => g.Cause.Contains("ST3D_CHUNK_DENSITY")).Should().Be(1);
    }

    // RTS_CFG.h with the line declaring `name` replaced by `line` (empty: the constant is missing).
    static string ConstantsLine(string name, string line) =>
        Regex.Replace(Constants, $@"(?:int|float) {name} = [^;]+;\r\n", line.Length == 0 ? "" : line + "\r\n");

    (CombatPlan Plan, SelectableUnit[] Units) WithConstants(string constants) =>
        Plan(new[] { "s", "s" }, new[] { ("s", Ship), ("fed", Race) }, ("RTS_CFG.h", constants));

    [TestMethod]
    public void ADefinitionValueThatIsNoNumberNoWholeNumberOrNoSingleValueIsReportedOnceAndTheDefinitionIsUsed()
    {
        var ship = Ship.Replace("maxHealth = 900", "maxHealth = lots") + "canAttack = 1.5\r\nfireball = a b\r\n";
        var r = Plan(
            new[] { "s" },
            new[] { ("s", ship), ("fed", Race), ("beam", Beam), ("beamo", BeamOrd) },
            ("RTS_CFG.h", Constants)
        );
        r.Plan.Reports.Select(g => g.Cause)
            .Order()
            .ToArray()
            .Should()
            .Equal(
                new[]
                {
                    "canAttack is no whole number, stand-in True used",
                    "fireball is no single value, left out",
                    "maxHealth is no number, stand-in 0 used",
                }
            );
        r.Plan.Reports.All(g => g.Count == 1).Should().BeTrue();
        var profile = ProfileOf(r);
        ((profile.MaxHealth, profile.CrewCost, profile.MaximumCrew)).Should().Be((0f, 100f, 120f));
        profile.Race.BoardingStrength.Should().Be(1.5f);
    }

    static readonly string[] AvoidanceAndTransporterKeys =
    {
        "OBSTACLE_AVOIDANCE",
        "COLLISION_LOOK_AHEAD_TIME",
        "COLLISION_SAFETY_MARGIN",
        "TRANSPORTER_RANGE",
        "TRANSPORTER_DELAY",
        "TRANSPORTER_ACTION_DELAY",
        "TRANSPORTER_MAX",
    };

    // the plan's value of one of the keys and the game default it takes where the key gives none
    static (object Actual, object Expected) KeyValueAndDefault(CombatPlan plan, string name) =>
        name switch
        {
            "OBSTACLE_AVOIDANCE" => (plan.Avoidance.Enabled, AvoidanceKeys.Game.Enabled),
            "COLLISION_LOOK_AHEAD_TIME" => (plan.Avoidance.LookAheadTime, AvoidanceKeys.Game.LookAheadTime),
            "COLLISION_SAFETY_MARGIN" => (plan.Avoidance.SafetyMargin, AvoidanceKeys.Game.SafetyMargin),
            "TRANSPORTER_RANGE" => (plan.Transporter.Range, TransporterValues.Stock.Range),
            "TRANSPORTER_DELAY" => (plan.Transporter.Delay, TransporterValues.Stock.Delay),
            "TRANSPORTER_ACTION_DELAY" => (plan.Transporter.ActionDelay, TransporterValues.Stock.ActionDelay),
            "TRANSPORTER_MAX" => (plan.Transporter.Max, TransporterValues.Stock.Max),
            _ => throw new ArgumentException(name),
        };

    [TestMethod]
    public void AnAvoidanceOrTransporterKeyThatIsMissingOrTextTakesItsStandInAndIsReportedOnceAsMissingOrNoNumber()
    {
        foreach (var name in AvoidanceAndTransporterKeys)
        {
            foreach (var line in new[] { "", $"#define {name} \"text\"" })
            {
                var r = WithConstants(ConstantsLine(name, line));
                var label = $"{name}: {line}";
                var gap = r.Plan.Reports.Single(g => g.Cause.Contains("game constant"));
                gap.Cause.Should().Contain($"game constant {name} missing or no number", label);
                gap.Count.Should().Be(1, label);
                var (actual, expected) = KeyValueAndDefault(r.Plan, name);
                actual.Should().Be(expected, label);
            }
        }

        var all = Constants;
        foreach (var name in AvoidanceAndTransporterKeys)
        {
            all = Regex.Replace(all, $@"(?:int|float) {name} = [^;]+;\r\n", "");
        }

        var none = WithConstants(all).Plan;
        none.Avoidance.Should().Be(AvoidanceKeys.Game);
        none.Transporter.Should().Be(TransporterValues.Stock);
    }

    [TestMethod]
    public void AnAvoidanceOrTransporterKeyThatOverflowsAFloatIsReportedOnceAsNoFiniteNumberAndTakesItsStandIn()
    {
        foreach (var name in AvoidanceAndTransporterKeys)
        {
            var r = WithConstants(ConstantsLine(name, $"float {name} = 1e39;"));
            var gap = r.Plan.Reports.Single(g => g.Cause.Contains("game constant"));
            gap.Cause.Should().Contain($"game constant {name} is no finite number", name);
            gap.Count.Should().Be(1, name);
            var (actual, expected) = KeyValueAndDefault(r.Plan, name);
            actual.Should().Be(expected, name);
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("#define cfgMaxCrew \"many\"")]
    [DataRow("#define cfgMaxCrew 1e400")]
    public void ACrewPoolCapThatIsMissingTextOrNotFiniteTakesTheDefaultWithoutAGap(string line)
    {
        var r = WithConstants(ConstantsLine("cfgMaxCrew", line));
        r.Plan.CrewPoolCap.Should().Be(CombatWorld.DefaultCrewPoolCap);
        r.Plan.Reports.Count.Should().Be(0);
    }

    [TestMethod]
    [DataRow("int TRANSPORTER_MAX = 99999999999;")]
    [DataRow("int TRANSPORTER_MAX = 2147483647;")]
    [DataRow("float TRANSPORTER_MAX = 1e10;")]
    [DataRow("#define TRANSPORTER_MAX -1e10")]
    public void ATransporterMaxOutsideTheWholeNumberRangeTakesTheStockValueAndIsReportedOnce(string line)
    {
        var r = WithConstants(ConstantsLine("TRANSPORTER_MAX", line));
        r.Plan.Transporter.Max.Should().Be(5, line);
        var gap = r.Plan.Reports.Single();
        gap.Cause.Should().Be("game constant TRANSPORTER_MAX is no whole number in range, stand-in 5 used", line);
        gap.Count.Should().Be(1, line);
    }

    [TestMethod]
    public void ATransporterMaxThatIsNoFiniteNumberGetsOnlyTheNoFiniteNumberGap()
    {
        var r = WithConstants(ConstantsLine("TRANSPORTER_MAX", "#define TRANSPORTER_MAX 1e400"));
        r.Plan.Transporter.Max.Should().Be(5);
        var gap = r.Plan.Reports.Single();
        gap.Cause.Should().Contain("game constant TRANSPORTER_MAX is no finite number");
    }

    [TestMethod]
    [DataRow("int TRANSPORTER_MAX = 2147483520;", 2147483520)]
    [DataRow("float TRANSPORTER_MAX = 7.9;", 7)]
    public void ATransporterMaxInTheWholeNumberRangeIsReadAndTruncated(string line, int expected)
    {
        var r = WithConstants(ConstantsLine("TRANSPORTER_MAX", line));
        r.Plan.Transporter.Max.Should().Be(expected, line);
        r.Plan.Reports.Count.Should().Be(0, line);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASpecialWeaponButtonSlotBeyondTheWholeNumberRangeTakesSlotZeroAndIsReported(bool assimilator)
    {
        var weapon = HoldWeapon.Replace("buttonSlot = 4", "buttonSlot = 1e10");
        var r = assimilator
            ? OneShip(
                "weapon1 = \"hold\"\r\n",
                ("hold", weapon.Replace("holdo", "assimo")),
                (
                    "assimo",
                    "classLabel = \"borgbore\"\r\nspecialEnergyCost = 8\r\nspecialValue = 5\r\nattackRange = 400\r\n"
                )
            )
            : OneShip("weapon1 = \"hold\"\r\n", ("hold", weapon), ("holdo", HoldOrd));
        ProfileOf(r).SpecialWeapons.Single().Slot.Should().Be(0);
        var gap = r.Plan.Reports.Single();
        gap.Cause.Should().Be("buttonSlot is no whole number in range, stand-in 0 used");
        gap.Names.ToArray().Should().Equal(new[] { "hold" });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASpecialWeaponButtonSlotWithAFractionTakesSlotZeroAndIsReported(bool assimilator)
    {
        var weapon = HoldWeapon.Replace("buttonSlot = 4", "buttonSlot = 2.5");
        var r = assimilator
            ? OneShip(
                "weapon1 = \"hold\"\r\n",
                ("hold", weapon.Replace("holdo", "assimo")),
                (
                    "assimo",
                    "classLabel = \"borgbore\"\r\nspecialEnergyCost = 8\r\nspecialValue = 5\r\nattackRange = 400\r\n"
                )
            )
            : OneShip("weapon1 = \"hold\"\r\n", ("hold", weapon), ("holdo", HoldOrd));
        ProfileOf(r).SpecialWeapons.Single().Slot.Should().Be(0);
        var gap = r.Plan.Reports.Single();
        gap.Cause.Should().Be("buttonSlot is no whole number, stand-in 0 used");
        gap.Names.ToArray().Should().Equal(new[] { "hold" });
    }

    [TestMethod]
    public void AWeaponWithoutAClassLabelOrAnOrdNameIsReportedAndLeftOutAndTheOtherWeaponStays()
    {
        var r = OneShip(
            "weapon1 = \"nolabel\"\r\nweaponHardpoints1 = \"a\"\r\nweapon2 = \"noord\"\r\nweaponHardpoints2 = \"b\"\r\n"
                + "weapon3 = \"beam\"\r\nweaponHardpoints3 = \"c\"\r\n",
            ("nolabel", Beam.Replace("classLabel = \"cannon\"\r\n", "")),
            ("noord", Beam.Replace("ordName = \"beamo\"\r\n", ""))
        );
        ProfileOf(r).Weapons.Single().Slot.Should().Be(3);
        var label = r.Plan.Reports.Single(g => g.Cause == "classLabel missing, weapon left out");
        label.Names.ToArray().Should().Equal(new[] { "nolabel" });
        var ord = r.Plan.Reports.Single(g => g.Cause == "ordName missing, weapon left out");
        ord.Names.ToArray().Should().Equal(new[] { "noord" });
    }

    [TestMethod]
    public void AUnitWithoutARaceIsReportedAndTakesTheStandInRaceValues()
    {
        var r = Plan(
            new[] { "s" },
            new[] { ("s", Ship.Replace("race = \"federation\"\r\n", "")), ("fed", Race) },
            ("RTS_CFG.h", Constants)
        );
        var gap = r.Plan.Reports.Single();
        gap.Cause.Should().Be("race missing, stand-in race values used");
        gap.Names.ToArray().Should().Equal(new[] { "s" });
        ((ProfileOf(r).Race.CrewYellowStatus, ProfileOf(r).Race.CrewRedStatus, ProfileOf(r).Race.BoardingStrength))
            .Should()
            .Be((0.5f, 0.25f, 1f));
    }
}
