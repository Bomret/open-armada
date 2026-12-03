using Godot;
using OpenArmada.Sandbox;

namespace OpenArmada.Viewer;

/// <summary>
/// Drops every input event of a play run that the run did not create (INV-0018): a real mouse click, move, wheel turn,
/// drag, trackpad gesture, key, or joypad input is set handled before any of the sandbox's handlers sees it. Godot
/// calls <c>_Input</c> in reverse tree order, so the sandbox adds this node after every other node of the scene.
/// </summary>
public partial class PlayInputGate(PlayGate gate) : Node
{
    /// <inheritdoc/>
    public override void _Input(InputEvent e)
    {
        if (!gate.Passes(e.GetInstanceId()))
        {
            GetViewport().SetInputAsHandled();
        }
    }
}
