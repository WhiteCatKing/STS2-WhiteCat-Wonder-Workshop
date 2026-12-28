using Godot;
using MegaCrit.Sts2.Core.Modding;
using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Bootstrap;

[ModInitializer(nameof(Initialize))]
public static class EntryPoint
{
    private const string Id = "OppressiveCombatUI";
    private static IUiModule? settings;
    private static bool initialized;

    public static void Initialize()
    {
        if (initialized) return;
        initialized = true;
        var disabled = ReadDisabled();
        var slots = new TopBarSlots();
        var switches = new List<ModuleSwitch>();
        foreach (var (key, title, create) in ModuleCatalog.CreateFactories(slots))
        {
            var option = new LocalOption<bool>("Modules", key, true);
            var toggle = new ModuleSwitch(key, title, create, option.TrySet, msg => GD.Print($"[{Id}] {msg}"));
            switches.Add(toggle);
            toggle.Start(option.Value, disabled.Contains(key));
            if (toggle.Locked || !option.Value) GD.Print($"[{Id}] {key} disabled by configuration.");
        }
        GD.Print($"[{Id}] Loaded {switches.Count(m => m.Running)}/{switches.Count} UI modules.");
        try
        {
            settings = ModuleCatalog.CreateSettings(switches.ToArray(), slots);
            settings.Attach(DisableSettings);
        }
        catch (Exception error) { DisableSettings(error.ToString()); }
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

    private static void DisableSettings(string reason)
    {
        GD.PrintErr($"[{Id}] WorkshopSettings disabled for this session: {reason}");
        var previous = settings;
        settings = null;
        try { previous?.Dispose(); }
        catch (Exception e) { GD.PrintErr($"[{Id}] settings cleanup: {e.Message}"); }
    }
}
