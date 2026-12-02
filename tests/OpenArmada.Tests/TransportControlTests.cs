using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Assets;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The transport gesture: the chord, the mode, the click, and the cursor choice, over a combat world built in code. The
// transporter values are the stock ones (range 500).
[TestClass]
public class TransportControlTests
{
    readonly TempInstall temp = new();

    [TestCleanup]
    public void CleanUp() => temp.CleanUp();

    sealed record Spec(string Label, int Team, float X, float Crew = 100, float Shields = 0);

    sealed class Rig
    {
        public required CombatWorld World { get; init; }
        public required Dictionary<string, PlacedObject> Units { get; init; }
        public required TransportControl Control { get; init; }
        public List<PlacedObject> Selected { get; } = [];

        public void Select(params string[] labels)
        {
            Selected.Clear();
            Selected.AddRange(labels.Select(l => Units[l]));
        }

        public bool Transporting(string label) => World.State(Units[label])!.Transporting;
    }

    const string Input =
        "transport {\n\t+ keyboard\tT\n\t- keyboard \tControl\n\t- keyboard\tShift\n\t- keyboard\tAlt\n}\n";

    static readonly KeyChord T = new() { Key = "T" };

    Rig Build(bool bound, params Spec[] specs)
    {
        var units = specs.ToDictionary(s => s.Label, s => Placed(s.Label, s.Team, s.X));
        var world = new CombatWorld(
            new UnitPoses(units.Values),
            specs.Select(s => new CombatUnit
            {
                Unit = units[s.Label],
                Profile = Profile(maxHealth: s.Shields, crew: s.Crew),
                DefinitionName = s.Label + ".odf",
                Radius = 0,
                Mobile = false,
            }),
            1,
            () => 0,
            (_, _, pose) => pose.Position
        );
        var bindings = AlertBindings.Read(
            new GameFileSystem(temp.MakeInstall(bound ? [("Input.map", Input)] : [("other.txt", "x")])),
            _ => { }
        );
        Rig? rig = null;
        var control = new TransportControl(world, bindings, () => rig!.Selected);
        rig = new Rig
        {
            World = world,
            Units = units,
            Control = control,
        };

        return rig;
    }

    Rig Standard(bool bound = true) =>
        Build(
            bound,
            new Spec("a", 1, 0),
            new Spec("b", 1, 10),
            new Spec("enemy", 2, 100),
            new Spec("full", 1, 50),
            new Spec("far", 2, 2000),
            new Spec("shielded", 2, 120, Shields: 50)
        );

    [TestMethod]
    public void TheChordWithUnitsSelectedEntersTheModeAndTheClickOrdersEachUnitThatTakesIt()
    {
        var r = Standard();
        r.Select("a", "b");
        r.Control.Pressed(T, false).Should().BeTrue();
        r.Control.Pending.Should().BeTrue();
        r.Control.Click(r.Units["enemy"]).Should().BeTrue();
        r.Control.Pending.Should().BeFalse();
        r.Transporting("a").Should().BeTrue();
        r.Transporting("b").Should().BeTrue();
        r.Selected.Should().Equal(new[] { r.Units["a"], r.Units["b"] });
    }

    [TestMethod]
    public void AUnitThatCannotTakeTheOrderGetsNoneWhileTheOthersDo()
    {
        var r = Build(true, new Spec("weak", 1, 0, Crew: 9), new Spec("strong", 1, 10), new Spec("enemy", 2, 100));
        r.Select("weak", "strong");
        r.Control.Pressed(T, false);
        r.Control.Click(r.Units["enemy"]);
        r.Transporting("weak").Should().BeFalse();
        r.Transporting("strong").Should().BeTrue();
    }

    [TestMethod]
    public void AClickOnAnInvalidTargetEndsTheModeAndGivesNoOrder()
    {
        var r = Standard();
        r.Select("a");
        r.Control.Pressed(T, false);
        r.Control.Click(r.Units["full"]).Should().BeTrue();
        r.Control.Pending.Should().BeFalse();
        r.Transporting("a").Should().BeFalse();
    }

    [TestMethod]
    public void AClickOnEmptySpaceKeepsTheModeAndGivesNoOrder()
    {
        var r = Standard();
        r.Select("a");
        r.Control.Pressed(T, false);
        r.Control.Click(null).Should().BeTrue();
        r.Control.Pending.Should().BeTrue();
        r.Transporting("a").Should().BeFalse();
        r.Selected.Should().Equal(new[] { r.Units["a"] });
    }

    [TestMethod]
    public void AClickOutsideTheModeIsNotTakenAndGivesNoOrder()
    {
        var r = Standard();
        r.Select("a");
        r.Control.Click(r.Units["enemy"]).Should().BeFalse();
        r.Transporting("a").Should().BeFalse();
    }

    [TestMethod]
    public void ASelectionChangeEndsTheMode()
    {
        var r = Standard();
        r.Select("a");
        r.Control.Pressed(T, false);
        r.Control.SelectionChanged();
        r.Control.Pending.Should().BeFalse();
    }

    [TestMethod]
    public void ARightClickInTheModeEndsItAndIsTakenSoItGivesNoMoveOrAttackOrder()
    {
        var r = Standard();
        r.Select("a");
        r.Control.Pressed(T, false);
        r.Control.RightClick().Should().BeTrue();
        r.Control.Pending.Should().BeFalse();
    }

    [TestMethod]
    public void ARightClickOutsideTheModeIsLeftToTheOrders()
    {
        var r = Standard();
        r.Select("a");
        r.Control.RightClick().Should().BeFalse();
    }

    [TestMethod]
    public void TheChordOnATransportingUnitCancelsItsTransportAndEntersNoMode()
    {
        var r = Standard();
        r.World.Transport(r.Units["a"], r.Units["enemy"]);
        r.Select("a");
        r.Control.Pressed(T, false).Should().BeTrue();
        r.Transporting("a").Should().BeFalse();
        r.Control.Pending.Should().BeFalse();
    }

    [TestMethod]
    public void TheChordOnAMixedSelectionCancelsTheTransportingUnitsAndEntersTheModeForTheIdleOnes()
    {
        var r = Standard();
        r.World.Transport(r.Units["a"], r.Units["enemy"]);
        r.Select("a", "b");
        r.Control.Pressed(T, false).Should().BeTrue();
        r.Transporting("a").Should().BeFalse();
        r.Control.Pending.Should().BeTrue();
        r.Control.Click(r.Units["enemy"]).Should().BeTrue();
        r.Transporting("a").Should().BeFalse();
        r.Transporting("b").Should().BeTrue();
    }

    [TestMethod]
    public void TheChordCancelsOnlyTheSelectedUnitsThatAreTransporting()
    {
        var r = Standard();
        r.World.Transport(r.Units["a"], r.Units["enemy"]);
        r.World.Transport(r.Units["b"], r.Units["enemy"]);
        r.Select("a");
        r.Control.Pressed(T, false);
        r.Transporting("a").Should().BeFalse();
        r.Transporting("b").Should().BeTrue();
    }

    [TestMethod]
    public void AKeyRepeatEchoDoesNothing()
    {
        var r = Standard();
        r.Select("a");
        r.Control.Pressed(T, true).Should().BeFalse();
        r.Control.Pending.Should().BeFalse();
        r.Control.Pressed(T, false);
        r.Control.Pressed(T, true).Should().BeFalse();
        r.Control.Pending.Should().BeTrue();
    }

    [TestMethod]
    public void TheChordWithNothingSelectedOrAnotherKeyOrNoBindingDoesNothing()
    {
        var r = Standard();
        r.Control.Pressed(T, false).Should().BeFalse();
        r.Control.Pending.Should().BeFalse();
        r.Select("a");
        r.Control.Pressed(new KeyChord { Key = "G" }, false).Should().BeFalse();
        var unbound = Standard(bound: false);
        unbound.Select("a");
        unbound.Control.Pressed(T, false).Should().BeFalse();
        unbound.Control.Pending.Should().BeFalse();
    }

    [TestMethod]
    public void TheCursorIsTheDefaultOutsideTheModeWhateverIsHovered()
    {
        var r = Standard();
        r.Select("a");
        r.Control.Cursor(r.Units["enemy"]).Should().Be(TransportCursor.Default);
    }

    [TestMethod]
    public void TheCursorIsTransportOverAnAcceptedUnitAndNoTransportOverAnyOther()
    {
        var r = Standard();
        r.Select("a");
        r.Control.Pressed(T, false);
        r.Control.Cursor(r.Units["enemy"]).Should().Be(TransportCursor.Transport);
        r.Control.Cursor(r.Units["full"]).Should().Be(TransportCursor.NoTransport, "a full friendly unit");
        r.Control.Cursor(r.Units["far"]).Should().Be(TransportCursor.NoTransport, "beyond TRANSPORTER_RANGE");
        r.Control.Cursor(r.Units["shielded"]).Should().Be(TransportCursor.NoTransport, "a hostile with shields");
        r.Control.Cursor(null).Should().Be(TransportCursor.Default, "no unit under the cursor");
    }

    [TestMethod]
    public void TheCursorIsTransportAtExactlyTheRangeAndNoTransportJustBeyond()
    {
        var r = Build(true, new Spec("a", 1, 0), new Spec("edge", 2, 500), new Spec("beyond", 2, 500.5f));
        r.Select("a");
        r.Control.Pressed(T, false);
        r.Control.Cursor(r.Units["edge"]).Should().Be(TransportCursor.Transport, "at TRANSPORTER_RANGE");
        r.Control.Cursor(r.Units["beyond"]).Should().Be(TransportCursor.NoTransport, "past TRANSPORTER_RANGE");
    }

    [TestMethod]
    public void TheCursorIsTransportWhenAnySelectedUnitAcceptsTheHoveredUnit()
    {
        var r = Build(true, new Spec("weak", 1, 0, Crew: 9), new Spec("strong", 1, 10), new Spec("enemy", 2, 100));
        r.Select("weak", "strong");
        r.Control.Pressed(T, false);
        r.Control.Cursor(r.Units["enemy"]).Should().Be(TransportCursor.Transport);
    }
}
