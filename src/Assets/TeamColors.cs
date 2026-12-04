using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using OpenArmada.Diagnostics;
using OpenArmada.Formats;

namespace OpenArmada.Assets;

/// <summary>Why teamcolor.odf cannot be read.</summary>
public enum TeamColorReadCause
{
    /// <summary>The install holds the file in a form the reader does not support: a compressed archive member.</summary>
    Unsupported,

    /// <summary>Any other read failure: corrupt data, an I/O or access error.</summary>
    Unreadable,
}

/// <summary>A teamcolor.odf that cannot be read: the text names the file and the reason.</summary>
public sealed record TeamColorReadProblem(string Text, TeamColorReadCause Cause);

/// <summary>
/// The team colors of the game: teamcolor.odf (in assets.zfs, or addon/) holds <c>name = r g b</c> for each
/// of 27 named slots (Armada.exe FUN_00448aa0 reads the file into the table at 0x633ac8). A model's
/// <c>team*</c> materials take one of these colors. As in the game's getter (0x554320, <c>_strnicmp</c> over the
/// file's lines), a slot takes the first key that starts with its name, regardless of case. A slot no key
/// matches is black and is no note, as the game copies a zero vector (0x68bb00) without a report. A first
/// match that is not at least three numbers is black and a note; the scan does not go on to a later key.
/// A file that cannot be read makes <see cref="Load"/> throw and <see cref="Read"/> return every slot black with
/// a <see cref="ReadProblem"/>.
/// </summary>
public sealed class TeamColors
{
    /// <summary>The game's slot names in table order: 0 neutral, 1 to 8 the players' colors, then race colors.</summary>
    public static readonly IReadOnlyList<string> SlotNames = new[]
    {
        "empty",
        "white",
        "red",
        "blue",
        "green",
        "yellow",
        "purple",
        "cyan",
        "brown",
        "orange",
        "pink",
        "magenta",
        "gray",
        "black",
        "ferengi",
        "dominion",
        "klingon",
        "romulan",
        "borg",
        "federation",
        "cardassian",
        "breen",
        "sona",
        "alien",
        "brickred",
        "burntsienna",
        "cerulean",
    };

    const string File = "teamcolor.odf";

    readonly Dictionary<string, Vector3> _colors = new(StringComparer.OrdinalIgnoreCase);
    readonly List<string> _notes = new();
    readonly List<(Level Level, string Text)> _chainFindings = new();

    /// <summary>
    /// What the asset check prints without failing: a missing teamcolor.odf, and each slot whose first matching key
    /// is not at least three numbers (that slot is black).
    /// </summary>
    public IReadOnlyList<string> Notes => _notes;

    /// <summary>
    /// Why teamcolor.odf could not be read, naming the file and the reason, with its cause; set only by
    /// <see cref="Read"/>, null otherwise. Every slot is black when it is set.
    /// </summary>
    public TeamColorReadProblem? ReadProblem { get; private init; }

    /// <summary>
    /// Every finding about teamcolor.odf, each with the level the asset check gives the same cause: the read problem
    /// (WARN when unsupported, ERROR when unreadable), then each finding of its include chain in the definition
    /// reader's text (a chain fault as ERROR), then each note (WARN). Data only: the caller shows and logs them.
    /// </summary>
    public IReadOnlyList<(Level Level, string Text)> Findings =>
        (
            ReadProblem is { } p
                ? [(p.Cause == TeamColorReadCause.Unsupported ? Level.Warn : Level.Error, p.Text)]
                : Array.Empty<(Level, string)>()
        )
            .Concat(_chainFindings)
            .Concat(_notes.Select(n => (Level.Warn, n)))
            .ToList();

    /// <summary>Throws KeyNotFoundException naming the slot when it is not one of SlotNames.</summary>
    public Vector3 Color(string slot) =>
        _colors.TryGetValue(slot, out var color)
            ? color
            : throw new KeyNotFoundException($"unknown team-color slot '{slot}'");

    /// <summary>
    /// Reads teamcolor.odf from the install and fills every slot of <see cref="SlotNames"/>. A missing file is a
    /// note, and every slot is black.
    /// </summary>
    /// <exception cref="OpenArmada.Formats.UnsupportedFormatException">when teamcolor.odf is a compressed archive entry.</exception>
    public static TeamColors Load(GameFileSystem files)
    {
        var team = new TeamColors();
        ResolvedDefinition? file = null;
        try
        {
            file = ResolvedDefinition.Resolve(files, "teamcolor.odf");
        }
        catch (FileNotFoundException)
        {
            team._notes.Add("teamcolor.odf not found: every team color is black");
        }

        team.Fill(file);

        return team;
    }

    /// <summary>
    /// Like <see cref="Load"/>, but a teamcolor.odf that cannot be read (compressed, corrupt, or an I/O or access
    /// error) does not throw: every slot is black and <see cref="ReadProblem"/> names the file and the reason.
    /// Only the failures <c>ResolvedDefinition.IsReadFailure</c> accepts are caught; any other exception propagates.
    /// This never logs: the caller reports the problem.
    /// </summary>
    public static TeamColors Read(GameFileSystem files)
    {
        try
        {
            return Load(files);
        }
        catch (Exception e) when (ResolvedDefinition.IsReadFailure(e))
        {
            var team = new TeamColors
            {
                ReadProblem = new TeamColorReadProblem(
                    $"teamcolor.odf cannot be read: every team color is black: {e.Message}",
                    e is UnsupportedFormatException ? TeamColorReadCause.Unsupported : TeamColorReadCause.Unreadable
                ),
            };
            team.Fill(null);

            return team;
        }
    }

    void Fill(ResolvedDefinition? file)
    {
        if (file != null)
        {
            // The levels of the definitions kind's check: a chain fault fails the definition (ERROR); a missing include
            // is unresolved and an unrecognized line a note (WARN). The reader names no file in an unrecognized line of
            // teamcolor.odf itself ("line N: reason"), so it gains the name.
            var failures = file.Failures;
            _chainFindings.AddRange(failures.Select(f => (Level.Error, f)));
            _chainFindings.AddRange(file.Problems.Where(p => !failures.Contains(p)).Select(p => (Level.Warn, p)));
            _chainFindings.AddRange(
                file.Notes.Select(n =>
                    (Level.Warn, n.StartsWith("line ", StringComparison.Ordinal) ? $"{File}: {n}" : n)
                )
            );
        }

        foreach (var name in SlotNames)
        {
            var match = file?.Values.FirstOrDefault(v => v.Key.StartsWith(name, StringComparison.OrdinalIgnoreCase));
            var color = Vector3.Zero;
            var valid = match != null && TryColor(match.Tokens, out color);
            if (match != null && !valid)
            {
                _notes.Add($"teamcolor.odf: color '{name}' (key '{match.Key}') is not at least three numbers: black");
            }

            _colors[name] = valid ? color : Vector3.Zero;
        }
    }

    static bool TryColor(IReadOnlyList<string> t, out Vector3 color)
    {
        color = default;
        if (t.Count < 3)
            return false;
        var v = new float[3];
        for (var i = 0; i < 3; i++)
        {
            if (!ResolvedDefinition.TryNumber(t[i], out v[i]))
                return false;
        }

        color = new Vector3(v[0], v[1], v[2]);

        return true;
    }
}
