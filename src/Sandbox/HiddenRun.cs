namespace OpenArmada.Sandbox;

/// <summary>
/// Whether a play run's frames were drawn by Godot or forced, and whether a run started minimized (<c>--minimized</c>)
/// was ever hidden (INV-0017). Godot skips the draw of a frame its window cannot draw, so the run forces each such
/// frame's draw itself; a frame the window can draw is left to Godot, so it is drawn exactly once either way.
/// </summary>
public sealed class HiddenRun(bool minimized)
{
    /// <summary>The WARN line of a minimized run whose window could draw on every frame.</summary>
    public const string NeverHidden = "play run: the window was never hidden";

    bool _hidden;
    bool _ended;

    /// <summary>Records one frame; returns whether the run forces its draw, which is when the window cannot draw it.</summary>
    public bool Frame(bool windowCanDraw)
    {
        if (!windowCanDraw)
        {
            _hidden = true;
        }

        return !windowCanDraw;
    }

    /// <summary>
    /// The line to log as the run ends, or null: <see cref="NeverHidden"/> for a minimized run whose window could
    /// draw on every frame, once; a later call returns null.
    /// </summary>
    public string? End()
    {
        var line = _ended || !minimized || _hidden ? null : NeverHidden;
        _ended = true;

        return line;
    }
}
