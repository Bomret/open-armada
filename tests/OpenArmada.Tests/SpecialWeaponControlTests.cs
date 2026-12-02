using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The special-weapon gesture: the fire_special_<n> key, the click on the target, and the turning off, over a combat world
// built in code and the Input.map blocks of the reference install.
[TestClass]
public class SpecialWeaponControlTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    static string Block(int n) =>
        $"fire_special_{n} {{\n\t+ keyboard\tF{n}\n\t- keyboard \tControl\n\t- keyboard\tShift\n\t- keyboard\tAlt\n}}\n";

    static readonly string InputMap = string.Concat(Enumerable.Range(1, 6).Select(Block));

    static KeyChord F(int n) => new() { Key = $"F{n}" };

    sealed class Rig
    {
        public required CombatWorld World { get; init; }
        public required Dictionary<string, PlacedObject> Units { get; init; }
        public required SpecialWeaponControl Control { get; init; }
        public List<PlacedObject> Selected { get; } = [];

        public void Select(params string[] labels)
        {
            Selected.Clear();
            Selected.AddRange(labels.Select(l => Units[l]));
        }

        public bool Running(string label) => World.State(Units[label])!.SpecialOrder != null;
    }

    static SpecialWeaponProfile Hold() =>
        new()
        {
            Slot = 4,
            Range = 300,
            EnergyCost = 50,
            TargetRange = 300,
            LifeSpan = 30,
            BoardingSize = 20,
            BoardingInterval = 1,
            BoardingDelay = 1,
        };

    Rig Build(bool bound = true)
    {
        var cubes = new[] { ("cube", 1, 0f), ("cube2", 1, 10f) };
        var others = new[] { ("enemy", 2, 100f), ("friend", 1, 110f), ("neutral", 0, 120f), ("station", 2, 130f) };
        var units = cubes.Concat(others).ToDictionary(s => s.Item1, s => Placed(s.Item1, s.Item2, s.Item3));
        var world = new CombatWorld(
            new UnitPoses(units.Values),
            units.Select(u => new CombatUnit
            {
                Unit = u.Value,
                Profile = u.Key.StartsWith("cube")
                    ? Profile(maxSpecialEnergy: 1000) with
                    {
                        SpecialWeapons = [Hold()],
                    }
                    : Profile(),
                DefinitionName = u.Key + ".odf",
                Radius = 0,
                Mobile = false,
                Starbase = u.Key == "station",
            }),
            1,
            () => 0,
            (_, _, pose) => pose.Position
        );
        var bindings = AlertBindings.Read(
            new GameFileSystem(temp.MakeInstall(bound ? [("Input.map", InputMap)] : [("other.txt", "x")])),
            _ => { }
        );
        Rig? rig = null;
        rig = new Rig
        {
            World = world,
            Units = units,
            Control = new SpecialWeaponControl(world, bindings, () => rig!.Selected),
        };

        return rig;
    }

    [TestMethod]
    public void TheKeyThenAClickOnAnEnemyShipStartsTheBeamOfEverySelectedCubeThatHasTheWeapon()
    {
        var r = Build();
        r.Select("cube", "cube2");
        r.Control.Pressed(F(4), false).Should().BeTrue();
        r.Control.Pending.Should().BeTrue();
        r.Running("cube").Should().BeFalse();
        r.Control.Click(r.Units["enemy"]).Should().BeTrue();
        r.Control.Pending.Should().BeFalse();
        r.Running("cube").Should().BeTrue();
        r.Running("cube2").Should().BeTrue();
        r.Selected.Should().Equal(new[] { r.Units["cube"], r.Units["cube2"] });
    }

    [TestMethod]
    public void AKeyNoSelectedUnitHasAWeaponForDoesNothing()
    {
        var r = Build();
        r.Select("cube");
        r.Control.Pressed(F(3), false).Should().BeFalse();
        r.Control.Pending.Should().BeFalse();
        r.Select("enemy");
        r.Control.Pressed(F(4), false).Should().BeFalse();
        r.Control.Pending.Should().BeFalse();
        r.Select();
        r.Control.Pressed(F(4), false).Should().BeFalse();
        r.Control.Pressed(new KeyChord { Key = "T" }, false).Should().BeFalse();
    }

    [TestMethod]
    public void AClickOnAFriendlyANeutralAStationOrTheCubeItselfStartsNothingAndEndsTheMode()
    {
        foreach (var target in new[] { "friend", "neutral", "station", "cube" })
        {
            var r = Build();
            r.Select("cube");
            r.Control.Pressed(F(4), false);
            r.Control.Click(r.Units[target]).Should().BeTrue(target);
            r.Control.Pending.Should().BeFalse(target);
            r.Running("cube").Should().BeFalse(target);
        }
    }

    [TestMethod]
    public void AClickOnEmptySpaceStartsNothingAndKeepsTheModeUntilAUnitIsClicked()
    {
        var r = Build();
        r.Select("cube");
        r.Control.Pressed(F(4), false);
        r.Control.Click(null).Should().BeTrue();
        r.Control.Pending.Should().BeTrue();
        r.Running("cube").Should().BeFalse();
        r.Control.Click(r.Units["enemy"]);
        r.Running("cube").Should().BeTrue();
    }

    [TestMethod]
    public void TheKeyAgainTurnsARunningBeamOffAndEntersNoMode()
    {
        var r = Build();
        r.Select("cube");
        r.Control.Pressed(F(4), false);
        r.Control.Click(r.Units["enemy"]);
        r.Control.Pressed(F(4), false).Should().BeTrue();
        r.Running("cube").Should().BeFalse();
        r.Control.Pending.Should().BeFalse();
        r.World.State(r.Units["cube"])!.SpecialEnergy.Should().BeApproximately(950, 1e-9);
    }

    [TestMethod]
    public void ASelectionChangeOrARightClickEndsTheModeAndAKeyRepeatDoesNothing()
    {
        var r = Build();
        r.Select("cube");
        r.Control.Pressed(F(4), true).Should().BeFalse();
        r.Control.Pending.Should().BeFalse();
        r.Control.Pressed(F(4), false);
        r.Control.SelectionChanged();
        r.Control.Pending.Should().BeFalse();
        r.Control.Pressed(F(4), false);
        r.Control.RightClick().Should().BeTrue();
        r.Control.Pending.Should().BeFalse();
        r.Control.RightClick().Should().BeFalse();
        r.Control.Click(r.Units["enemy"]).Should().BeFalse();
    }

    [TestMethod]
    public void AnUnboundKeyDoesNothing()
    {
        var r = Build(bound: false);
        r.Select("cube");
        r.Control.Pressed(F(4), false).Should().BeFalse();
        r.Control.Pending.Should().BeFalse();
    }
}
