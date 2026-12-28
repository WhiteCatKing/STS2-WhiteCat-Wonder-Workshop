using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Combat;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Rooms;
using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Modules.BossHealthBar;

internal sealed class Module(CombatHudLayers layers) : IUiModule
{
    private const string Owner = "OppressiveCombatUI.BossHealthBar";
    private readonly Harmony harmony = new(Owner);
    private static readonly ConditionalWeakTable<NHealthBar, Forecast> forecasts = new();
    private sealed class Forecast { public int Poison; }

    // Observe the final damage already computed by the native UI. Re-running
    // the prediction here would repeat damage hooks from the game and other mods.
    private static void ObservePoison(NHealthBar __instance, int __0)
        => forecasts.GetOrCreateValue(__instance).Poison = __0;

    internal static int? PoisonPreview(NHealthBar bar)
        => forecasts.TryGetValue(bar, out var value) ? value.Poison : null;

    private EncounterBars? active;

    private Action<string>? disable;

    public void Attach(Action<string> disable)
    {
        this.disable = disable;
        harmony.Patch(AccessTools.DeclaredMethod(typeof(NHealthBar), "IsPoisonLethal"),
            postfix: new HarmonyMethod(typeof(Module), nameof(ObservePoison)) { priority = Priority.Last });
        CombatManager.Instance.CombatSetUp += SetUp;
        CombatManager.Instance.CombatEnded += End;
        // Re-enable from the HUD during an already visible encounter.
        if (CombatManager.Instance is { IsInProgress: true, IsEnding: false } manager &&
            manager.DebugOnlyGetState() is { } current) SetUp(current);
    }

    private void SetUp(CombatState state)
    {
        try
        {
            Reset();
            if (state.Encounter?.RoomType is not (RoomType.Boss or RoomType.Elite)) return;
            if (NCombatRoom.Instance is not { Ui: not null } room) return;
            active = new EncounterBars(room, state, layers, reason => disable?.Invoke(reason));
            active.Mount();
        }
        catch (Exception e)
        {
            disable?.Invoke(e.ToString());
        }
    }

    private void End(CombatRoom _) => Reset();
    private void Reset()
    {
        var previous = active;
        active = null;
        previous?.Dispose();
    }

    public void Dispose()
    {
        disable = null;
        harmony.Unpatch(AccessTools.DeclaredMethod(typeof(NHealthBar), "IsPoisonLethal"),
            HarmonyPatchType.Postfix, Owner);
        forecasts.Clear();
        CombatManager.Instance.CombatSetUp -= SetUp;
        CombatManager.Instance.CombatEnded -= End;
        Reset();
    }
}
