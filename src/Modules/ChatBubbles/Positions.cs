using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OppressiveCombatUI.Modules.ChatBubbles;

// Persist only per-viewer normalized centers. No text, history, ranking or scale.
internal sealed class Positions
{
    private readonly Dictionary<ulong, float[]> centers = [];
    private readonly string? path;
    private ulong due;

    internal Positions(RunState run, ulong me)
    {
        try
        {
            if (AccessTools.Field(typeof(RunManager), "_startTime")?.GetValue(RunManager.Instance) is not long start || start <= 0) return;
            string key = FormattableString.Invariant($"{SaveManager.Instance.CurrentProfileId}/{me}/{start}/{run.Rng.StringSeed}");
            var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
            path = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                "OppressiveCombatUI", "ChatBubbles", id + ".json");
            if (File.Exists(path)) centers = JsonSerializer.Deserialize<Dictionary<ulong, float[]>>(File.ReadAllText(path)) ?? [];
        }
        catch (Exception e) { Warn(e); }
    }

    internal Vector2 Get(ulong author, int index, Vector2 screen)
    {
        var point = centers.TryGetValue(author, out var v) && v is [>= 0 and <= 1, >= 0 and <= 1]
            ? new Vector2(v[0], v[1]) : new Vector2(.42f + .055f * (index % 2), .175f + .156f * (index % 5));
        return point * screen;
    }

    internal void Set(ulong author, Vector2 center, Vector2 screen)
    {
        var point = center / screen;
        if (!centers.TryGetValue(author, out var saved) || saved is not { Length: 2 })
            centers[author] = saved = new float[2];
        if (saved[0] == point.X && saved[1] == point.Y) return;
        saved[0] = point.X;
        saved[1] = point.Y;
        due = Time.GetTicksMsec() + 250;
    }

    internal void Flush(bool force = false)
    {
        if (path == null || due == 0 || (!force && Time.GetTicksMsec() < due)) return;
        due = 0;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(centers));
            File.Move(temp, path, true);
        }
        catch (Exception e) { Warn(e); }
    }

    private static void Warn(Exception e) => GD.PrintErr("[OppressiveCombatUI] ChatBubbles positions: " + e.Message);
}
