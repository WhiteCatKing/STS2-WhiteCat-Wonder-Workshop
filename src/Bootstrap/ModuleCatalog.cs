using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Bootstrap;

internal static class ModuleCatalog
{
    // Register one factory per UI. Constructors must be side-effect free.
    internal static readonly Func<IUiModule>[] Factories =
    [
        () => new Modules.BossHealthBar.Module(),
        () => new Modules.MonsterHitSound.Module(),
    ];
}
