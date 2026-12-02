using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;

namespace OpenArmada.Tests;

[TestClass]
public class MapNameTests
{
    static readonly string[] Maps = { "bzn/2duel.bzn", "bzn/4mama.bzn" };

    [TestMethod]
    [DataRow("2duel")]
    [DataRow("2DUEL")]
    [DataRow("2Duel.bzn")]
    [DataRow("BZN/2DUEL.BZN")]
    [DataRow("bzn\\2duel")]
    public void ASpellingOfTheNameResolvesToTheInstallsMap(string spelling) =>
        MapName.Resolve(Maps, spelling).Name.Should().Be("bzn/2duel.bzn");

    [TestMethod]
    public void AnUnknownMapIsAProblemNamingItAndTheMapsOfTheInstall()
    {
        var r = MapName.Resolve(Maps, "nope");
        r.Name.Should().BeNull();
        r.Problem.Should().Contain("'nope'");
        r.Problem.Should().Contain("4mama");
    }
}
