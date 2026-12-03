using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using OpenArmada.Diagnostics;

namespace OpenArmada.Sandbox;

/// <summary>
/// What made a change: the unit's entry into the combat world or one combat rule or order. The set is closed; a rule
/// that changes a unit adds its member here. The name a play script and the history file print is the member's name in
/// lower case with a hyphen before each further capital (<c>BlackHole</c> prints <c>black-hole</c>).
/// </summary>
public enum ChangeKind
{
    /// <summary>The unit entered the combat world; the change holds every recorded field.</summary>
    Enter,

    /// <summary>A shot landed on the unit.</summary>
    Hit,

    /// <summary>A black hole swallowed the unit.</summary>
    Swallow,

    /// <summary>The unit's dying phase ended and it left the world.</summary>
    Removal,

    /// <summary>One tick of a unit's transport: its crew left with a party, its transport order ended, or both.</summary>
    Transport,

    /// <summary>A boarding party landed on the unit without capturing it.</summary>
    Boarding,

    /// <summary>A boarding party landed and captured the unit: it changed team and race and its order ended.</summary>
    Capture,

    /// <summary>A player order the world accepted: attack, move, group move, transport, cancel transport, special weapon.</summary>
    Order,

    /// <summary>The player set the unit's alert stance.</summary>
    Alert,

    /// <summary>The unit AI's tick: its pick of a target, and an order it dropped.</summary>
    Think,

    /// <summary>The unit's own flight ended an order (its position, velocity, and orientation are no part of it).</summary>
    Flight,

    /// <summary>A unit without thrust lost its move order.</summary>
    OrderEnd,

    /// <summary>The unit's tick of regaining shields and special energy.</summary>
    Regain,

    /// <summary>The unit's tick of repairing its damaged systems.</summary>
    Repair,

    /// <summary>The unit's tick of life-support crew loss.</summary>
    Sustain,

    /// <summary>One shooter's tick of a running special weapon, or its end.</summary>
    Special,

    /// <summary>A black hole's gravity pulled the ship, which has no thrust.</summary>
    Pull,

    /// <summary>An obstacle or a black hole's ring pushed the ship out.</summary>
    PushOut,

    /// <summary>A collision with another unit separated the ship.</summary>
    Separation,
}

/// <summary>
/// Which of a unit's recorded fields an application is compared on: every field, or only the ones its rule can write,
/// which spares the per-tick rules the full snapshot (INV-0019). A scope that can change a derived field (the stored
/// fields it depends on change) also reads <see cref="Derived"/>, but only once one of its own fields changed.
/// </summary>
internal enum RecordScope
{
    /// <summary>Every recorded field.</summary>
    All,

    /// <summary>The attack order, the target, and the move order: the unit's think, order end, and flight.</summary>
    Controls,

    /// <summary>The shields and the special energy: the regain.</summary>
    Regain,

    /// <summary>The shields, the crew, and <c>derelict</c>, and the derived fields: life-support loss and its crew check.</summary>
    Sustain,

    /// <summary>Each system's hit points and <c>.destroyed</c>, and the derived fields: the repair.</summary>
    Repair,

    /// <summary>The velocity: a black hole's pull.</summary>
    Pull,

    /// <summary>
    /// The position, the velocity, the orientation, and the move order: the push route of a push-out or a separation, a
    /// separation's collision turn, and the move a push ends.
    /// </summary>
    Push,

    /// <summary>
    /// The fields derived from others: <c>immobile</c>, <c>coasting</c>, <c>shieldDown</c>, and <c>damage</c>. No
    /// application is compared on it alone.
    /// </summary>
    Derived,
}

/// <summary>
/// The root of a cause's chain: a player order, or a rule acting on its own. The set is closed; the order or rule a
/// change starts from adds its member here. Printed like <see cref="ChangeKind"/>.
/// </summary>
public enum CauseRoot
{
    /// <summary>No cause: the unit's entry.</summary>
    None,

    /// <summary>The player's attack order on the unit that fired.</summary>
    Attack,

    /// <summary>The automatic pick of a target.</summary>
    Pick,

    /// <summary>A black hole acting on its own.</summary>
    BlackHole,

    /// <summary>The player's move order.</summary>
    Move,

    /// <summary>The player's group move order, one for each ship that took it; one ship that takes it records <see cref="Move"/>.</summary>
    GroupMove,

    /// <summary>The player's transport order on the unit that sent the party.</summary>
    Transport,

    /// <summary>The player's order to cancel a transport.</summary>
    CancelTransport,

    /// <summary>The player's special-weapon order, on or off.</summary>
    SpecialWeapon,

    /// <summary>The player's alert stance.</summary>
    Alert,

    /// <summary>A ship's own flight, acting on its own.</summary>
    Flight,

    /// <summary>The coasting clear of a move order, acting on its own.</summary>
    OrderEnd,

    /// <summary>A unit's regain of shields and special energy acting on its own.</summary>
    Regain,

    /// <summary>A unit's repair acting on its own.</summary>
    Repair,

    /// <summary>A unit's life-support loss acting on its own.</summary>
    Sustain,

    /// <summary>The push-out of a ship from an obstacle or a black hole's ring.</summary>
    PushOut,

    /// <summary>The separation of two colliding units.</summary>
    Separation,
}

/// <summary>
/// What a change came from. <c>Ordered</c> is the unit tag of the unit a player order was given to (null for a rule
/// acting on its own); <c>Actor</c> is the unit tag of the unit that acted, or <c>black-hole:&lt;n&gt;</c> for the
/// plan's n-th black hole, which has no tag (null where nothing acted).
/// </summary>
public readonly record struct Cause(CauseRoot Root, string? Ordered = null, string? Actor = null)
{
    /// <summary>The cause of a unit's entry.</summary>
    public static Cause None => default;

    /// <summary>The root, with the ordered unit in brackets: <c>attack(kvorcha-1)</c>, <c>pick</c>.</summary>
    public string RootName => UnitHistory.Name(Root) + (Ordered == null ? "" : $"({Ordered})");

    /// <summary>The cause as the history file prints it: <c>cause=&lt;root&gt; actor=&lt;actor or none&gt;</c>.</summary>
    public override string ToString() => $"cause={RootName} actor={Actor ?? "none"}";
}

/// <summary>One field a change wrote: its name and its value before and after, as the history prints them.</summary>
/// <param name="Field">The recorded field's name.</param>
/// <param name="Old">The value before; empty in an entry change, which has no value before.</param>
/// <param name="New">The value after.</param>
public readonly record struct FieldChange(string Field, string Old, string New);

/// <summary>One entry of the <see cref="UnitHistory"/>.</summary>
/// <param name="Tick">The world tick the change happened in.</param>
/// <param name="Unit">The tag of the unit it changed.</param>
/// <param name="Kind">What made it.</param>
/// <param name="Cause">What it came from.</param>
/// <param name="Fields">The fields it wrote, in the order of the unit's recorded fields.</param>
public sealed record Change(long Tick, string Unit, ChangeKind Kind, Cause Cause, IReadOnlyList<FieldChange> Fields)
{
    /// <summary>The change as one history line: <c>tick=&lt;n&gt; unit=&lt;tag&gt; &lt;kind&gt; cause=... actor=... field=old-&gt;new...</c>.</summary>
    public override string ToString() =>
        $"tick={Tick} unit={Unit} {UnitHistory.Name(Kind)} {Cause} "
        + string.Join(' ', Fields.Select(f => $"{f.Field}={f.Old}->{f.New}"));
}

/// <summary>
/// The record of every change the combat rules made to the units of one run (ADR 0013), in the order they happened.
/// A rule that changes units runs through <see cref="Record"/>, which compares each unit's recorded fields before and
/// after the one application and records a change for each unit that differs. The snapshot only reads fields: it draws
/// no random number, and no rule reads the history (INV-0016).
/// </summary>
public sealed class UnitHistory
{
    readonly Func<
        UnitCombatState,
        RecordScope,
        IReadOnlyList<(string Field, string Value)>?,
        IReadOnlyList<(string Field, string Value)>
    > _snapshot;
    readonly Func<long> _tick;
    readonly List<string> _order = [];
    readonly Dictionary<string, List<Change>> _changes = [];

    // Per unit: the number of its changes after its entry, one slot per kind, and the total in the last slot.
    readonly Dictionary<string, int[]> _counts = [];

    // Per unit: each recorded field's place in its entry, the order every change lists its fields in.
    readonly Dictionary<string, Dictionary<string, int>> _places = [];
    static readonly int Total = Enum.GetValues<ChangeKind>().Length;
    readonly HashSet<(string Unit, Type Fault)> _faults = [];

    /// <summary>
    /// <c>snapshot</c> reads the recorded fields of a unit in a fixed order, those of the scope it is given; for
    /// <see cref="RecordScope.Derived"/> it may be given the fields an earlier snapshot of the unit read, and reads the
    /// derived fields as they were with those (null: as they are). <c>tick</c> reads the world tick.
    /// </summary>
    internal UnitHistory(
        Func<
            UnitCombatState,
            RecordScope,
            IReadOnlyList<(string Field, string Value)>?,
            IReadOnlyList<(string Field, string Value)>
        > snapshot,
        Func<long> tick
    )
    {
        _snapshot = snapshot;
        _tick = tick;
    }

    /// <summary>The name a kind prints as.</summary>
    internal static string Name(ChangeKind kind) => Kebab(kind.ToString());

    /// <summary>The name a root prints as.</summary>
    internal static string Name(CauseRoot root) => Kebab(root.ToString());

    /// <summary>The kind whose printed name is <c>name</c>, or null.</summary>
    public static ChangeKind? KindNamed(string name) =>
        Enum.GetValues<ChangeKind>().Cast<ChangeKind?>().FirstOrDefault(k => Name(k!.Value) == name);

    static string Kebab(string member)
    {
        var text = new StringBuilder();
        foreach (var c in member)
        {
            if (char.IsUpper(c) && text.Length > 0)
            {
                text.Append('-');
            }

            text.Append(char.ToLowerInvariant(c));
        }

        return text.ToString();
    }

    /// <summary>Opens the unit's history with its entry change, which holds every recorded field.</summary>
    internal void Enter(UnitCombatState unit)
    {
        if (Take(unit, RecordScope.All) is not { } fields)
            return;
        _order.Add(unit.Tag);
        _changes[unit.Tag] =
        [
            new Change(
                _tick(),
                unit.Tag,
                ChangeKind.Enter,
                Cause.None,
                fields.Select(f => new FieldChange(f.Field, "", f.Value)).ToList()
            ),
        ];
        _counts[unit.Tag] = new int[Total + 1];
        _places[unit.Tag] = fields.Select((f, i) => (f.Field, i)).ToDictionary(f => f.Field, f => f.i);
    }

    /// <summary>Runs <c>application</c> on one unit and records its change; see the overload for several units.</summary>
    internal void Record(
        ChangeKind kind,
        Cause cause,
        UnitCombatState unit,
        Action application,
        RecordScope scope = RecordScope.All,
        bool nextTick = false
    ) => Record(kind, cause, [unit], application, scope, nextTick);

    /// <summary>
    /// Runs <c>application</c>, one call of one rule or order, and records one change of <c>kind</c> for each of
    /// <c>units</c> whose recorded fields it changed, in the order given and holding every field it wrote. An
    /// application that changes none records nothing. An application that throws is recorded for what it wrote before
    /// it threw, and the exception goes on. A snapshot that cannot be read records nothing for that unit and is logged once
    /// per unit and exception type.
    /// <c>scope</c> limits the fields compared to those the application can write. Under
    /// <see cref="RecordScope.Sustain"/> and <see cref="RecordScope.Repair"/>, a unit whose compared fields changed also
    /// has its derived fields compared, their values before read with the scope's fields as its first snapshot held
    /// them (INV-0019). <c>nextTick</c> stamps the change
    /// with the tick after the world's current one, for an order given between steps, which takes effect in the next
    /// tick before that tick's rules run.
    /// </summary>
    internal void Record(
        ChangeKind kind,
        Cause cause,
        IReadOnlyList<UnitCombatState> units,
        Action application,
        RecordScope scope = RecordScope.All,
        bool nextTick = false
    )
    {
        var before = units.Select(u => Take(u, scope)).ToList();
        try
        {
            application();
        }
        finally
        {
            for (var i = 0; i < units.Count; i++)
            {
                if (
                    before[i] is { } was
                    && Take(units[i], scope) is { } now
                    && _changes.TryGetValue(units[i].Tag, out var list)
                )
                {
                    var fields = new List<FieldChange>();
                    for (var f = 0; f < now.Count; f++)
                    {
                        if (was[f].Value != now[f].Value)
                        {
                            fields.Add(new FieldChange(now[f].Field, was[f].Value, now[f].Value));
                        }
                    }

                    if (fields.Count > 0 && scope is RecordScope.Sustain or RecordScope.Repair)
                    {
                        // a derived field changes only with the fields it derives from, so it is read only now, as it
                        // was with the fields before the application and as it is
                        if (
                            Take(units[i], RecordScope.Derived, was) is not { } then
                            || Take(units[i], RecordScope.Derived) is not { } derived
                        )
                            continue;
                        for (var f = 0; f < derived.Count; f++)
                        {
                            if (then[f].Value != derived[f].Value)
                            {
                                fields.Add(new FieldChange(derived[f].Field, then[f].Value, derived[f].Value));
                            }
                        }

                        var places = _places[units[i].Tag];
                        fields.Sort((a, b) => places[a.Field].CompareTo(places[b.Field]));
                    }

                    if (fields.Count > 0)
                    {
                        list.Add(new Change(_tick() + (nextTick ? 1 : 0), units[i].Tag, kind, cause, fields));
                        if (kind != ChangeKind.Enter) // the entry is never counted
                        {
                            var counts = _counts[units[i].Tag];
                            counts[(int)kind]++;
                            counts[Total]++;
                        }
                    }
                }
            }
        }
    }

    // The unit's recorded fields, or null when they cannot be read.
    IReadOnlyList<(string Field, string Value)>? Take(
        UnitCombatState unit,
        RecordScope scope,
        IReadOnlyList<(string Field, string Value)>? was = null
    )
    {
        try
        {
            return _snapshot(unit, scope, was);
        }
        catch (Exception e) // one unit's unreadable snapshot never stops the history of the others (INV-0002, INV-0007)
        {
            // reported once per unit and exception type, however often the snapshot fails again (INV-0002)
            if (_faults.Add((unit.Tag, e.GetType())))
            {
                Log.Error(Area.Combat, $"unit history of {unit.Tag} could not read its fields: {e.Message}");
            }

            return null;
        }
    }

    /// <summary>The changes of the unit with the tag, entry first; none for an unknown tag.</summary>
    public IReadOnlyList<Change> ChangesOf(string tag) => _changes.GetValueOrDefault(tag) ?? [];

    /// <summary>
    /// The number of the unit's changes after its entry, of one kind or of every kind; 0 for an unknown tag and for the
    /// entry kind. It reads counts kept as changes are recorded, so its cost does not grow with the unit's changes.
    /// </summary>
    public int Count(string tag, ChangeKind? kind = null) =>
        _counts.TryGetValue(tag, out var counts) ? counts[kind is { } k ? (int)k : Total] : 0;

    /// <summary>
    /// The history file's text: the units in the order they entered, each unit's changes in the order they happened, one
    /// <see cref="Change"/> line each, <c>\n</c>-terminated.
    /// </summary>
    public string Text()
    {
        var text = new StringBuilder();
        foreach (var tag in _order)
        {
            foreach (var change in _changes[tag])
            {
                text.Append(change).Append('\n');
            }
        }

        return text.ToString();
    }
}
