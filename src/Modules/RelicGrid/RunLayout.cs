using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace OppressiveCombatUI.Modules.RelicGrid;

internal static class RunLayout
{
    private static void Warn(string message) =>
        GD.PrintErr($"[OppressiveCombatUI] RelicGrid local layout: {message}");

    public static LayoutHistory? Open()
    {
        try
        {
            var manager = RunManager.Instance;
            var state = manager.DebugOnlyGetState();
            if (state == null || manager.IsCleaningUp) return null;
            var me = LocalContext.GetMe(state);
            if (me == null) return null;
            // RunManager restores this timestamp from SerializableRun.StartTime.
            // Avoid ToSave(), which would serialize the entire run just to identify it.
            var start = typeof(RunManager).GetField("_startTime",BindingFlags.Instance | BindingFlags.NonPublic);
            if (start?.GetValue(manager) is not long time || time <= 0)
                throw new InvalidOperationException("Run start time unavailable");
            var key = FormattableString.Invariant(
                $"{SaveManager.Instance.CurrentProfileId}/{time}/{me.NetId}/{me.Character.Id}/{state.Rng.StringSeed}");
            var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
            var root = System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(root)) throw new IOException("Local application data unavailable");
            return new LayoutHistory(Path.Combine(root,"OppressiveCombatUI","RelicGrid","v1",name + ".json"),Warn);
        }
        catch (Exception error)
        {
            Warn(error.Message);
            return null;
        }
    }
}
