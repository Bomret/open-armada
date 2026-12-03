using System;
using System.Collections.Generic;
using System.Linq;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenArmada.Sandbox;
using static OpenArmada.Tests.CombatFixtures;

namespace OpenArmada.Tests;

// The change count of the unit history (ADR 0013): what Count answers, of every kind and of one. The history is built
// through its internal constructor with a snapshot of its own, so the tests hold whatever the combat world records.
[TestClass]
public class UnitHistoryCountTests
{
    static (UnitHistory History, UnitCombatState A, UnitCombatState B) Rig(
        Func<UnitCombatState, bool>? unreadable = null
    )
    {
        var a = Placed("a", 1, 0);
        var b = Placed("b", 2, 100);
        var world = new CombatWorld(
            new UnitPoses([a, b]),
            new[] { a, b }.Select(o => new CombatUnit
            {
                Unit = o,
                Profile = Profile(maxHealth: 100, hull: 0),
                DefinitionName = o.Label + ".odf",
                Radius = 0,
                Mobile = false,
            }),
            1,
            () => 0,
            (_, _, pose) => pose.Position
        );
        var (sa, sb) = (world.State(a)!, world.State(b)!);
        var history = new UnitHistory(
            (u, _, _) =>
                unreadable?.Invoke(u) == true
                    ? throw new InvalidOperationException("unreadable")
                    : [("shields", $"{u.Shields}"), ("crew", $"{u.Crew}")],
            () => 0
        );
        history.Enter(sa);
        history.Enter(sb);
        return (history, sa, sb);
    }

    static readonly ChangeKind[] Kinds = [ChangeKind.Hit, ChangeKind.Regain, ChangeKind.Sustain, ChangeKind.Repair];

    [TestMethod]
    public void TheCountOfEveryKindAndOfEachKindIsTheNumberOfTheUnitsChangesAfterItsEntry()
    {
        var (history, sa, sb) = Rig();
        for (var i = 0; i < 200; i++)
        {
            var kind = Kinds[i % Kinds.Length];
            history.Record(kind, Cause.None, [sa, sb], () => sa.Shields -= 1);
            if (i % 3 == 0)
            {
                history.Record(kind, Cause.None, sb, () => sb.Crew -= 1);
            }

            history.Record(ChangeKind.Think, Cause.None, sa, () => { }); // changes nothing, records nothing
        }

        foreach (var tag in new[] { "a-1", "b-1" })
        {
            var after = history.ChangesOf(tag).Skip(1).ToList();
            history.Count(tag).Should().Be(after.Count, tag);
            foreach (var kind in Enum.GetValues<ChangeKind>())
            {
                history.Count(tag, kind).Should().Be(after.Count(c => c.Kind == kind), $"{tag} {kind}");
            }

            history.Count(tag).Should().Be(Enum.GetValues<ChangeKind>().Sum(k => history.Count(tag, k)), tag);
        }

        (history.Count("a-1"), history.Count("a-1", ChangeKind.Hit), history.Count("b-1")).Should().Be((200, 50, 67));
    }

    [TestMethod]
    public void TheCountIsZeroForAnUnknownTagAndForTheEntryKind()
    {
        var (history, sa, _) = Rig();
        history.Record(ChangeKind.Hit, Cause.None, sa, () => sa.Shields -= 10);
        history.Record(ChangeKind.Enter, Cause.None, sa, () => sa.Crew -= 1); // kept, but an entry is never counted

        (history.Count("nobody"), history.Count("nobody", ChangeKind.Hit)).Should().Be((0, 0));
        (history.Count("a-1", ChangeKind.Enter), history.Count("a-1")).Should().Be((0, 1));
    }

    [TestMethod]
    public void AUnitWhoseEntrySnapshotFailedKeepsNoChangesAndCountsZero()
    {
        var broken = true;
        var (history, sa, sb) = Rig(u => broken && u.Tag == "b-1");
        broken = false; // the entry failed; later snapshots read
        history.Record(ChangeKind.Hit, Cause.None, [sa, sb], () => (sa.Shields, sb.Shields) = (90, 90));

        (history.Count("b-1"), history.Count("b-1", ChangeKind.Hit), history.Count("a-1")).Should().Be((0, 0, 1));
    }

    [TestMethod]
    public void ARemovedUnitKeepsItsCount()
    {
        var (history, sa, _) = Rig();
        history.Record(ChangeKind.Hit, Cause.None, sa, () => sa.Shields -= 10);
        history.Record(ChangeKind.Removal, Cause.None, sa, () => sa.Crew = 0);
        history.Record(ChangeKind.Regain, Cause.None, [], () => { }); // the world goes on without it

        (history.Count("a-1"), history.Count("a-1", ChangeKind.Removal), history.Count("a-1", ChangeKind.Hit))
            .Should()
            .Be((2, 1, 1));
    }
}
