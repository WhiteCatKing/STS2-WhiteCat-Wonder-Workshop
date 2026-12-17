using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Rooms;
using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Modules.BossHealthBar;

internal sealed class Module : IUiModule
{
    private Bar? active;

    public void Attach()
    {
        CombatManager.Instance.CombatSetUp += SetUp;
        CombatManager.Instance.CombatEnded += End;
    }

    private void SetUp(CombatState state)
    {
        try
        {
            Reset();
            if (state.Encounter?.RoomType != RoomType.Boss) return;
            var room = NCombatRoom.Instance;
            if (room?.Ui == null) return;
            if (state.Enemies.Count != 1)
            {
                GD.Print($"[OppressiveCombatUI] Native bar: {state.Encounter.Id.Entry}, enemies={state.Enemies.Count}");
                return;
            }
            var boss = state.Enemies[0];
            var creature = room.GetCreatureNode(boss);
            var display = creature?.GetNodeOrNull<NCreatureStateDisplay>("%HealthBar");
            var powers = display?.GetNodeOrNull<NPowerContainer>("%PowerContainer");
            var native = display?.GetNodeOrNull<NHealthBar>("%HealthBar");
            if (native == null || powers == null || boss.MaxHp <= 0 || !boss.IsAlive)
            {
                GD.PrintErr("[OppressiveCombatUI] Missing live Boss UI, keeping native bar.");
                return;
            }
            active = new Bar(room.Ui, state, boss, native, powers, creature?.GetNodeOrNull<NSelectionReticle>("%SelectionReticle"));
            active.Mount();
            GD.Print($"[OppressiveCombatUI] Mounted {state.Encounter.Id.Entry}, hp={boss.CurrentHp}/{boss.MaxHp}");
        }
        catch (Exception e)
        {
            Reset();
            GD.PrintErr($"[OppressiveCombatUI] Boss bar setup: {e}");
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
        CombatManager.Instance.CombatSetUp -= SetUp;
        CombatManager.Instance.CombatEnded -= End;
        Reset();
    }
}
