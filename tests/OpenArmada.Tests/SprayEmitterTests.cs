using System;
using System.Linq;
using System.Numerics;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

[TestClass]
public class SprayEmitterTests
{
    static readonly EmitterFrame Origin = new(Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);

    static SpriteEmitter Definition(
        double period = 0.1,
        double lifespan = 100,
        double velocity = 8,
        double spread = 0,
        double expansion = 0
    ) =>
        new()
        {
            Name = "plasmasml",
            Kind = EmitterKind.Spray,
            Sprite = "ventplas",
            FiringPeriod = period,
            Lifespan = lifespan,
            Velocity = velocity,
            SpreadAngle = spread,
            ExpansionRate = expansion,
        };

    static SprayEmitter Spray(SpriteEmitter definition, int seed = 1) => new(definition, new Random(seed).NextDouble);

    static void Run(
        SprayEmitter spray,
        double seconds,
        int framesPerSecond,
        bool showing = true,
        EmitterFrame? frame = null
    )
    {
        for (var i = 0; i < (int)Math.Round(seconds * framesPerSecond); i++)
        {
            spray.Step(1.0 / framesPerSecond, showing, frame ?? Origin);
        }
    }

    // Steps the spray a tick at a time until its first particle spawns, one firing period after it was made.
    static void First(SprayEmitter spray, EmitterFrame? frame = null)
    {
        while (spray.Particles.Count == 0)
        {
            spray.Step(CombatWorld.Tick, true, frame ?? Origin);
        }
    }

    // The timer starts at the period (0x5753a0), resets to it on a spawn (0x57549f), and counts down on the fixed 0.02 s
    // tick. A period of 0.11 s is 6 ticks (0.11 - 6 * 0.02 < 0, 5 ticks leave 0.01), so the 50 ticks of a second spawn
    // on ticks 6, 12, ..., 48.
    [TestMethod]
    [DataRow(10)]
    [DataRow(24)]
    [DataRow(30)]
    [DataRow(45)]
    [DataRow(60)]
    public void TheSameCountSpawnsInASecondOfSimulatedTimeAtAnyFrameRate(int framesPerSecond)
    {
        var spray = Spray(Definition(period: 0.11));
        Run(spray, 1, framesPerSecond);
        spray.Particles.Count.Should().Be(8);
    }

    [TestMethod]
    public void OneStepOfASecondSpawnsTheSameCountAsManySmallOnes()
    {
        var spray = Spray(Definition(period: 0.11));
        spray.Step(1, true, Origin);
        spray.Particles.Count.Should().Be(8);
    }

    [TestMethod]
    public void AStepLongerThanThePeriodSpawnsAtMostOneParticlePerTick()
    {
        var spray = Spray(Definition(period: 0.01));
        spray.Step(1, true, Origin);
        spray.Particles.Count.Should().Be(50);
    }

    [TestMethod]
    public void APeriodOfZeroSpawnsOneParticlePerTick()
    {
        var spray = Spray(Definition(period: 0));
        Run(spray, 1, 10);
        spray.Particles.Count.Should().Be(50);
    }

    // A period of 0 spawns on every tick, so the live count is bounded by the ticks of one lifespan, however long the
    // spray runs.
    [TestMethod]
    public void TheLiveParticlesNeverOutnumberTheTicksOfOneLifespan()
    {
        const double lifespan = 0.5;
        var spray = Spray(Definition(period: 0, lifespan: lifespan));
        var bound = (int)Math.Ceiling(lifespan / CombatWorld.Tick);
        var most = 0;
        for (var i = 0; i < 10 * 30; i++)
        {
            spray.Step(1.0 / 30, true, Origin);
            most = Math.Max(most, spray.Particles.Count);
        }

        (most <= bound).Should().BeTrue($"{most} live particles, more than {bound}");
    }

    [TestMethod]
    public void TheOvershootOfATickDoesNotCarryIntoThePeriod()
    {
        // A period of 0.1 s is 5 ticks, and in 32-bit float the timer then ends a hair above 0, so a spawn takes the 6th
        // tick: with no carry that is one particle per 0.12 s (about 8.3 per second), 8 in the 50 ticks of a second.
        var spray = Spray(Definition(period: 0.1));
        Run(spray, 1, 50);
        spray.Particles.Count.Should().Be(8);
    }

    [TestMethod]
    public void AParticleStartsAtTheNodeAndMovesAlongItsZAtTheVelocity()
    {
        var spray = Spray(Definition(period: 100, velocity: 8));
        var frame = new EmitterFrame(new Vector3(5, 1, 2), Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
        First(spray, frame);
        spray.Particles.Single().Position.Should().Be(new Vector3(5, 1, 2));
        Run(spray, 0.5, 10, frame: frame);
        spray.Particles.Single().Position.X.Should().BeApproximately(5f, 1e-4f);
        spray.Particles.Single().Position.Y.Should().BeApproximately(1f, 1e-4f);
        spray.Particles.Single().Position.Z.Should().BeApproximately(6f, 1e-4f);
    }

    [TestMethod]
    public void AParticleOfATurnedNodeStartsAtItAndMovesOnlyAlongItsZ()
    {
        var spray = Spray(Definition(period: 100, velocity: 8));
        var turned = new EmitterFrame(new Vector3(5, 1, 2), -Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX);
        First(spray, turned);
        Run(spray, 0.5, 10, frame: turned);
        var position = spray.Particles.Single().Position;
        ((MathF.Round(position.X, 3), MathF.Round(position.Y, 3), MathF.Round(position.Z, 3)))
            .Should()
            .Be((9f, 1f, 2f));
    }

    [TestMethod]
    public void AParticleFollowsTheNodesOwnZNotTheWorldZ()
    {
        var spray = Spray(Definition(period: 100, velocity: 10));
        var turned = new EmitterFrame(Vector3.Zero, -Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX);
        First(spray, turned);
        Run(spray, 1, 10, frame: turned);
        spray.Particles.Single().Position.X.Should().BeApproximately(new Vector3(10, 0, 0).X, 1e-4f);
    }

    [TestMethod]
    public void AParticleTurnsByEachOfThreeAnglesUpToThePlusOrMinusSpreadAngle()
    {
        // The random source gives the extremes 0 and 1 (angles -5 and +5 degrees), and over 8 particles the three
        // angles take every combination. Roll about Z leaves +Z alone, so the pitch gives y = sin(5) at most and the
        // yaw then gives x = cos(5) * sin(5) at most, and the tilt from +Z is at most acos(cos(5)^2): about 7.07
        // degrees, which is the spread times the square root of two only for small angles.
        var call = 0;
        double Extremes()
        {
            var n = call++;
            return (n / 3 >> n % 3) & 1;
        }

        var spray = new SprayEmitter(Definition(period: 0, velocity: 1, spread: 5), Extremes);
        Run(spray, 0.16, 50); // 8 ticks, one particle each
        var directions = spray.Particles.Select(p => Vector3.Normalize(p.Velocity)).ToList();
        var spread = 5 * Math.PI / 180;
        directions.Count.Should().Be(8);
        (
            (
                Math.Round(directions.Max(d => Math.Abs(d.X)), 4),
                Math.Round(directions.Max(d => Math.Abs(d.Y)), 4),
                Math.Round(directions.Max(d => Math.Acos(d.Z)), 4)
            )
        )
            .Should()
            .Be(
                (
                    Math.Round(Math.Cos(spread) * Math.Sin(spread), 4),
                    Math.Round(Math.Sin(spread), 4),
                    Math.Round(Math.Acos(Math.Cos(spread) * Math.Cos(spread)), 4)
                ),
                "largest x, y, and tilt"
            );
    }

    [TestMethod]
    public void TheSameRandomSourceSpraysTheSameParticles()
    {
        var a = Spray(Definition(spread: 5), seed: 7);
        var b = Spray(Definition(spread: 5), seed: 7);
        Run(a, 1, 10);
        Run(b, 1, 10);
        b.Particles.Select(p => p.Position).ToArray().Should().Equal(a.Particles.Select(p => p.Position).ToArray());
    }

    [TestMethod]
    public void AParticleIsGoneAtItsLifespan()
    {
        var spray = Spray(Definition(period: 100, lifespan: 1));
        First(spray);
        Run(spray, 0.9, 10);
        spray.Particles.Count.Should().Be(1);
        Run(spray, 0.1, 10);
        spray.Particles.Count.Should().Be(0);
    }

    [TestMethod]
    public void AParticleGrowsByTheExpansionRatePerSecondOfAge()
    {
        var spray = Spray(Definition(period: 100, expansion: 1.1));
        First(spray);
        Run(spray, 0.5, 10);
        spray.Size(2, spray.Particles.Single()).Should().BeApproximately(2 + 1.1 * 0.5, 1e-6);
    }

    [TestMethod]
    public void AParticleWhoseSizeReachesZeroOrLessIsNotDrawn()
    {
        var spray = Spray(Definition(period: 100, expansion: -1));
        First(spray);
        Run(spray, 1.5, 10);
        SprayEmitter
            .Drawn(spray.Size(2, spray.Particles.Single()), spray.Size(2, spray.Particles.Single()))
            .Should()
            .BeTrue();
        Run(spray, 0.5, 10);
        SprayEmitter
            .Drawn(spray.Size(2, spray.Particles.Single()), spray.Size(2, spray.Particles.Single()))
            .Should()
            .BeFalse();
    }

    [TestMethod]
    public void AnEmitterUnderAHiddenNodeSpawnsNothing()
    {
        var spray = Spray(Definition());
        Run(spray, 2, 10, showing: false);
        spray.Particles.Count.Should().Be(0);
    }

    [TestMethod]
    public void TheFirstParticleComesOneFiringPeriodAfterTheEmitterIsMade()
    {
        var spray = Spray(Definition(period: 0.11));
        Run(spray, 0.1, 50);
        spray.Particles.Count.Should().Be(0);
        Run(spray, 0.02, 50);
        spray.Particles.Count.Should().Be(1);
    }

    // The instance's particle list moves and ages every particle each frame (0x58cb60, 0x58b4f0), whatever the
    // emitter's node does; only the emitter's own step, which spawns, stops under a hidden node (0x580110).
    [TestMethod]
    public void LiveParticlesKeepMovingAndDieWhileTheirNodeIsHidden()
    {
        var spray = Spray(Definition(period: 100, lifespan: 2, velocity: 8));
        First(spray);
        Run(spray, 0.5, 10, showing: false);
        spray.Particles.Single().Age.Should().BeApproximately(0.5, 1e-6);
        spray.Particles.Single().Position.Z.Should().BeApproximately(4f, 1e-4f);
        Run(spray, 1.5, 10, showing: false);
        spray.Particles.Count.Should().Be(0);
    }

    [TestMethod]
    public void AHiddenNodeHoldsTheTimerUntilItShowsAgain()
    {
        var spray = Spray(Definition(period: 0.11));
        Run(spray, 0.06, 50);
        Run(spray, 1, 10, showing: false);
        Run(spray, 0.04, 50);
        spray.Particles.Count.Should().Be(0);
        Run(spray, 0.02, 50);
        spray.Particles.Count.Should().Be(1);
    }

    [TestMethod]
    public void ANodeShownAgainSpraysAgain()
    {
        var spray = Spray(Definition(period: 0.11));
        Run(spray, 1, 10, showing: false);
        Run(spray, 1, 10);
        spray.Particles.Count.Should().Be(8);
    }
}
