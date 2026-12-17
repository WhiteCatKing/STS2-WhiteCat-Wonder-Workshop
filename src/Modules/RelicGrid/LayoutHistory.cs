using System.Text.Json;
using Godot;

namespace OppressiveCombatUI.Modules.RelicGrid;

// A journal of UI decisions only. No game save calls or stored Godot instance IDs.
internal sealed class LayoutHistory(string file, Action<string> warn)
{
    private sealed record Slot(string Key, int X, int Y);
    private sealed record Layout(float Width, float Height, float X, float Y, Slot[] Slots);
    private sealed record Journal(bool Folded, List<Layout> Layouts);
    private Journal journal = new(false, []);
    private bool warned;

    public static Dictionary<string,ulong> Index(IEnumerable<(ulong Holder, string Model, int Floor)> relics)
    {
        var result = new Dictionary<string,ulong>(StringComparer.Ordinal);
        Dictionary<(string,int),int> counts = [];
        foreach (var (holder,model,floor) in relics)
        {
            int index = counts.GetValueOrDefault((model,floor));
            counts[(model,floor)] = index + 1;
            result.Add(FormattableString.Invariant($"{model}/{floor}/{index}"),holder);
        }
        return result;
    }

    private static bool Matches(Layout layout, Dictionary<string,ulong> holders) =>
        layout.Slots.Length == holders.Count && layout.Slots.All(s => holders.ContainsKey(s.Key));

    // Called on HUD reconstruction, never on a normal in-game pickup. If the
    // new relic vanished, resume the last layout with the loaded inventory.
    public Grid? Load(Vector2 screen, Dictionary<string,ulong> holders, out bool folded)
    {
        folded = false;
        try
        {
            if (!File.Exists(file)) return null;
            journal = JsonSerializer.Deserialize<Journal>(File.ReadAllBytes(file))
                ?? throw new InvalidDataException("Missing layout");
            var list = journal.Layouts;
            var latest = list[^1];
            int index = list.Count - 1;
            if (latest.Slots.Any(s => !holders.ContainsKey(s.Key)))
            {
                int previous = list.FindLastIndex(entry => Matches(entry,holders));
                if (previous >= 0) index = previous;
            }
            var saved = list[index];
            if (saved.Slots.Select(s => s.Key).Distinct().Count() != saved.Slots.Length)
                throw new InvalidDataException("Duplicate relic slot");
            var grid = Grid.Restore(screen, new(saved.Width,saved.Height), new(saved.X,saved.Y),
                saved.Slots.Select(s => (holders.TryGetValue(s.Key,out var id) ? (ulong?)id : null,
                    new Vector2I(s.X,s.Y))).ToArray(), holders.Count);
            list.RemoveRange(index + 1,list.Count - index - 1);
            folded = journal.Folded;
            return grid;
        }
        catch (Exception error)
        {
            journal = new(false, []);
            Report(error);
            return null;
        }
    }

    public void Remember(Grid grid, Dictionary<string,ulong> holders, bool folded)
    {
        try
        {
            var slots = holders.Select(pair =>
            {
                var cell = grid.Cells[pair.Value];
                return new Slot(pair.Key,cell.X,cell.Y);
            }).ToArray();
            var next = new Layout(grid.Screen.X,grid.Screen.Y,grid.Origin.X,grid.Origin.Y,slots);
            var list = journal.Layouts;
            if (list.Count > 0 && Matches(list[^1],holders)) list[^1] = next;
            else list.Add(next);
            journal = journal with { Folded = folded };
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var pending = file + ".tmp";
            File.WriteAllBytes(pending,JsonSerializer.SerializeToUtf8Bytes(journal));
            File.Move(pending,file,true);
        }
        catch (Exception error) { Report(error); }
    }

    private void Report(Exception error)
    {
        if (warned) return;
        warned = true;
        warn(error.Message);
    }
}
