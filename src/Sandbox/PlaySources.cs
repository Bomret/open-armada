using System;
using System.Numerics;

namespace OpenArmada.Sandbox;

/// <summary>
/// The input state the sandbox polls each frame, and where it comes from (INV-0018): in a play run only the play
/// script's steps, never the real keys, joypad, or mouse; outside a play run the real input.
/// </summary>
public static class PlaySources
{
    /// <summary>
    /// The camera's arrow-key scroll, x right and y up, each -1 to 1. In a play run it is the arrow keys the run holds
    /// (<c>runHolds</c> takes a key name: <c>Left</c>, <c>Right</c>, <c>Up</c>, <c>Down</c>); otherwise <c>real</c>,
    /// the polled <c>ui_*</c> axes. The two agree because Godot's default <c>ui_left</c>, <c>ui_right</c>,
    /// <c>ui_up</c>, and <c>ui_down</c> are those arrow keys; a remap of the <c>ui_*</c> actions would split them.
    /// </summary>
    public static Vector2 CameraKeys(bool playRun, Func<string, bool> runHolds, Vector2 real)
    {
        if (!playRun)
            return real;
        float Held(string key) => runHolds(key) ? 1 : 0;

        return new Vector2(Held("Right") - Held("Left"), Held("Up") - Held("Down"));
    }

    /// <summary>
    /// The point the transport mode's cursor hovers: in a play run <c>playHover</c>, the play pointer's hover point
    /// (null hovers nothing); otherwise the real mouse.
    /// </summary>
    public static Vector2? TransportHover(bool playRun, Vector2? playHover, Vector2 mouse) =>
        playRun ? playHover : mouse;
}
