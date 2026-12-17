using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Rooms;
using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Modules.BossHealthBar;

internal sealed class Module : IUiModule
{
    private EncounterBars? active;

    private Action<string>? disable;

    public void Attach(Action<string> disable)
    {
        this.disable = disable;
        CombatManager.Instance.CombatSetUp += SetUp;
        CombatManager.Instance.CombatEnded += End;
    }

    private void SetUp(CombatState state)
    {
        try
        {
            Reset();
            if (state.Encounter?.RoomType is not (RoomType.Boss or RoomType.Elite)) return;
            if (NCombatRoom.Instance is not { Ui: not null } room) return;
            active = new EncounterBars(room, state, reason => disable?.Invoke(reason));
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
        CombatManager.Instance.CombatSetUp -= SetUp;
        CombatManager.Instance.CombatEnded -= End;
        Reset();
    }
}
