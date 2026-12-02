using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The check of the systems' target hardpoints against the unit's model, as the class load makes it (0x460f30).
[TestClass]
public class TargetHardpointsTests
{
    static Sod Model(params string[] nodes) =>
        new() { Version = 1.8f, Nodes = nodes.Select(n => new Sod.Node { Name = n }).ToList() };

    [TestMethod]
    public void AHardpointTheModelLacksIsLeftOutAndNamedOnce()
    {
        var profile = Profile(
            systems:
            [
                Sys("Engines", targetHardpoints: ["hp01", "hp02", "hp09"]),
                Sys("Sensors", targetHardpoints: ["HP09", "hp02"]),
            ]
        );
        var (kept, missing) = TargetHardpoints.Keep(profile, Model("HP01", "hp02"));
        kept.Systems[0].TargetHardpoints.ToArray().Should().Equal(new[] { "hp01", "hp02" });
        kept.Systems[1].TargetHardpoints.ToArray().Should().Equal(new[] { "hp02" });
        missing.ToArray().Should().Equal(new[] { "hp09" });
    }

    [TestMethod]
    public void AModelWithEveryHardpointOrNoModelLeavesTheProfileAsItIs()
    {
        var profile = Profile(systems: [Sys("Engines", targetHardpoints: ["hp01"])]);
        TargetHardpoints.Keep(profile, Model("hp01")).Profile.Should().BeSameAs(profile);
        TargetHardpoints.Keep(profile, null).Profile.Should().BeSameAs(profile);
        TargetHardpoints.Keep(profile, null).Missing.Count.Should().Be(0);
    }
}
