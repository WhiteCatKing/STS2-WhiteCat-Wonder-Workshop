using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Saves;
using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Modules.MonsterHitSound;

internal sealed class Module : IUiModule
{
    private const string Owner = "OppressiveCombatUI.MonsterHitSound";
    private readonly Harmony harmony = new(Owner);
    private static AudioStreamOggVorbis? sound;
    private static bool failed;
    private static Action<string>? disableModule;
    private static readonly System.Reflection.MethodInfo Target = AccessTools.Method(
        typeof(NDamageNumVfx), nameof(NDamageNumVfx.Create), [typeof(Creature), typeof(int), typeof(bool)]);

    public void Attach(Action<string> disable)
    {
        disableModule = disable;
        const string path = "assets/audio/MonsterHitSound/hit_flesh.ogg";
        using var source = typeof(Module).Assembly.GetManifestResourceStream(path)
            ?? throw new InvalidDataException($"Missing {path}");
        using var bytes = new MemoryStream();
        source.CopyTo(bytes);
        sound = AudioStreamOggVorbis.LoadFromBuffer(bytes.ToArray())
            ?? throw new InvalidDataException($"Invalid audio: {path}");
        failed = false;
        // The DamageResult overload already forwards here. Patching both would double the sound.
        harmony.Patch(Target, postfix: new HarmonyMethod(typeof(Module), nameof(OnNumber)) { priority = Priority.Last });
    }

    private static void OnNumber(Creature __0, int __1, NDamageNumVfx? __result, bool __runOriginal)
    {
        if (failed || sound == null || __result == null || __1 <= 0) return;
        try
        {
            if (!__0.IsEnemy) return;
            if (!__runOriginal || HasAudio(__result))
            {
                Stop("Damage number replaced or already has audio");
                return;
            }
            var settings = SaveManager.Instance.SettingsSave;
            float gain = Math.Clamp(settings.VolumeMaster * settings.VolumeSfx, 0f, 1f);
            if (gain <= 0) return;
            // Autoplay begins only when the number actually enters the scene. Each number
            // owns a voice so rapid hits never restart the previous sample.
            var voice = new AudioStreamPlayer
            {
                Name = "OppressiveHit",
                Stream = sound,
                Autoplay = true,
                VolumeDb = Mathf.LinearToDb(gain * gain) - 3f
            };
            __result.AddChild(voice);
        }
        catch (Exception error)
        {
            Stop(error.ToString());
        }
    }

    private static bool HasAudio(Node parent)
    {
        for (int i = 0; i < parent.GetChildCount(); i++)
        {
            var node = parent.GetChild(i);
            if (node is AudioStreamPlayer or AudioStreamPlayer2D or AudioStreamPlayer3D || HasAudio(node)) return true;
        }
        return false;
    }

    private static void Stop(string reason)
    {
        failed = true;
        var stop = disableModule;
        Callable.From(() => stop?.Invoke(reason)).CallDeferred();
    }

    public void Dispose()
    {
        failed = true;
        disableModule = null;
        if (Target != null) harmony.Unpatch(Target, HarmonyPatchType.Postfix, Owner);
        sound?.Dispose();
        sound = null;
    }
}
