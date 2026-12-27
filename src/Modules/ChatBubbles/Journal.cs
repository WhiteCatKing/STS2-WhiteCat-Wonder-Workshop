using System.Text.Json;

namespace OppressiveCombatUI.Modules.ChatBubbles;

// Two local multiplayer windows can share one Steam account and profile.
// Keep each viewer's append stream independent, including during load.
internal sealed record Journal(ulong Viewer, long Start, string Seed, string Party, bool ClientClock)
{
    internal string FileFor(string slot) => $"chat/run-{slot}-{Viewer}.jsonl";
    internal string Header => JsonSerializer.Serialize(this);

    internal bool Matches(string? header)
    {
        if (string.IsNullOrEmpty(header)) return false;
        if (header[0] == '[') // v0.25.0 and v0.25.1
            return header == JsonSerializer.Serialize(new[] { Viewer.ToString(), Start.ToString(), Seed });
        try
        {
            var old = JsonSerializer.Deserialize<Journal>(header);
            // New clients time their own launch. On first load everyone uses
            // the host's timestamp from the save. Bind to that time thereafter.
            return old != null && old.Viewer == Viewer && old.Seed == Seed && old.Party == Party &&
                   (old.Start == Start || (old.ClientClock && !ClientClock));
        }
        catch (JsonException) { return false; }
    }
}
