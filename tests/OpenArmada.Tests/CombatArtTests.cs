using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Formats;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;
using static OpenArmada.Tests.SodBytes;

namespace OpenArmada.Tests;

// The art of a fight resolved from an install built in code (INV-0001): shot sprites, fire sounds,
// explosions, and hardpoints, and the gaps found on the way.
[TestClass]
public class CombatArtTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    const string Sprites =
        "sprite_table\n@reference=128\n@tmaterial=additive\n@animation flip\noffset 4 0.5 step\n@auto=column\n@keyframes\n"
        + "phaser tex 0 0 128 21\ntorp tex2 0 0 32 32 @anim=flip\nexplosion1 tex3 0 0 32 32\n";
    const string Explosion = "explSound = \"boom.wav\"\r\ndbName = \"xplode\"\r\nlength = 3.5\r\n";

    static string Latin1(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    static string Model(params string[] nodes) =>
        Latin1(
            new SodBytes(1.8f)
                .Lighting(("lit", 1f, 1))
                .Nodes(nodes.Select(n => new NodeSpec { Name = n, Parent = n == "root" ? "" : "root" }).ToArray())
                .End()
        );

    // An install with the sprite table, a fire sound, an explosion, and a ship model with a root and hp01.
    GameFileSystem Install(params (string Path, string Content)[] more) =>
        new(
            temp.MakeInstall(
                new[]
                {
                    ("Sprites/weapon.spr", Sprites),
                    ("addon/ph.wav", "x"), // a bare name resolves through the override layer
                    ("addon/boom.wav", "x"),
                    ("addon/xfb.odf", Explosion),
                    ("SOD/xplode.sod", Model("root")),
                    ("SOD/ship.sod", Model("root", "hp01")),
                    ("SOD/xshldx01.sod", Model("root")),
                }
                    .Concat(more)
                    .ToArray()
            )
        );

    static WeaponProfile Armed(string sprite, string sound, params string[] hardpoints) =>
        Weapon() with
        {
            Hardpoints = hardpoints,
            FireSound = sound,
            Ordnance = Beam() with { Sprite = sprite },
        };

    static (PlacedObject Unit, CombatProfile Profile) Unit(WeaponProfile weapon, string fireball = "xfb") =>
        (Placed("ship", 1, 0) with { Model = "ship" }, Profile(new[] { weapon }) with { Fireball = fireball });

    static (PlacedObject Unit, CombatProfile Profile) WithOrdnance(OrdnanceProfile ordnance, bool generator = false)
    {
        var unit = Unit(Armed("phaser", "ph.wav", "hp01") with { Ordnance = ordnance with { Sprite = "phaser" } });

        return generator ? (unit.Unit, unit.Profile with { Systems = [Sys(SystemNames.ShieldGenerator)] }) : unit;
    }

    [TestMethod]
    public void ShieldGeometryTheInstallHoldsIsListedOnce()
    {
        var art = CombatArt.Build(
            Install(),
            new[] { WithOrdnance(Beam(label: "photontorpedo")), WithOrdnance(Beam(label: "photontorpedo")) }
        );

        CollectionAssert.AreEqual(new[] { "xshldx01" }, art.ShieldGeometries.ToArray());
        Assert.AreEqual(0, art.Reports.Count);
    }

    [TestMethod]
    public void ShieldGeometryOfOrdnanceThatIgnoresShieldsIsNeitherListedNorReported()
    {
        var art = CombatArt.Build(Install(), new[] { WithOrdnance(Beam(shieldGeometry: "xnone", ignoreShield: true)) });

        Assert.AreEqual(0, art.ShieldGeometries.Count());
        Assert.AreEqual(0, art.Reports.Count);
    }

    [TestMethod]
    public void ShieldGeometryOutsideTheTableIsOneGapPerNameCountedPerUseAndNotListed()
    {
        var art = CombatArt.Build(
            Install(),
            new[] { WithOrdnance(Beam(shieldGeometry: "xnone")), WithOrdnance(Beam(shieldGeometry: "xnone")) }
        );

        Assert.AreEqual(0, art.ShieldGeometries.Count());
        var gap = art.Reports.Single();
        CollectionAssert.AreEqual(new[] { "xnone" }, gap.Names.ToArray());
        Assert.AreEqual(2, gap.Count);
    }

    // wshldadd is in the game's shield table; the test install holds no wshldadd.sod.
    [TestMethod]
    public void ShieldGeometryInTheTableWhoseSodTheInstallLacksIsTheMissingFromTheInstallGapAndNotListed()
    {
        var art = CombatArt.Build(
            Install(),
            new[] { WithOrdnance(Beam(shieldGeometry: "wshldadd")), WithOrdnance(Beam(shieldGeometry: "wshldadd")) }
        );

        CollectionAssert.DoesNotContain(art.ShieldGeometries.ToArray(), "wshldadd");
        var gap = art.Reports.Single();
        StringAssert.Contains(gap.Cause, "shield geometry missing from the install");
        CollectionAssert.AreEqual(new[] { "wshldadd" }, gap.Names.ToArray());
        Assert.AreEqual(2, gap.Count);
    }

    [TestMethod]
    public void ShieldGeometryOutsideTheTableIsTheNotAShieldGeometryGapEvenWhereTheInstallHoldsItsSod()
    {
        var art = CombatArt.Build(
            Install(("SOD/xnone.sod", Model("root"))),
            new[] { WithOrdnance(Beam(shieldGeometry: "xnone")) }
        );

        Assert.AreEqual(0, art.ShieldGeometries.Count());
        var gap = art.Reports.Single();
        StringAssert.Contains(gap.Cause, "names no model of the game's shield table");
        CollectionAssert.AreEqual(new[] { "xnone" }, gap.Names.ToArray());
    }

    [TestMethod]
    public void ShieldDownOverlayModelIsListedForAUnitWithAShieldGenerator()
    {
        var art = CombatArt.Build(Install(("SOD/xshlddie.sod", Model("root"))), new[] { WithOrdnance(Beam(), true) });

        Assert.AreEqual("xshlddie", art.ShieldDownModel);
        Assert.AreEqual(0, art.Reports.Count);
    }

    [TestMethod]
    public void ShieldDownOverlayModelTheInstallLacksIsOneGapAndNull()
    {
        var art = CombatArt.Build(Install(), new[] { WithOrdnance(Beam(), true), WithOrdnance(Beam(), true) });

        Assert.IsNull(art.ShieldDownModel);
        CollectionAssert.AreEqual(new[] { "xshlddie" }, art.Reports.Single().Names.ToArray());
    }

    [TestMethod]
    public void NoShieldDownOverlayModelIsNeededWithoutAShieldGenerator() =>
        Assert.IsNull(CombatArt.Build(Install(), new[] { WithOrdnance(Beam()) }).ShieldDownModel);

    [TestMethod]
    public void HullHitSpriteMissingFromTheTablesIsAGapForABeam()
    {
        var files = new GameFileSystem(
            temp.MakeInstall(
                ("Sprites/weapon.spr", Sprites.Replace("explosion1 tex3 0 0 32 32\n", "")),
                ("SOD/xshldx01.sod", Model("root")),
                ("SOD/ship.sod", Model("root", "hp01")),
                ("addon/xfb.odf", Explosion),
                ("SOD/xplode.sod", Model("root")),
                ("addon/boom.wav", "x"),
                ("addon/ph.wav", "x")
            )
        );

        var art = CombatArt.Build(files, new[] { WithOrdnance(Beam()) });

        Assert.IsNull(art.Sprite(HullHitSprite.SpriteName));
        CollectionAssert.AreEqual(new[] { "explosion1" }, art.Reports.Single().Names.ToArray());
    }

    [TestMethod]
    public void HullHitSpriteIsResolvedForABeam() =>
        Assert.IsNotNull(CombatArt.Build(Install(), new[] { WithOrdnance(Beam()) }).Sprite(HullHitSprite.SpriteName));

    [TestMethod]
    public void SpriteHasItsBlendAndItsFlipbookFrames()
    {
        var art = CombatArt.Build(Install(), new[] { Unit(Armed("torp", "ph.wav", "hp01")) });
        var sprite = art.Sprite("torp")!;
        Assert.AreEqual("additive", sprite.Sprite.Material);
        Assert.AreEqual(4, sprite.Frames.Count);
        Assert.AreEqual(0.125, sprite.FrameSeconds, 1e-9);
        Assert.AreEqual(0, art.Reports.Count);
    }

    // The shot draws the frame for its age, as it did before sprite nodes shared SpriteArt.
    [TestMethod]
    public void ShotFlipbookShowsTheFrameForTheShotsAgeAndLoops()
    {
        var art = CombatArt.Build(Install(), new[] { Unit(Armed("torp", "ph.wav", "hp01")) });
        var torp = art.Sprite("torp")!; // four frames of 0.125 s
        CollectionAssert.AreEqual(
            new[] { torp.Frames[0], torp.Frames[1], torp.Frames[3], torp.Frames[0], torp.Frames[2] },
            new[] { 0, 0.13, 0.4, 0.5, 0.8 }.Select(torp.FrameAt).ToArray()
        );
    }

    [TestMethod]
    public void SpriteMissingFromTheTablesIsOneGapWithItsNameAndCount()
    {
        var a = Unit(Armed("nosuch", "ph.wav", "hp01"));
        var b = Unit(Armed("nosuch", "ph.wav", "hp01"));
        var art = CombatArt.Build(Install(), new[] { a, b });
        Assert.IsNull(art.Sprite("nosuch"));
        var gap = art.Reports.Single();
        CollectionAssert.AreEqual(new[] { "nosuch" }, gap.Names.ToArray());
        Assert.AreEqual(2, gap.Count);
    }

    [TestMethod]
    public void OrdnanceWithoutASpriteNameIsAGapNamingItsWeapon() =>
        CollectionAssert.AreEqual(
            new[] { "w" },
            CombatArt.Build(Install(), new[] { Unit(Armed("", "ph.wav", "hp01")) }).Reports.Single().Names.ToArray()
        );

    [TestMethod]
    public void FireSoundTheInstallLacksIsOneGapAndNotListed()
    {
        var art = CombatArt.Build(Install(), new[] { Unit(Armed("phaser", "gone.wav", "hp01")) });
        CollectionAssert.DoesNotContain(art.Sounds.ToArray(), "gone.wav");
        CollectionAssert.AreEqual(new[] { "gone.wav" }, art.Reports.Single().Names.ToArray());
    }

    static SpecialWeaponProfile Special(string sound, string geometry, params string[] hardpoints) =>
        new()
        {
            Name = "gholdbm",
            Slot = 4,
            Range = 300,
            EnergyCost = 50,
            TargetRange = 300,
            LifeSpan = 30,
            BoardingSize = 20,
            BoardingInterval = 1,
            BoardingDelay = 1,
            Hardpoints = hardpoints,
            FireSound = sound,
            Geometry = geometry,
        };

    static (PlacedObject Unit, CombatProfile Profile) Caster(SpecialWeaponProfile weapon) =>
        (Placed("ship", 1, 0) with { Model = "ship" }, Profile() with { Fireball = "xfb", SpecialWeapons = [weapon] });

    [TestMethod]
    public void ASpecialWeaponsFireSoundAndBeamModelAreListedWithoutTheSodSuffix()
    {
        var art = CombatArt.Build(
            Install(("addon/swbhb.wav", "x"), ("SOD/wholdbm.sod", Model("root"))),
            new[] { Caster(Special("swbhb.wav", "wholdbm.sod", "hp01")) }
        );
        CollectionAssert.Contains(art.Sounds.ToArray(), "swbhb.wav");
        CollectionAssert.AreEqual(new[] { "wholdbm" }, art.BeamModels.ToArray());
        Assert.AreEqual(0, art.Reports.Count);
    }

    [TestMethod]
    public void ASpecialWeaponSoundAndModelTheInstallLacksAreOneGapEachAndNotListed()
    {
        var art = CombatArt.Build(Install(), new[] { Caster(Special("swbhb.wav", "wholdbm.sod", "hp01")) });
        CollectionAssert.DoesNotContain(art.Sounds.ToArray(), "swbhb.wav");
        Assert.AreEqual(0, art.BeamModels.Count());
        CollectionAssert.AreEquivalent(
            new[] { "swbhb.wav", "wholdbm.sod" },
            art.Reports.SelectMany(r => r.Names).ToArray()
        );
    }

    [TestMethod]
    public void ASpecialWeaponNamingNoSoundOrModelIsAGapNamingItsWeapon()
    {
        var art = CombatArt.Build(Install(), new[] { Caster(Special("", "", "hp01")) });
        CollectionAssert.AreEqual(new[] { "gholdbm" }, art.Reports.SelectMany(r => r.Names).Distinct().ToArray());
        Assert.AreEqual(2, art.Reports.Count);
    }

    [TestMethod]
    public void AHardpointOfASpecialWeaponTheModelLacksIsAGap()
    {
        var art = CombatArt.Build(
            Install(("addon/swbhb.wav", "x"), ("SOD/wholdbm.sod", Model("root"))),
            new[] { Caster(Special("swbhb.wav", "wholdbm.sod", "hp01", "hp99")) }
        );
        CollectionAssert.AreEqual(new[] { "hp99" }, art.Reports.Single().Names.ToArray());
    }

    [TestMethod]
    public void HardpointTheModelHoldsIsKnownAndOneItLacksIsAGap()
    {
        var unit = Unit(Armed("phaser", "ph.wav", "hp01", "hp99"));
        var art = CombatArt.Build(Install(), new[] { unit });
        Assert.AreEqual("hp01", art.Hardpoint(unit.Unit, "hp01"));
        Assert.IsNull(art.Hardpoint(unit.Unit, "hp99"));
        CollectionAssert.AreEqual(new[] { "hp99" }, art.Reports.Single().Names.ToArray());
    }

    [TestMethod]
    public void HardpointOfAnotherCaseResolvesToTheNodesExactName()
    {
        var unit = Unit(Armed("phaser", "ph.wav", "HP01"));
        var art = CombatArt.Build(Install(), new[] { unit });
        Assert.AreEqual("hp01", art.Hardpoint(unit.Unit, "HP01"));
        Assert.AreEqual(0, art.Reports.Count);
    }

    [TestMethod]
    public void HardpointResolvesToTheNameTheBuiltNodeCarries()
    {
        var unit = Unit(Armed("phaser", "ph.wav", "hp.01"));
        unit = (unit.Unit with { Model = "dotted" }, unit.Profile);
        var art = CombatArt.Build(Install(("SOD/dotted.sod", Model("root", "hp.01"))), new[] { unit });
        Assert.AreEqual("hp_01", art.Hardpoint(unit.Unit, "hp.01"));
        Assert.AreEqual(0, art.Reports.Count);
    }

    [TestMethod]
    public void ModelThatCannotBeReadLeavesEveryHardpointMissing()
    {
        var unit = (
            Placed("ship", 1, 0) with
            {
                Model = "nomodel",
            },
            Profile(new[] { Armed("phaser", "ph.wav", "hp01") }) with
            {
                Fireball = "xfb",
            }
        );
        var art = CombatArt.Build(Install(), new[] { unit });
        Assert.IsNull(art.Hardpoint(unit.Item1, "hp01"));
        CollectionAssert.AreEqual(new[] { "hp01" }, art.Reports.Single().Names.ToArray());
    }

    static Vector3 WorldOf(CombatArt art, (PlacedObject Unit, CombatProfile Profile) unit, string hardpoint) =>
        art.HardpointPosition(unit.Unit, hardpoint, MoveGeometry.PlacedPose(unit.Unit));

    [TestMethod]
    public void HardpointPositionIsTheNodesOffsetFromTheUnitsCenter()
    {
        var unit = Unit(Armed("phaser", "ph.wav", "hp01"));
        unit = (unit.Unit with { Model = "placed", Position = new Vector3(10, 0, 0) }, unit.Profile);
        var model = Latin1(
            new SodBytes(1.8f)
                .Lighting(("lit", 1f, 1))
                .Nodes(
                    new NodeSpec { Name = "root", Parent = "" },
                    new NodeSpec
                    {
                        Name = "hp01",
                        Parent = "root",
                        Position = [2, 0, 3],
                    }
                )
                .End()
        );
        var art = CombatArt.Build(Install(("SOD/placed.sod", model)), new[] { unit });
        Assert.IsTrue(Vector3.Distance(new Vector3(12, 0, -3), WorldOf(art, unit, "HP01")) < 1e-4f);
    }

    [TestMethod]
    public void HardpointPositionOfAScaledClassIsTheScaledOffset()
    {
        var unit = Unit(Armed("phaser", "ph.wav", "hp01"));
        var plain = (unit.Unit with { Model = "placed", Position = new Vector3(10, 0, 0) }, unit.Profile);
        var scaled = (plain.Item1 with { Scale = 1.5f }, unit.Profile);
        var model = Latin1(
            new SodBytes(1.8f)
                .Lighting(("lit", 1f, 1))
                .Nodes(
                    new NodeSpec { Name = "root", Parent = "" },
                    new NodeSpec
                    {
                        Name = "hp01",
                        Parent = "root",
                        Position = [2, 0, 3],
                    }
                )
                .End()
        );
        var art = CombatArt.Build(Install(("SOD/placed.sod", model)), new[] { plain, scaled });
        Assert.IsTrue(Vector3.Distance(new Vector3(12, 0, -3), WorldOf(art, plain, "hp01")) < 1e-4f);
        Assert.IsTrue(Vector3.Distance(new Vector3(13, 0, -4.5f), WorldOf(art, scaled, "hp01")) < 1e-4f);
    }

    [TestMethod]
    public void HardpointMissingFromTheModelMeasuresFromTheCenterAndStaysAGap()
    {
        var unit = Unit(Armed("phaser", "ph.wav", "hp99"));
        var art = CombatArt.Build(Install(), new[] { unit });
        Assert.AreEqual(unit.Unit.Position, WorldOf(art, unit, "hp99"));
        CollectionAssert.AreEqual(new[] { "hp99" }, art.Reports.Single().Names.ToArray());
    }

    [TestMethod]
    public void ModelThatCannotBeReadMeasuresFromTheCenter()
    {
        var unit = Unit(Armed("phaser", "ph.wav", "hp01"));
        unit = (unit.Unit with { Model = "nomodel" }, unit.Profile);
        var art = CombatArt.Build(Install(), new[] { unit });
        Assert.AreEqual(unit.Unit.Position, WorldOf(art, unit, "hp01"));
    }

    [TestMethod]
    public void SpriteUsesAnAnimationAnotherTableDefines()
    {
        var art = CombatArt.Build(
            Install(
                (
                    "Sprites/weapon.spr",
                    "sprite_table\n@reference=128\n@tmaterial=additive\ntorp tex2 0 0 32 32 @anim=flip\n"
                ),
                (
                    "Sprites/anims.spr",
                    "sprite_table\n@animation flip\noffset 4 0.5 step\n@auto=column\n@keyframes\nother tex 0 0 8 8\n"
                )
            ),
            new[] { Unit(Armed("torp", "ph.wav", "hp01")) }
        );
        Assert.AreEqual(4, art.Sprite("torp")!.Frames.Count);
        Assert.AreEqual(0.125, art.Sprite("torp")!.FrameSeconds, 1e-9);
    }

    [TestMethod]
    public void SpriteNamedInTwoTablesTakesTheTableFirstInNameOrder()
    {
        var art = CombatArt.Build(
            Install(
                ("Sprites/b.spr", "sprite_table\nphaser texb 0 0 1 1\n"),
                ("Sprites/a.spr", "sprite_table\nphaser texa 0 0 1 1\n")
            ),
            new[] { Unit(Armed("phaser", "ph.wav", "hp01")) }
        );
        Assert.AreEqual("texa", art.Sprite("phaser")!.Sprite.Texture);
    }

    [TestMethod]
    public void ExplosionHasItsSoundModelAndLength()
    {
        var unit = Unit(Armed("phaser", "ph.wav", "hp01"));
        var explosion = CombatArt.Build(Install(), new[] { unit }).Explosion(unit.Unit)!;
        Assert.AreEqual("boom.wav", explosion.Sound);
        Assert.AreEqual("xplode", explosion.Model);
        Assert.AreEqual(3.5f, explosion.Length);
    }

    // A second sprite table with the seven small explosion sprites of a dying unit (the install's weapon.spr has them).
    static (string Path, string Content) SmallExplosionTable() =>
        (
            "Sprites/small.spr",
            "sprite_table\n@reference=128\n@animation flip\noffset 4 0.5 step\n@auto=column\n@keyframes\n"
                + string.Concat(Enumerable.Range(1, 7).Select(i => $"systemexpl{i} tex 0 0 32 32 @anim=flip\n"))
        );

    [TestMethod]
    public void TheSevenSmallExplosionSpritesResolveFromTheSpriteTablesAndShowTheirFlipbook()
    {
        var unit = Unit(Armed("phaser", "ph.wav", "hp01"));
        var art = CombatArt.Build(Install(SmallExplosionTable()), new[] { unit });
        art.AddSmallExplosions();
        var sprite = art.Sprite("systemexpl3")!;
        Assert.AreEqual(4, sprite.Frames.Count);
        Assert.AreEqual(0.125, sprite.FrameSeconds, 1e-9);
        Assert.AreEqual(0, art.Reports.Count);
    }

    [TestMethod]
    public void SmallExplosionSpritesTheTablesLackAreOneGapLoggedOnceAndShowNothing()
    {
        using var log = new CapturedLog();
        var unit = Unit(Armed("phaser", "ph.wav", "hp01"));
        var art = CombatArt.Build(Install(), new[] { unit });
        log.Lines.Clear();
        art.AddSmallExplosions();
        Assert.IsNull(art.Sprite("systemexpl1"));
        var gap = art.Reports.Single();
        StringAssert.Contains(gap.Cause, "small explosion");
        Assert.AreEqual(7, gap.Names.Count);
        Assert.AreEqual(1, log.Lines.Count, log.Text);
        StringAssert.Contains(log.Lines[0], " WARN combat: " + gap.Text);
    }

    [TestMethod]
    public void MissingExplosionDefinitionIsAGapAndNoExplosion()
    {
        var unit = Unit(Armed("phaser", "ph.wav", "hp01"), "nofire");
        var art = CombatArt.Build(Install(), new[] { unit });
        Assert.IsNull(art.Explosion(unit.Unit));
        CollectionAssert.AreEqual(new[] { "nofire" }, art.Reports.Single().Names.ToArray());
    }

    [TestMethod]
    public void UnitWithoutAFireballIsAGap()
    {
        var unit = Unit(Armed("phaser", "ph.wav", "hp01"), "");
        var art = CombatArt.Build(Install(), new[] { unit });
        Assert.IsNull(art.Explosion(unit.Unit));
        var gap = art.Reports.Single();
        StringAssert.Contains(gap.Cause, "fireball");
        CollectionAssert.AreEqual(new[] { unit.Unit.Class }, gap.Names.ToArray());
    }

    [TestMethod]
    public void ExplosionSoundTheInstallLacksIsAGapAndTheModelStillShows()
    {
        var unit = Unit(Armed("phaser", "ph.wav", "hp01"));
        var art = CombatArt.Build(
            Install(("addon/xfb.odf", "explSound = \"none.wav\"\r\ndbName = \"xplode\"\r\nlength = 2\r\n")),
            new[] { unit }
        );
        var explosion = art.Explosion(unit.Unit)!;
        Assert.IsNull(explosion.Sound);
        Assert.AreEqual("xplode", explosion.Model);
        var gap = art.Reports.Single();
        StringAssert.Contains(gap.Cause, "explosion");
        CollectionAssert.AreEqual(new[] { "none.wav" }, gap.Names.ToArray());
    }

    [TestMethod]
    public void ExplosionModelTheInstallLacksIsAGapNamingTheModelAndTheSoundAndLengthStay()
    {
        var unit = Unit(Armed("phaser", "ph.wav", "hp01"));
        var art = CombatArt.Build(
            Install(("addon/xfb.odf", "explSound = \"boom.wav\"\r\ndbName = \"gone\"\r\nlength = 2\r\n")),
            new[] { unit }
        );
        var explosion = art.Explosion(unit.Unit)!;
        Assert.IsNull(explosion.Model);
        Assert.AreEqual("boom.wav", explosion.Sound);
        Assert.AreEqual(2f, explosion.Length);
        var gap = art.Reports.Single();
        StringAssert.Contains(gap.Cause, "explosion names no model");
        CollectionAssert.AreEqual(new[] { "gone" }, gap.Names.ToArray());
        Assert.AreEqual(0, art.ExplosionModels.Count());
    }

    [TestMethod]
    public void ExplosionNamingNoModelIsAGapNamingTheExplosionAndTheSoundAndLengthStay()
    {
        var unit = Unit(Armed("phaser", "ph.wav", "hp01"));
        var art = CombatArt.Build(
            Install(("addon/xfb.odf", "explSound = \"boom.wav\"\r\nlength = 2\r\n")),
            new[] { unit }
        );
        var explosion = art.Explosion(unit.Unit)!;
        Assert.IsNull(explosion.Model);
        Assert.AreEqual("boom.wav", explosion.Sound);
        Assert.AreEqual(2f, explosion.Length);
        var gap = art.Reports.Single();
        StringAssert.Contains(gap.Cause, "explosion names no model");
        CollectionAssert.AreEqual(new[] { "xfb" }, gap.Names.ToArray());
    }

    [TestMethod]
    public void ExplosionNamingNoSoundIsAGapOfItsOwnCause()
    {
        var unit = Unit(Armed("phaser", "", "hp01"));
        var art = CombatArt.Build(Install(("addon/xfb.odf", "dbName = \"xplode\"\r\nlength = 2\r\n")), new[] { unit });
        Assert.AreEqual(2, art.Reports.Count); // the weapon's silence and the explosion's are two causes
        StringAssert.Contains(art.Reports.Single(r => r.Cause.Contains("explosion")).Cause, "sound");
    }

    [TestMethod]
    public void ListsWhatTheFightCanShowOnceEach()
    {
        var a = Unit(Armed("phaser", "ph.wav", "hp01"));
        var b = Unit(Armed("phaser", "ph.wav", "hp01"));
        var art = CombatArt.Build(Install(), new[] { a, b });
        Assert.AreEqual(2, art.Sprites.Count()); // the shot sprite and the beams' hull hit sprite
        CollectionAssert.AreEquivalent(new[] { "ph.wav", "boom.wav" }, art.Sounds.ToArray());
        CollectionAssert.AreEqual(new[] { "xplode" }, art.ExplosionModels.ToArray());
    }

    // A table the install cannot read adds no sprites and keeps none of the others from loading (INV-0002).
    // Windows has no POSIX file modes; MSTest reports the test as skipped there.
    [TestMethod, System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void SpriteTableThatCannotBeReadAddsNoneAndStopsNothing()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("needs POSIX file modes");
        }

        var files = Install(("Sprites/a.spr", "sprite_table\n"));
        var locked = files.Find("Sprites/a.spr")!;
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            // Root reads a file whatever its mode (container CI), so the fault cannot be staged there.
            try
            {
                File.ReadAllBytes(locked);
                Assert.Inconclusive("the file stays readable (running as root)");
            }
            catch (UnauthorizedAccessException) { }

            var art = CombatArt.Build(files, new[] { Unit(Armed("torp", "ph.wav", "hp01")) });
            Assert.IsNotNull(art.Sprite("torp"));
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [TestMethod]
    public void FireAndExplosionSoundThatDifferOnlyInCaseAreListedOnce()
    {
        var unit = Unit(Armed("phaser", "boom.wav", "hp01"));
        var art = CombatArt.Build(
            Install(("addon/xfb.odf", Explosion.Replace("boom.wav", "BOOM.WAV"))),
            new[] { unit }
        );
        Assert.AreEqual(1, art.Sounds.Count());
    }

    [TestMethod]
    public void ViewFailuresJoinTheReportsOncePerCause()
    {
        var art = CombatArt.Build(Install(), new[] { Unit(Armed("phaser", "ph.wav", "hp01")) });
        art.Report("sound cannot be decoded", "ph.wav");
        art.Report("sound cannot be decoded", "ph.wav");
        Assert.AreEqual(2, art.Reports.Single().Count);
    }

    [TestMethod]
    public void EachGapCauseFoundWhileBuildingIsOneWarnEntryEqualToItsLabelLine()
    {
        using var log = new CapturedLog();
        var art = CombatArt.Build(
            Install(),
            new[] { Unit(Armed("phaser", "gone.wav", "hp01", "hp99")), Unit(Armed("phaser", "gone2.wav", "hp99")) }
        );

        Assert.IsTrue(art.Reports.Count >= 2);
        Assert.AreEqual(art.Reports.Count, log.Lines.Count, log.Text);
        for (var i = 0; i < log.Lines.Count; i++)
        {
            StringAssert.Contains(log.Lines[i], " WARN combat: " + art.Reports[i].Text);
        }
    }

    [TestMethod]
    public void AnExplosionDefinitionThatCannotBeReadIsOneErrorEntryWithItsNameAndReasonAndTheGroupedLineIsNotLogged()
    {
        // xfc.odf is an archive member stored compressed, so reading it throws
        var archive = Encoding.Latin1.GetString(ZfsBuilder.Build(0, ZfsBuilder.M("xfc.odf", Explosion, 2)));
        using var log = new CapturedLog();
        var a = Unit(Armed("phaser", "ph.wav", "hp01"), "xfc");
        var b = Unit(Armed("phaser", "ph.wav", "hp01"), "xfc");
        var art = CombatArt.Build(Install(("addon/x.zfs", archive)), new[] { a, b });

        var entry = log.Lines.Single(l => l.Contains("xfc"));
        StringAssert.Contains(entry, " ERROR combat: explosion definition xfc: ");
        Assert.IsTrue(entry.Split("xfc: ")[1].Length > 0, entry);
        Assert.IsFalse(log.Lines.Any(l => l.Contains(" WARN ") && l.Contains("explosion definition cannot be read")));
        StringAssert.Contains(art.Reports.Single().Cause, "explosion definition cannot be read");
    }

    [TestMethod]
    public void AnExplosionDefinitionWithANonNumericLengthIsOneErrorEntryWithItsNameAndReason()
    {
        using var log = new CapturedLog();
        var unit = Unit(Armed("phaser", "ph.wav", "hp01"), "xfc");
        var art = CombatArt.Build(Install(("addon/xfc.odf", Explosion.Replace("3.5", "\"long\""))), new[] { unit });

        var entry = log.Lines.Single(l => l.Contains("xfc"));
        StringAssert.Contains(entry, " ERROR combat: explosion definition xfc: ");
        Assert.IsTrue(entry.Split("xfc: ")[1].Length > 0, entry);
        Assert.IsFalse(log.Lines.Any(l => l.Contains(" WARN ") && l.Contains("explosion definition cannot be read")));
        StringAssert.Contains(art.Reports.Single().Cause, "explosion definition cannot be read");
    }

    [TestMethod]
    public void ASoundThatCannotBeDecodedIsOneErrorEntryWithItsNameAndReasonAndTheGroupedLineIsNotLogged()
    {
        var art = CombatArt.Build(Install(), new[] { Unit(Armed("phaser", "ph.wav", "hp01")) });
        using var log = new CapturedLog();
        art.Fail("sound", "ph.wav", "bad RIFF header", "sound cannot be decoded, it is not played");

        StringAssert.Contains(log.Lines.Single(), " ERROR combat: sound ph.wav: bad RIFF header");
        StringAssert.Contains(art.Reports.Single().Text, "sound cannot be decoded");
    }

    // --- transport and capture feedback (0x466f70, 0x467050, 0x55f750, 0x46e030) ---

    static readonly PlacedObject Boarder = Placed("boarder", 1, 0);
    static readonly PlacedObject Rival = Placed("rival", 1, 10);
    static readonly PlacedObject Prize = Placed("prize", 2, 20);

    // An install with the sprite table (xtransport among its rows) and the transport sounds, minus what the test leaves out.
    GameFileSystem TransportInstall(bool effect = true, bool transprt = true, bool msboard = true) =>
        new(
            temp.MakeInstall(
                new[] { ("Sprites/weapon.spr", effect ? Sprites + "xtransport tex4 0 0 32 32\n" : Sprites) }
                    .Concat(transprt ? new[] { ("addon/transprt.wav", "x") } : [])
                    .Concat(msboard ? new[] { ("addon/msboard.wav", "x") } : [])
                    .Append(("addon/picard.wav", "x"))
                    .ToArray()
            )
        );

    static CombatArt TransportArt(GameFileSystem files, string voice = "", PlacedObject[]? starbases = null)
    {
        var units = new[] { (Boarder, Profile() with { TransportVoice = voice }), (Prize, Profile()) };
        var art = CombatArt.Build(files, units);
        art.AddTransport(units, starbases ?? []);

        return art;
    }

    // The gaps of the transport art; Build's own gaps (a unit without a fireball) are left out.
    static ReportEntry[] TransportGaps(CombatArt art) =>
        art.Reports.Where(r => r.Cause.Contains("transport") || r.Cause.Contains("boarding")).ToArray();

    static TransportCue[] Cues(CombatArt art, params CombatEvent[] events) =>
        events.SelectMany(art.TransportCues).ToArray();

    static TransportStarted Start(PlacedObject source, PlacedObject target) =>
        new() { Source = source, Target = target };

    static TransportStopped Stop(PlacedObject source, PlacedObject target) =>
        new() { Source = source, Target = target };

    static PartySent Party() => new() { Source = Boarder, Target = Prize };

    static BoardingFight Fight() => new() { Source = Boarder, Target = Prize };

    [TestMethod]
    [DataRow(CueKind.EffectOn, true)]
    [DataRow(CueKind.EffectOff, true)]
    [DataRow(CueKind.Recolor, true)]
    [DataRow(CueKind.Sound, false)]
    public void EveryCueButASoundLasts(CueKind kind, bool lasts) =>
        Assert.AreEqual(lasts, new TransportCue(kind, Boarder).Lasts);

    [TestMethod]
    public void ATransportAttachesTheEffectToSourceAndTargetAndItsStopTakesBothOff()
    {
        var art = TransportArt(TransportInstall());

        CollectionAssert.AreEqual(
            new[] { new TransportCue(CueKind.EffectOn, Boarder), new TransportCue(CueKind.EffectOn, Prize) },
            Cues(art, Start(Boarder, Prize))
        );
        CollectionAssert.AreEqual(
            new[] { new TransportCue(CueKind.EffectOff, Boarder), new TransportCue(CueKind.EffectOff, Prize) },
            Cues(art, Stop(Boarder, Prize))
        );
        Assert.IsNotNull(art.Sprite(TransportCue.EffectSprite));
        Assert.AreEqual(0, TransportGaps(art).Length);
    }

    [TestMethod]
    public void ASecondSourceAddsNoEffectToTheTargetAndTheFirstStopRemovesTheTargetsEffect()
    {
        var art = TransportArt(TransportInstall());
        Cues(art, Start(Boarder, Prize));

        CollectionAssert.AreEqual(new[] { new TransportCue(CueKind.EffectOn, Rival) }, Cues(art, Start(Rival, Prize)));
        CollectionAssert.AreEqual(
            new[] { new TransportCue(CueKind.EffectOff, Boarder), new TransportCue(CueKind.EffectOff, Prize) },
            Cues(art, Stop(Boarder, Prize))
        );
        // the second source goes on boarding without the target's effect; its own goes with its stop
        CollectionAssert.AreEqual(new[] { new TransportCue(CueKind.EffectOff, Rival) }, Cues(art, Stop(Rival, Prize)));
    }

    [TestMethod]
    public void AnEffectOnADestroyedUnitIsDroppedWithIt()
    {
        var art = TransportArt(TransportInstall());
        Cues(art, Start(Boarder, Prize));
        // the view drops its entry for the destroyed unit on this cue; a unit that holds none gets none
        CollectionAssert.AreEqual(
            new[] { new TransportCue(CueKind.EffectOff, Prize) },
            Cues(art, new UnitDestroyed { Unit = Prize, Cause = DestroyCause.Fireball })
        );
        Assert.AreEqual(0, Cues(art, new UnitDestroyed { Unit = Prize, Cause = DestroyCause.Fireball }).Count());

        // the destroyed target holds none, so a later stop takes nothing off it
        CollectionAssert.AreEqual(
            new[] { new TransportCue(CueKind.EffectOff, Boarder) },
            Cues(art, Stop(Boarder, Prize))
        );
    }

    [TestMethod]
    public void EveryPartySoundsTheTransportSoundAtSourceAndTargetAndAFightTheBoardingSoundAtTheTarget()
    {
        var art = TransportArt(TransportInstall());

        CollectionAssert.AreEqual(
            new[]
            {
                new TransportCue(CueKind.Sound, Boarder, "transprt.wav"),
                new TransportCue(CueKind.Sound, Prize, "transprt.wav"),
            },
            Cues(art, Party())
        );
        CollectionAssert.AreEqual(new[] { new TransportCue(CueKind.Sound, Prize, "msboard.wav") }, Cues(art, Fight()));
        CollectionAssert.Contains(art.Sounds.ToArray(), "transprt.wav");
        CollectionAssert.Contains(art.Sounds.ToArray(), "msboard.wav");
    }

    [TestMethod]
    public void ALandingThatIsNoFightSoundsNoBoardingSound()
    {
        // a friendly transfer or a derelict raises no BoardingFight, and a capture alone is silent
        var art = TransportArt(TransportInstall());

        Assert.AreEqual(
            0,
            Cues(
                    art,
                    new UnitCaptured
                    {
                        Unit = Prize,
                        Source = Boarder,
                        Team = 1,
                    }
                )
                .Count(c => c.Kind == CueKind.Sound)
        );
    }

    [TestMethod]
    public void ATransportOrderPlaysTheOrderingHeroUnitsVoiceLine()
    {
        var art = TransportArt(TransportInstall(), "picard.wav");

        CollectionAssert.Contains(
            Cues(art, Start(Boarder, Prize)),
            new TransportCue(CueKind.Sound, Boarder, "picard.wav")
        );
        CollectionAssert.Contains(art.Sounds.ToArray(), "picard.wav");
        Assert.AreEqual(0, TransportGaps(art).Length);
    }

    [TestMethod]
    public void AnOrderThatStartsNoTransportPlaysTheVoiceLineAndNoEffect()
    {
        var art = TransportArt(TransportInstall(), "picard.wav");

        CollectionAssert.AreEqual(
            new[] { new TransportCue(CueKind.Sound, Boarder, "picard.wav") },
            Cues(art, new TransportOrdered { Source = Boarder, Target = Prize })
        );
    }

    [TestMethod]
    public void AUnitWithoutAVoiceLineOrAStarbasePlaysNoneAndNothingIsReported()
    {
        var plain = TransportArt(TransportInstall());
        var station = TransportArt(TransportInstall(), "picard.wav", [Boarder]);

        Assert.IsFalse(Cues(plain, Start(Boarder, Prize)).Any(c => c.Kind == CueKind.Sound));
        Assert.IsFalse(Cues(station, Start(Boarder, Prize)).Any(c => c.Kind == CueKind.Sound));
        Assert.AreEqual(0, TransportGaps(plain).Length);
        Assert.AreEqual(0, TransportGaps(station).Length);
    }

    [TestMethod]
    public void AVoiceLineTheInstallLacksIsReportedOnceWithoutAnyCueForIt()
    {
        var art = TransportArt(TransportInstall(), "nosuch.wav");

        Assert.IsFalse(Cues(art, Start(Boarder, Prize)).Any(c => c.Kind == CueKind.Sound));
        CollectionAssert.AreEqual(new[] { "nosuch.wav" }, TransportGaps(art).Single().Names.ToArray());
    }

    [TestMethod]
    public void AMissingEffectOrSoundIsOneGapEachAndTheTransportGoesOn()
    {
        var art = TransportArt(TransportInstall(effect: false, transprt: false, msboard: false));

        Assert.AreEqual(3, TransportGaps(art).Length);
        CollectionAssert.AreEquivalent(
            new[] { "xtransport", "transprt.wav", "msboard.wav" },
            TransportGaps(art).SelectMany(r => r.Names).ToArray()
        );
        Assert.AreEqual(0, Cues(art, Start(Boarder, Prize), Party(), Fight()).Length);
    }

    [TestMethod]
    public void ACaptureRecolorsTheCapturedUnitToTheTeamItJoined() =>
        CollectionAssert.AreEqual(
            new[] { new TransportCue(CueKind.Recolor, Prize, "", 1) },
            Cues(
                TransportArt(TransportInstall()),
                new UnitCaptured
                {
                    Unit = Prize,
                    Source = Boarder,
                    Team = 1,
                }
            )
        );
}
