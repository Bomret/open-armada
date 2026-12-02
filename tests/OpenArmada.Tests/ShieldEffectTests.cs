using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The shield hit effect and the shield-down overlay the combat world decides, over units built in code.
[TestClass]
public class ShieldEffectTests
{
    static OrdnanceProfile Torpedo(
        bool ignoreShield = false,
        string geometry = OrdnanceProfile.DefaultShieldGeometry,
        float duration = OrdnanceProfile.DefaultShieldDuration
    ) =>
        Beam(
            damage: 10,
            threshold: 99,
            label: "photontorpedo",
            speed: 100,
            life: 5,
            ignoreShield: ignoreShield,
            shieldGeometry: geometry,
            shieldDuration: duration
        );

    // a (team 1, at 0) fires one shot of `ordnance` at b (team 2, 50 away, shields `shields`, a shield sphere of
    // `shieldRadius` around its center, none for 0); returns the world.
    static (CombatWorld World, PlacedObject A, PlacedObject B) Fight(
        OrdnanceProfile ordnance,
        float shields = 100,
        float radius = 0,
        IReadOnlyList<SystemProfile>? systems = null,
        float shieldRadius = 8
    )
    {
        var a = Placed("a", 1, 0);
        var b = Placed("b", 2, 50);
        var world = new CombatWorld(
            new UnitPoses([a, b]),
            [
                new CombatUnit
                {
                    Unit = a,
                    Profile = Profile([Weapon(ordnance, delay: 100, range: 200)], hull: 100),
                    DefinitionName = "a.odf",
                    Radius = 0,
                    Mobile = true,
                },
                new CombatUnit
                {
                    Unit = b,
                    Profile = Profile(maxHealth: shields, hull: 100, systems: systems),
                    DefinitionName = "b.odf",
                    Radius = radius,
                    Mobile = true,
                    Shield =
                        shieldRadius > 0
                            ? new ShieldEllipsoid(Vector3.Zero, new Vector3(shieldRadius), Vector3.Zero)
                            : null,
                },
            ],
            1,
            () => 0,
            (_, _, pose) => pose.Position
        );
        world.Attack(a, b);

        return (world, a, b);
    }

    [TestMethod]
    public void ATorpedoLandingOnRaisedShieldsRaisesOneEffectWithTheOrdnancesGeometryAndDuration()
    {
        var (world, _, b) = Fight(Torpedo(geometry: "xcustom", duration: 1.5f));

        var effects = world.Step(1).OfType<ShieldHitEffect>().ToList();

        effects.Count.Should().Be(1);
        effects[0].Unit.Should().BeSameAs(b);
        effects[0].Geometry.Should().Be("xcustom");
        effects[0].Duration.Should().BeApproximately(1.5, 1e-6);
    }

    [TestMethod]
    public void TheEffectColorReadsTheShieldsLeftAfterTheHit()
    {
        var (world, _, _) = Fight(Torpedo());

        var effect = world.Step(1).OfType<ShieldHitEffect>().Single();

        effect.Fraction.Should().BeApproximately(0.9, 1e-6);
    }

    [TestMethod]
    public void TheEffectIsStampedWithTheWorldTimeOfItsTickWhateverTheStepSize()
    {
        var (whole, _, _) = Fight(Torpedo());
        var (fine, _, _) = Fight(Torpedo());
        var coarse = whole.Step(1).OfType<ShieldHitEffect>().Single();
        ShieldHitEffect? small = null;
        for (var i = 0; i < 50 && small == null; i++)
        {
            small = fine.Step(0.02).OfType<ShieldHitEffect>().SingleOrDefault();
        }

        (coarse.Raised > 0).Should().BeTrue();
        coarse.Raised.Should().BeApproximately(small!.Raised, 1e-9);
        fine.Time.Should().BeApproximately(small.Raised, 1e-9);
    }

    [TestMethod]
    public void AHitThatEmptiesTheShieldsStillRaisesTheEffectWithAFractionOfZero()
    {
        var (world, _, _) = Fight(Torpedo(), shields: 10);

        var effect = world.Step(1).OfType<ShieldHitEffect>().Single();

        effect.Fraction.Should().BeApproximately(0, 1e-6);
    }

    [TestMethod]
    public void AHitOnAUnitWithShieldsAtZeroRaisesNoEffect()
    {
        var (world, _, b) = Fight(Torpedo());
        world.State(b)!.Shields = 0;

        world.Step(1).OfType<ShieldHitEffect>().Count().Should().Be(0);
    }

    [TestMethod]
    public void OrdnanceThatIgnoresShieldsRaisesNoEffect()
    {
        var (world, _, _) = Fight(Torpedo(ignoreShield: true));

        var events = world.Step(1);

        events.OfType<ShotLanded>().Count().Should().Be(1);
        events.OfType<ShieldHitEffect>().Count().Should().Be(0);
    }

    [TestMethod]
    public void TheEffectSitsWhereTheShotEntersTheShield()
    {
        var (world, _, _) = Fight(Torpedo());

        var events = world.Step(1);
        var effect = events.OfType<ShieldHitEffect>().Single();

        // the torpedo comes from -X toward the center at x=50 and enters the shield sphere of radius 8 at x=42
        effect.Contact.X.Should().BeApproximately(42f, 1e-3f);
        effect.Contact.Z.Should().BeApproximately(0f, 1e-3f);
        effect.Direction.X.Should().BeApproximately(-1f, 1e-4f);
        events.OfType<ShotLanded>().Single().Shot.Position.X.Should().BeApproximately(42f, 1e-3f);
    }

    [TestMethod]
    public void AShotOnAUnitWithoutAShieldLandsWithinOneStepOfItsCenterWithNoEffect()
    {
        var (world, _, _) = Fight(Torpedo(), shieldRadius: 0);

        var events = world.Step(1);

        events.OfType<ShotLanded>().Single().Shot.Position.X.Should().BeApproximately(50f, 1e-3f);
        events.OfType<ShieldHitEffect>().Count().Should().Be(0);
    }

    [TestMethod]
    public void AShotStartingInsideTheShieldLandsBehindItWithNoEffect()
    {
        // the shield sphere reaches past the shooter, so the shot never enters it
        var (world, _, _) = Fight(Torpedo(), shieldRadius: 60);

        var events = world.Step(1);

        events.OfType<ShotLanded>().Count().Should().Be(1);
        events.OfType<ShieldHitEffect>().Count().Should().Be(0);
    }

    static UnitCombatState WithGenerator() =>
        State(Profile(systems: [Sys(SystemNames.ShieldGenerator, 5, repairTime: 1)]));

    [TestMethod]
    public void ADestroyedShieldGeneratorShowsTheOverlay()
    {
        var unit = WithGenerator();
        unit.ShieldDownOverlay.Should().BeFalse();

        unit.DestroySystem(SystemNames.ShieldGenerator);

        unit.ShieldDownOverlay.Should().BeTrue();
    }

    [TestMethod]
    public void ARepairedShieldGeneratorRemovesTheOverlay()
    {
        var unit = WithGenerator();
        unit.DestroySystem(SystemNames.ShieldGenerator);

        unit.RestoreSystem(SystemNames.ShieldGenerator);

        unit.ShieldDownOverlay.Should().BeFalse();
    }

    [TestMethod]
    public void AUnitTurningDerelictLosesTheOverlayAndRegainsItWhenCrewRecovers()
    {
        var unit = WithGenerator();
        unit.DestroySystem(SystemNames.ShieldGenerator);

        unit.Derelict = true;
        unit.ShieldDownOverlay.Should().BeFalse();

        unit.Derelict = false;
        unit.ShieldDownOverlay.Should().BeTrue();
    }

    [TestMethod]
    public void AShieldGeneratorDestroyedOnADerelictShowsNoOverlay()
    {
        var unit = WithGenerator();
        unit.Derelict = true;

        unit.DestroySystem(SystemNames.ShieldGenerator);

        unit.ShieldDownOverlay.Should().BeFalse();
    }

    [TestMethod]
    public void AUnitWithoutAShieldGeneratorShowsNoOverlay() => State(Profile()).ShieldDownOverlay.Should().BeFalse();

    [TestMethod]
    public void ABeamRaisesOneEffectOnceATenthOfItsLifeHasPassed()
    {
        var (world, _, b) = Fight(Beam(life: 1, shieldGeometry: "xcustom"));

        world.Step(0.1).OfType<ShieldHitEffect>().Count().Should().Be(0);
        var effects = world.Step(0.04).OfType<ShieldHitEffect>().ToList();
        var later = world.Step(2).OfType<ShieldHitEffect>().Count();

        effects.Count.Should().Be(1);
        effects[0].FollowsBeam.Should().BeTrue();
        effects[0].Unit.Should().BeSameAs(b);
        effects[0].Geometry.Should().Be("xcustom");
        later.Should().Be(0);
    }

    [TestMethod]
    public void ABeamOnAUnitWithoutAShieldRaisesNoEffect()
    {
        var (world, _, _) = Fight(Beam(life: 1), shieldRadius: 0);

        var events = world.Step(2);

        events.OfType<ShieldHitEffect>().Count().Should().Be(0);
        events.OfType<ShotLanded>().Count().Should().Be(1);
    }

    [TestMethod]
    public void ABeamKeepsItsLatestShieldContactDirection()
    {
        var (world, _, b) = Fight(Beam(life: 1));
        var effect = world.Step(0.2).OfType<ShieldHitEffect>().Single();

        effect.Shot.ShieldDirection!.Value.X.Should().BeApproximately(-1f, 1e-4f);
    }

    [TestMethod]
    public void ABeamCutOffBeforeATenthOfItsLifeRaisesNeitherEffectNorSprite()
    {
        var (world, a, _) = Fight(Beam(life: 1));
        world.Step(0.06);
        world.State(a)!.Destroyed = true;

        var events = world.Step(2);

        events.OfType<ShieldHitEffect>().Count().Should().Be(0);
        events.OfType<HullHitSprite>().Count().Should().Be(0);
    }

    [TestMethod]
    public void ABeamOnAUnitWithShieldsAtZeroRaisesTheHullHitSpriteAtTwiceTheSize()
    {
        var (world, _, b) = Fight(Beam(life: 1, size: 3));
        world.State(b)!.Shields = 0;

        var events = world.Step(0.2);

        var sprite = events.OfType<HullHitSprite>().Single();
        sprite.Scale.Should().Be(6f);
        sprite.Unit.Should().BeSameAs(b);
        events.OfType<ShieldHitEffect>().Count().Should().Be(0);
    }

    [TestMethod]
    public void ABeamOfOrdnanceThatIgnoresShieldsRaisesTheHullHitSprite()
    {
        var (world, _, _) = Fight(Beam(life: 1, ignoreShield: true));

        var events = world.Step(0.2);

        events.OfType<HullHitSprite>().Count().Should().Be(1);
        events.OfType<ShieldHitEffect>().Count().Should().Be(0);
    }

    [TestMethod]
    public void ABeamEffectTimingDoesNotDependOnTheFrameRate()
    {
        var (slow, _, _) = Fight(Beam(life: 1));
        var (fast, _, _) = Fight(Beam(life: 1));
        var slowCount = slow.Step(0.5).OfType<ShieldHitEffect>().Count();
        var fastCount = Enumerable.Range(0, 25).Sum(_ => fast.Step(0.02).OfType<ShieldHitEffect>().Count());

        slowCount.Should().Be(1);
        fastCount.Should().Be(1);
    }
}
