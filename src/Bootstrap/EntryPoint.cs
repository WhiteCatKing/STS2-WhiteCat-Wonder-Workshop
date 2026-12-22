using Godot;
using MegaCrit.Sts2.Core.Modding;
using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Bootstrap;

[ModInitializer(nameof(Initialize))]
public static class EntryPoint
{
    private const string Id = "OppressiveCombatUI";
    private static readonly Dictionary<string, IUiModule> Active = new(StringComparer.OrdinalIgnoreCase);
    private static bool initialized;

    public static void Initialize()
    {
        if (initialized) return;
        initialized = true;
        var disabled = ReadDisabled();
        var factories = ModuleCatalog.CreateFactories();
        foreach (var (key, create) in factories)
        {
            if (disabled.Contains(key))
            {
                GD.Print($"[{Id}] {key} disabled by configuration.");
                continue;
            }
            try
            {
                var module = create();
                Active.Add(key, module);
                module.Attach(reason => Disable(key, reason));
            }
            catch (Exception error)
            {
                Disable(key, error.ToString());
            }
        }
        GD.Print($"[{Id}] Loaded {Active.Count}/{factories.Length} UI modules.");
    }

    private static HashSet<string> ReadDisabled()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var file = Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath())!, "mods", Id, "disabled-modules.txt");
            if (File.Exists(file))
                foreach (var line in File.ReadLines(file)) result.Add(line.Trim());
        }
        catch (Exception error) { GD.PrintErr($"[{Id}] disabled-modules.txt {error.Message}"); }
        return result;
    }

    private static void Disable(string key, string reason)
    {
        GD.Print($"[{Id}] {key} disabled for this session: {reason}");
        if (!Active.Remove(key, out var module)) return;
        try { module.Dispose(); }
        catch (Exception cleanup) { GD.PrintErr($"[{Id}] {key} cleanup: {cleanup}"); }
    }
}
