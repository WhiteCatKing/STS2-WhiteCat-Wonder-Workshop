using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Bootstrap;

internal static class ModuleCatalog
{
    internal static IUiModule CreateSettings(ModuleSwitch[] modules, TopBarSlots slots) =>
        new Modules.WorkshopSettings.Module(modules, slots);

    // Register one factory per UI. Constructors must be side-effect free.
    internal static (string Id, string Title, Func<IUiModule> Create)[] CreateFactories(TopBarSlots slots)
    {
        var layers = new CombatHudLayers();
        var brush = new BrushPresentation();
        return
        [
            ("BossHealthBar", "首领分段血条", () => new Modules.BossHealthBar.Module(layers)),
            ("MonsterHitSound", "怪物受击音效", () => new Modules.MonsterHitSound.Module()),
            ("EncounterIntro", "开场大白字", () => new Modules.EncounterIntro.Module()),
            ("RelicGrid", "遗物背包", () => new Modules.RelicGrid.Module()),
            ("PartyRanking", "队伍实时排名", () => new Modules.PartyRanking.Module(layers)),
            ("MapUI", "执笔与橡皮", () => new Modules.MapUI.Module()),
            ("MapRotation", "地图翻转与缩放", () => new Modules.MapRotation.Module()),
            ("StarBrush", "星潮笔刷", () => new Modules.StarBrush.Module(brush)),
            ("BrushSize", "画笔粗细调节", () => new Modules.BrushSize.Module(brush)),
            ("ChatBubbles", "联机聊天气泡", () => new Modules.ChatBubbles.Module(slots)),
        ];
    }
}
