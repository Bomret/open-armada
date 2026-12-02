using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

[TestClass]
public class CombatReadoutTests
{
    [TestMethod]
    public void TheLineShowsTheNameShieldsCurrentAndMaximumAndCrew()
    {
        var state = State(Profile(maxHealth: 120, crew: 80));
        state.Shields = 45.6;
        state.Crew = 79.2;
        CombatReadout
            .Line("Defiant", state)
            .Should()
            .Be(
                "Defiant  shields 46/120  crew 79  alert red  engines -  life support -  weapons -  shield generator -  sensors -"
            );
    }

    [TestMethod]
    public void TheLineShowsTheAlertStance()
    {
        var state = State(Profile());
        state.Alert = AlertStance.Yellow;
        CombatReadout.Line("Defiant", state).Should().Contain("  alert yellow  ");
    }

    [TestMethod]
    public void TheLineShowsEachSystemsHitPointsCurrentAndMaximumOrAbsent()
    {
        var state = State(Profile(systems: new[] { Sys("Engines", 5), Sys("Weapons", 8), Sys("Sensors", 0) }));
        state.Systems["Weapons"].HitPoints = 3.6;
        CombatReadout
            .Line("Defiant", state)
            .Should()
            .Contain("engines 5/5  life support -  weapons 3/8  shield generator -  sensors -");
    }

    [TestMethod]
    public void TheLineMarksADerelictUnit()
    {
        var state = State(Profile());
        CombatReadout.Line("Defiant", state).Contains("derelict").Should().BeFalse();
        state.Derelict = true;
        CombatReadout.Line("Defiant", state).EndsWith("  derelict").Should().BeTrue();
    }

    [TestMethod]
    public void TheLineFollowsTheStateAsItChanges()
    {
        var state = State(Profile(maxHealth: 100, crew: 10));
        var before = CombatReadout.Line("Defiant", state);
        state.Shields = 0;
        state.Crew = 3;
        CombatReadout.Line("Defiant", state).Should().NotBe(before);
        CombatReadout.Line("Defiant", state).Should().StartWith("Defiant  shields 0/100  crew 3  ");
    }
}
