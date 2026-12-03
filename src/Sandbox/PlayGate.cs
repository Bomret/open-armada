using System.Collections.Generic;

namespace OpenArmada.Sandbox;

/// <summary>
/// Which input events reach a play run (INV-0018): only those the run created for its play script's steps. The run
/// records each event it pushes or parses by its instance id before sending it, and the sandbox drops every other
/// event, whatever its kind. An id tells events apart, not their timing, so a real event that the run's own flush
/// releases with the run's event is still dropped.
/// </summary>
public sealed class PlayGate
{
    readonly HashSet<ulong> _created = [];

    /// <summary>Records an event the run created, by its instance id.</summary>
    public void Created(ulong id) => _created.Add(id);

    /// <summary>Whether the event of the instance id reaches the sandbox: whether the run created it.</summary>
    public bool Passes(ulong id) => _created.Contains(id);
}
