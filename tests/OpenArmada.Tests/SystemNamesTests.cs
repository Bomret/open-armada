using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Formats;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

[TestClass]
public class SystemNamesTests
{
    [TestMethod]
    [DataRow(HitLocation.Engines)]
    [DataRow(HitLocation.LifeSupport)]
    [DataRow(HitLocation.Weapons)]
    [DataRow(HitLocation.ShieldGenerator)]
    [DataRow(HitLocation.Sensors)]
    public void TheSystemAtTheIndexOfAHitLocationIsNamedAfterIt(HitLocation location)
    {
        SystemNames.All[(int)location].Should().Be(location.ToString());
    }

    [TestMethod]
    public void ThereIsOneNameForEachShipSystemLocation()
    {
        SystemNames.All.Length.Should().Be((int)HitLocation.Hull);
    }
}
