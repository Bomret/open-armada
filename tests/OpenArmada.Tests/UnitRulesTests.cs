using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

// Which map objects are units, from definitions built in code (INV-0001).
[TestClass]
public class UnitRulesTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    Unit? Classify(string odf)
    {
        var files = new GameFileSystem(temp.MakeInstall(("addon/u.odf", odf)));

        return UnitRules.Classify(ResolvedDefinition.Resolve(files, "u.odf"));
    }

    [TestMethod]
    public void ADefinitionWithPhysicsAndNoStarbaseKeyIsAShipNamedByItsUnitName() =>
        Classify("physicsFile = \"u_p.odf\"\r\nunitName = \"Dreadnought\"")
            .Should()
            .Be(new Ship { Name = "Dreadnought" });

    [TestMethod]
    [DataRow("1")]
    [DataRow("1.0")]
    [DataRow("1f")]
    [DataRow("2")]
    public void AStarbaseKeyOtherThanZeroIsAStation(string value) =>
        Classify($"physicsFile = \"u_p.odf\"\r\nunitName = \"Base\"\r\nis_starbase = {value}")
            .Should()
            .Be(new Station { Name = "Base" });

    [TestMethod]
    public void AStarbaseKeyOfZeroIsAShip() =>
        Classify("physicsFile = \"u_p.odf\"\r\nunitName = \"Ship\"\r\nis_starbase = 0")
            .Should()
            .Be(new Ship { Name = "Ship" });

    [TestMethod]
    public void ADefinitionWithoutPhysicsIsNoUnit() =>
        Classify("unitName = \"Planet\"\r\nis_starbase = 1").Should().BeNull();
}
