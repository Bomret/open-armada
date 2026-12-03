using System;
using Godot;
using OpenArmada.Diagnostics;
using OpenArmada.Sandbox;

namespace OpenArmada.Viewer;

/// <summary>
/// Feeds each frame's time to a <see cref="PlayRun"/> and quits the tree when it ends: exit code 0 for a run that
/// finished its last step, 1 after logging each problem otherwise. Add it after the node that steps the combat
/// world, so a frame's step has run before the script's steps of that frame. Under Movie Maker every frame's delta
/// is the fixed time step, so the run is on simulated time. Nothing throws out of it (INV-0007).
/// It draws every frame whatever its window's state (INV-0017): a frame the window cannot draw, which Godot skips,
/// it draws itself after the frame's process steps, timers, tweens, and deletion queue, before Movie Maker takes the
/// frame. With <c>minimized</c> (<c>--minimized</c>) it minimizes the window before the run's first frame, and logs
/// <see cref="HiddenRun.NeverHidden"/> as the run ends when the window could draw every frame.
/// </summary>
public partial class PlayDriver(PlayRun run, bool minimized = false) : Node
{
    readonly HiddenRun _hidden = new(minimized);

    /// <inheritdoc/>
    public override void _Ready()
    {
        if (minimized)
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Minimized);
        }
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        // Godot 4.7 runs a zero-second timer after the frame's process steps and before its tweens and deletion
        // queue, and a call deferred from it after those, at the main loop's message flush before the frame's draw.
        GetTree().CreateTimer(0, processAlways: true).Timeout += () =>
            Callable.From(() => DrawIfHidden(delta)).CallDeferred();
        try
        {
            run.Advance(delta);
        }
        catch (Exception e) // a step that throws is a problem too; the window never stays open (INV-0007)
        {
            Log.Error(Area.Sandbox, $"play run crashed: {e}");
            GetTree().Quit(1);
            SetProcess(false);

            return;
        }

        if (!run.Finished)
            return;
        foreach (var problem in run.Problems)
        {
            Log.Error(Area.Sandbox, problem);
        }

        GetTree().Quit(run.Problems.Count == 0 ? 0 : 1);
        SetProcess(false);
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        // Every way a run ends quits the tree, so the line is logged once here, before the run's end entry.
        if (_hidden.End() is { } line)
        {
            Log.Warn(Area.Sandbox, line);
        }
    }

    // Draws the frame when its window cannot, with the frame's step. ForceDraw returns nothing and reports an engine-side
    // failure as a Godot error print, not as an exception, so the catch covers only a managed exception from the call,
    // which ends the run (INV-0007). A frame the engine failed to draw shows in the repro check's frame comparison.
    void DrawIfHidden(double step)
    {
        if (!_hidden.Frame(DisplayServer.WindowCanDraw()))
            return;
        try
        {
            RenderingServer.ForceDraw(true, step);
        }
        catch (Exception e)
        {
            Log.Error(Area.Sandbox, $"play run: the forced draw of a hidden frame failed: {e}");
            GetTree().Quit(1);
            SetProcess(false);
        }
    }
}
