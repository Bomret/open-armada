using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenArmada.Formats;

namespace OpenArmada.Sandbox;

/// <summary>
/// The fields of a unit the <see cref="UnitHistory"/> records: the combat state the state dump writes (derived values
/// and the shown damage nodes included) and the unit's transport target, running special weapon, and the debris
/// pieces its end made (<c>none</c> until the unit ends). The shield-down timer, the dying time, and the AI's steering state are no recorded fields.
/// Values print in invariant culture at full round-trip precision, so two values print alike only where they are
/// alike; a value that refers to a unit prints as its unit tag. Each field has one formatter, which every list of
/// fields here shares; a printed value read back has its reading beside the formatter that printed it.
/// </summary>
static class RecordedFields
{
    /// <summary>The unit's recorded fields in a fixed order; only reads, so it draws no random number.</summary>
    public static IReadOnlyList<(string Field, string Value)> Of(
        UnitCombatState s,
        ShipPose pose,
        Sod? model,
        int? debris
    )
    {
        var fields = new List<(string, string)>
        {
            Team(s),
            Pos(pose),
            Vel(s),
            Pitch(pose),
            Yaw(pose),
            Roll(pose),
            Race(s),
            Shields(s),
            Crew(s),
            Special(s),
        };
        fields.AddRange(Systems(s));
        fields.Add(Derelict(s));
        fields.Add(Immobile(s.Immobile));
        fields.Add(Coasting(s.Coasting));
        fields.Add(("destroyed", Flag(s.Destroyed)));
        fields.Add(("dying", Flag(s.Dying)));
        fields.Add(("alert", s.Alert.ToString()));
        fields.Add(Order(s));
        fields.Add(Target(s));
        fields.Add(Move(s));
        fields.Add(ShieldDown(s.ShieldDownOverlay));
        fields.Add(Damage(DamageNodes.Showing(model, s)));
        fields.Add(("transport", Tag(s.TransportTarget)));
        fields.Add(
            (
                "specialWeapon",
                s.SpecialOrder is { } order ? $"{order.Weapon.Name.Replace(' ', '_')}@{Tag(order.Target)}" : "none"
            )
        );
        fields.Add(("debris", debris is { } made ? Number(made) : "none"));

        return fields;
    }

    /// <summary>
    /// The fields of a narrowed scope (<see cref="RecordScope"/>), in the order and as <see cref="Of"/> prints them. A
    /// change to any other field is no write of the scope's rules, so it is no part of their comparison. <c>pose</c> is
    /// read only for a scope that holds the position or the orientation, and <c>model</c> only for the derived fields.
    /// For <see cref="RecordScope.Derived"/>, <c>was</c> holds fields as an earlier snapshot read them: each derived
    /// field is then the value it had with those (<c>crew</c>, <c>derelict</c>, a system's <c>.destroyed</c>) and the
    /// unit's other fields as they are; null reads them all as they are.
    /// </summary>
    public static IReadOnlyList<(string Field, string Value)> In(
        RecordScope scope,
        UnitCombatState s,
        Func<ShipPose> pose,
        Sod? model,
        IReadOnlyList<(string Field, string Value)>? was = null
    ) =>
        scope switch
        {
            RecordScope.Controls => [Order(s), Target(s), Move(s)],
            RecordScope.Regain => [Shields(s), Special(s)],
            RecordScope.Sustain => [Shields(s), Crew(s), Derelict(s)],
            RecordScope.Repair => Systems(s),
            RecordScope.Pull => [Vel(s)],
            RecordScope.Push => Pushed(s, pose()),
            RecordScope.Derived when was == null =>
            [
                Immobile(s.Immobile),
                Coasting(s.Coasting),
                ShieldDown(s.ShieldDownOverlay),
                Damage(DamageNodes.Showing(model, s)),
            ],
            RecordScope.Derived => DerivedFrom(s, model, was),
            _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "every field is read through Of"),
        };

    // The derived fields with the earlier values `was` holds; see In.
    static IReadOnlyList<(string Field, string Value)> DerivedFrom(
        UnitCombatState s,
        Sod? model,
        IReadOnlyList<(string Field, string Value)> was
    )
    {
        string? Was(string field) => was.FirstOrDefault(f => f.Field == field).Value;
        bool Destroyed(string name) => Was(name + ".destroyed") is { } flag ? FlagOf(flag) : s.SystemDestroyed(name);
        var derelict = Was("derelict") is { } d ? FlagOf(d) : s.Derelict;
        var crew = Was("crew") is { } c ? NumberOf(c) : s.Crew;
        var immobile = s.ImmobileWhen(derelict, Destroyed(SystemNames.Engines));

        return
        [
            Immobile(immobile),
            Coasting(s.CoastingWhen(immobile)),
            ShieldDown(UnitCombatState.ShieldDownWhen(derelict, Destroyed(SystemNames.ShieldGenerator))),
            Damage(DamageNodes.ShowingNodes(model, s, crew, Destroyed).Select(n => n.Name).ToList()),
        ];
    }

    // The fields a push writes, the pose read once.
    static IReadOnlyList<(string Field, string Value)> Pushed(UnitCombatState s, ShipPose p) =>
        [Pos(p), Vel(s), Pitch(p), Yaw(p), Roll(p), Move(s)];

    static (string, string) Team(UnitCombatState s) => ("team", Number(s.Team));

    static (string, string) Pos(ShipPose pose) =>
        ("pos", $"{Number(pose.Position.X)},{Number(pose.Position.Y)},{Number(pose.Position.Z)}");

    static (string, string) Vel(UnitCombatState s) =>
        ("vel", $"{Number(s.Velocity.X)},{Number(s.Velocity.Y)},{Number(s.Velocity.Z)}");

    static (string, string) Pitch(ShipPose pose) => ("pitch", Number(pose.Pitch));

    static (string, string) Yaw(ShipPose pose) => ("yaw", Number(pose.Yaw));

    static (string, string) Roll(ShipPose pose) => ("roll", Number(pose.Roll));

    static (string, string) Race(UnitCombatState s) => ("race", s.RaceName.Length == 0 ? "none" : s.RaceName);

    static (string, string) Shields(UnitCombatState s) => ("shields", Number(s.Shields));

    static (string, string) Crew(UnitCombatState s) => ("crew", Number(s.Crew));

    static (string, string) Special(UnitCombatState s) => ("special", Number(s.SpecialEnergy));

    static List<(string, string)> Systems(UnitCombatState s)
    {
        var fields = new List<(string, string)>();
        foreach (var name in SystemNames.All.Where(s.Systems.ContainsKey))
        {
            var system = s.Systems[name];
            fields.Add((name, Number(system.HitPoints)));
            fields.Add((name + ".destroyed", Flag(system.Destroyed)));
        }

        return fields;
    }

    static (string, string) Derelict(UnitCombatState s) => ("derelict", Flag(s.Derelict));

    static (string, string) Immobile(bool immobile) => ("immobile", Flag(immobile));

    static (string, string) Coasting(bool coasting) => ("coasting", Flag(coasting));

    static (string, string) Order(UnitCombatState s) => ("order", Tag(s.Order));

    static (string, string) Target(UnitCombatState s) => ("target", Tag(s.Target));

    static (string, string) Move(UnitCombatState s) =>
        ("move", s.PlayerMove is { } move ? $"{Number(move.X)},{Number(move.Z)}" : "none");

    static (string, string) ShieldDown(bool shown) => ("shieldDown", Flag(shown));

    static (string, string) Damage(IReadOnlyList<string> showing) =>
        ("damage", showing.Count == 0 ? "none" : string.Join(',', showing));

    static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);

    static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    // The inverse of Number(double): the value a printed number holds.
    static double NumberOf(string printed) => double.Parse(printed, CultureInfo.InvariantCulture);

    static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    static string Flag(bool value) => value ? "true" : "false";

    // The inverse of Flag: the value a printed flag holds.
    static bool FlagOf(string printed) => printed == Flag(true);

    static string Tag(UnitCombatState? unit) => unit == null ? "none" : unit.Tag;
}
