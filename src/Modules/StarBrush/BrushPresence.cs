namespace OppressiveCombatUI.Modules.StarBrush;

// Only publish the local player's choice. Absence of a compatible flag means
// the author keeps their native brush. No gameplay or drawing message changes.
internal sealed class BrushPresence(Action<ulong, string> publish, Func<ulong, ulong, string> read)
{
    private readonly Dictionary<ulong, bool> peers = [];
    private ulong lobby;
    private ulong nextRead;
    private bool? sent;

    public void Update(ulong room, bool enabled, ulong milliseconds)
    {
        if (room != lobby)
        {
            lobby = room;
            peers.Clear();
            sent = null;
            nextRead = 0;
        }
        if (lobby == 0) return;
        if (sent != enabled)
        {
            publish(lobby, enabled ? "1" : "0");
            sent = enabled;
        }
        if (milliseconds >= nextRead)
        {
            peers.Clear();
            nextRead = milliseconds + 200;
        }
    }

    public bool RemoteEnabled(ulong owner)
    {
        if (lobby == 0) return false;
        if (!peers.TryGetValue(owner, out var value))
            peers[owner] = value = read(lobby, owner) == "1";
        return value;
    }
}
