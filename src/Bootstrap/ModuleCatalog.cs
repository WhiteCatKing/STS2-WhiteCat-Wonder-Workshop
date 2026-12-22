using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Bootstrap;

internal static class ModuleCatalog
{
    // Register one factory per UI. Constructors must be side-effect free.
    internal static readonly (string Id, Func<IUiModule> Create)[] Factories =
    [
        ("BossHealthBar", () => new Modules.BossHealthBar.Module()),
        ("MonsterHitSound", () => new Modules.MonsterHitSound.Module()),
        ("RelicGrid", () => new Modules.RelicGrid.Module()),
        ("MapUI", () => new Modules.MapUI.Module()),
        ("MapRotation", () => new Modules.MapRotation.Module()),
        ("StarBrush", () => new Modules.StarBrush.Module()),
    ];
}
