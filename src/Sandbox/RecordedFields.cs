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
/// alike; a value that refers to a unit prints as its unit tag.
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
        var p = pose.Position;
        var v = s.Velocity;
        var fields = new List<(string, string)>
        {
            ("team", Number(s.Team)),
            ("pos", $"{Number(p.X)},{Number(p.Y)},{Number(p.Z)}"),
            ("vel", $"{Number(v.X)},{Number(v.Y)},{Number(v.Z)}"),
            ("pitch", Number(pose.Pitch)),
            ("yaw", Number(pose.Yaw)),
            ("roll", Number(pose.Roll)),
            ("race", s.RaceName.Length == 0 ? "none" : s.RaceName),
            ("shields", Number(s.Shields)),
            ("crew", Number(s.Crew)),
            ("special", Number(s.SpecialEnergy)),
        };
        foreach (var name in SystemNames.All.Where(s.Systems.ContainsKey))
        {
            var system = s.Systems[name];
            fields.Add((name, Number(system.HitPoints)));
            fields.Add((name + ".destroyed", Flag(system.Destroyed)));
        }

        fields.Add(("derelict", Flag(s.Derelict)));
        fields.Add(("immobile", Flag(s.Immobile)));
        fields.Add(("coasting", Flag(s.Coasting)));
        fields.Add(("destroyed", Flag(s.Destroyed)));
        fields.Add(("dying", Flag(s.Dying)));
        fields.Add(("alert", s.Alert.ToString()));
        fields.Add(("order", Tag(s.Order)));
        fields.Add(("target", Tag(s.Target)));
        fields.Add(("move", Move(s)));
        fields.Add(("shieldDown", Flag(s.ShieldDownOverlay)));
        var damage = DamageNodes.Showing(model, s);
        fields.Add(("damage", damage.Count == 0 ? "none" : string.Join(',', damage)));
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
    /// The fields a unit's own control rules write (the unit AI's think, the ship's flight, the coasting clear): the
    /// attack order, the target, and the move order, as <see cref="Of"/> prints them. A change to any other field is no
    /// write of those rules, so it is no part of their comparison.
    /// </summary>
    public static IReadOnlyList<(string Field, string Value)> Controls(UnitCombatState s) =>
        [("order", Tag(s.Order)), ("target", Tag(s.Target)), ("move", Move(s))];

    static string Move(UnitCombatState s) => s.PlayerMove is { } move ? $"{Number(move.X)},{Number(move.Z)}" : "none";

    static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);

    static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    static string Flag(bool value) => value ? "true" : "false";

    static string Tag(UnitCombatState? unit) => unit == null ? "none" : unit.Tag;
}
