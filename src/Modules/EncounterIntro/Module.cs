using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves;
using OppressiveCombatUI.Core;

namespace OppressiveCombatUI.Modules.EncounterIntro;

internal sealed class Module : IUiModule
{
    private const string LayerName = "OppressiveEncounterIntro";
    private Action<string>? disable;
    private SceneTree? tree;
    private CanvasLayer? layer;
    private Node2D? lettering;
    private AudioStreamPlayer? voice;
    private AudioStreamWav? impact;
    private Artwork? artwork;
    private NCombatRoom? room;
    private WeakReference<NCombatRoom>? last;
    private CombatState? combat;
    private bool rock;
    private string? language;
    private ulong started;
    private ulong? revealed;
    private NCombatStartBanner? banner;
    private Control? originalLabel;
    private uint originalMask;

    public void Attach(Action<string> disable)
    {
        this.disable = disable;
        CombatManager.Instance.CombatBegan += Begin;
        CombatManager.Instance.CombatEnded += End;
    }

    private void Begin(CombatState state)
    {
        try
        {
            var current = NCombatRoom.Instance;
            if (current == null || (last != null && last.TryGetTarget(out var previous) && previous == current)) return;
            Clear();
            rock = state.Enemies.Any(e => e.Monster?.Id.Entry == "BOWLBUG_ROCK");
            if (!Caption.Eligible(state.Encounter?.RoomType is RoomType.Boss or RoomType.Elite, rock)) return;
            if (current.HasNode(LayerName)) throw new InvalidOperationException("Duplicate encounter intro");
            room = current;
            last = new(current);
            combat = state;
            layer = new CanvasLayer { Name = LayerName, Layer = 127 };
            room.AddChild(layer);
            layer.TreeExiting += Clear;
            lettering = new Node2D { Name = "Lettering", Visible = false, TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps };
            layer.AddChild(lettering);
            lettering.Draw += Draw;
            impact ??= AudioStreamWav.LoadFromBuffer(Artwork.Bytes("audio/EncounterIntro/impact.wav"));
            voice = new AudioStreamPlayer { Name = "Impact", Stream = impact };
            layer.AddChild(voice);
            Refresh();
            revealed = null;
            started = Time.GetTicksMsec();
            tree = room.GetTree();
            room.ChildEnteredTree += RoomChildEntered;
            tree.ProcessFrame += Tick;
            // Other mods can create the banner before our CombatBegan subscriber runs.
            foreach (var child in room.GetChildren())
                if (child is NCombatStartBanner) RoomChildEntered(child);
        }
        catch (Exception ex) { disable?.Invoke(ex.ToString()); }
    }

    private void RoomChildEntered(Node child)
    {
        try
        {
            // The native banner also schedules the turn notice, audio and background.
            // Keep it running. Only mask its text, once our own resources are ready.
            if (child is NPlayerTurnBanner && banner != null)
            {
                Clear();
                return;
            }
            if (child is not NCombatStartBanner start || start == banner) return;
            var label = start.GetNodeOrNull<Control>("Label");
            if (banner != null || label == null || !label.Visible || label.VisibilityLayer == 0)
                throw new InvalidOperationException("Battle start text already replaced or missing");
            banner = start;
            originalLabel = label;
            originalMask = label.VisibilityLayer;
            label.VisibilityLayer = 0;
        }
        catch (Exception ex) { disable?.Invoke(ex.ToString()); }
    }

    private void Refresh()
    {
        var state = combat!;
        language = LocManager.Instance.Language;
        var id = state.Encounter?.Id.Entry ?? "";
        var title = state.Encounter?.Title;
        var name = title?.Exists() == true ? Caption.Plain(title.GetRawText()) : "";
        if (name.Length == 0 && !rock)
        {
            // Some mod encounters only provide names for individual monsters.
            name = string.Join(" & ", state.Enemies.Where(e => e.Monster?.Title.Exists() == true)
                .Select(e => Caption.Plain(e.Name)).Where(s => s.Length > 0).Distinct());
            if (name.Length == 0) name = id.Replace('_', ' ');
        }
        var caption = Caption.Resolve(id, name, rock, language,
            key => Caption.Plain(new LocString("monsters", key).GetRawText()));
        artwork?.Dispose();
        artwork = new Artwork(caption, language);
        lettering!.QueueRedraw();
    }

    private void Tick()
    {
        try
        {
            if (layer == null || room == null || !room.IsInsideTree()) { Clear(); return; }
            if (layer.GetParent() != room || lettering!.GetParent() != layer || voice!.GetParent() != layer)
                throw new InvalidOperationException("Encounter intro was reparented");
            if (language != LocManager.Instance.Language) Refresh();
            var now = Time.GetTicksMsec();
            if (originalLabel != null && (!GodotObject.IsInstanceValid(originalLabel) ||
                originalLabel.GetParent() != banner || originalLabel.VisibilityLayer != 0))
                throw new InvalidOperationException("Battle start text changed ownership");
            bool firstFrame = revealed == null;
            if (firstFrame)
            {
                if (now - started < Motion.DelayMs) return;
                revealed = now;
            }
            var frame = Motion.At((now - revealed!.Value) / 1000f);
            if (frame.Finished)
            {
                // Leave the mask in place through the last few frames of the original fade.
                lettering.Visible = false;
                if (originalLabel == null || originalLabel.Modulate.A < .001f) Clear();
                return;
            }
            var rect = lettering.GetViewportRect();
            lettering.Position = rect.GetCenter();
            lettering.Scale = frame.Scale * Vector2.One * Math.Min(rect.Size.X / 1920, rect.Size.Y / 1080);
            lettering.Modulate = new Color(1, 1, 1, frame.Opacity);
            lettering.Visible = true;
            if (!firstFrame) return;
            var settings = SaveManager.Instance.SettingsSave;
            float gain = Math.Clamp(settings.VolumeMaster * settings.VolumeSfx, 0f, 1f);
            if (gain <= 0) return;
            voice.VolumeDb = Mathf.LinearToDb(gain * gain) - 3f;
            voice.Play();
        }
        catch (Exception ex) { disable?.Invoke(ex.ToString()); }
    }

    private void Draw()
    {
        try { artwork?.Paint(lettering!); }
        catch (Exception ex) { Callable.From(() => disable?.Invoke(ex.ToString())).CallDeferred(); }
    }

    private void End(CombatRoom _) => Clear();

    private void Clear()
    {
        if (tree != null) tree.ProcessFrame -= Tick;
        tree = null;
        if (GodotObject.IsInstanceValid(room)) room.ChildEnteredTree -= RoomChildEntered;
        if (GodotObject.IsInstanceValid(originalLabel) && originalLabel.GetParent() == banner &&
            originalLabel.VisibilityLayer == 0) originalLabel.VisibilityLayer = originalMask;
        originalLabel = null;
        banner = null;
        combat = null;
        if (GodotObject.IsInstanceValid(lettering)) lettering.Draw -= Draw;
        if (GodotObject.IsInstanceValid(layer))
        {
            layer.TreeExiting -= Clear;
            if (layer.GetParent() == room)
            {
                layer.Visible = false;
                if (!layer.IsQueuedForDeletion()) layer.QueueFree();
            }
        }
        artwork?.Dispose();
        artwork = null;
        layer = null;
        lettering = null;
        voice = null;
        room = null;
    }

    public void Dispose()
    {
        disable = null;
        CombatManager.Instance.CombatBegan -= Begin;
        CombatManager.Instance.CombatEnded -= End;
        Clear();
        impact?.Dispose();
        impact = null;
    }
}
