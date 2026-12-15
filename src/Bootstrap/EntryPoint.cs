using MegaCrit.Sts2.Core.Modding;
using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Bootstrap;

[ModInitializer(nameof(Initialize))]
public static class EntryPoint
{
    private const string Id = "OppressiveCombatUI";
    private static readonly List<IUiModule> Active = [];
    private static bool initialized;

    public static void Initialize()
    {
        if (initialized) return;
        initialized = true;
        foreach (var create in ModuleCatalog.Factories)
        {
            IUiModule? module = null;
            try
            {
                module = create();
                module.Attach();
                Active.Add(module);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine($"[{Id}] {module?.GetType().FullName ?? create.Method.Name} failed: {error}");
                try { module?.Dispose(); }
                catch (Exception cleanup) { Console.Error.WriteLine($"[{Id}] Cleanup failed: {cleanup}"); }
            }
        }
        Console.WriteLine($"[{Id}] Loaded {Active.Count}/{ModuleCatalog.Factories.Length} UI modules.");
    }
}
