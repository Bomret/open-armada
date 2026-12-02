using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;

namespace OpenArmada.Tests;

// Per-target values read from definitions built in code (INV-0001).
[TestClass]
public class TargetValueTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    TargetValue Read(string odf)
    {
        var files = new GameFileSystem(temp.MakeInstall(("addon/d.odf", odf)));

        return ResolvedDefinition.Resolve(files, "d.odf").GetTargetValue("damageBase");
    }

    const string Overridden = "damageBase = 30\r\n\t\"zmama.odf\" 2\r\n\t\"other.odf\" 5.5f\r\n";

    [TestMethod]
    public void AnUnnamedTargetGetsTheDefault() => Read(Overridden).For("fente.odf").Should().Be(30f);

    [TestMethod]
    public void ANamedTargetGetsItsOverride() => Read(Overridden).For("zmama.odf").Should().Be(2f);

    [TestMethod]
    public void ANameDifferingOnlyInCaseGetsTheDefault() => Read(Overridden).For("ZMAMA.odf").Should().Be(30f);

    [TestMethod]
    public void APlainValueHasNoOverrides()
    {
        var v = Read("damageBase = 30");
        v.Default.Should().Be(30f);
        v.Overrides.Count.Should().Be(0);
        v.Malformed.Should().BeFalse();
    }

    [TestMethod]
    public void ANameWithoutAValueFallsBackToTheDefaultAndIsAProblem()
    {
        var v = Read("damageBase = 30\r\n\t\"zmama.odf\" 2\r\n\t\"lonely.odf\"\r\n");
        v.For("zmama.odf").Should().Be(30f);
        v.Malformed.Should().BeTrue();
    }

    [TestMethod]
    public void AValueThatIsNoNumberFallsBackToTheDefaultAndIsAProblem()
    {
        var v = Read("damageBase = 30\r\n\t\"zmama.odf\" lots\r\n");
        v.For("zmama.odf").Should().Be(30f);
        v.Malformed.Should().BeTrue();
    }

    [TestMethod]
    public void ADefaultThatIsNoNumberThrows() =>
        FluentActions.Invoking(() => Read("damageBase = lots")).Should().ThrowExactly<DefinitionException>();
}
