using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using OppressiveCombatUI.Core;
using static Godot.GodotObject;

namespace OppressiveCombatUI.Modules.StarBrush;

internal sealed class Module(BrushPresentation brush) : IUiModule
{
    private static readonly NodePath ShareButton = "%ShareButton";
    private static readonly NodePath DrawViewport = "DrawViewport";
    private static readonly NodePath DrawTexture = "DrawViewportTextureRect";
    private Action<string>? stop;
    private NMapScreen? screen;
    private SubViewport? sky;
    private StarOcean? ocean;
    private ShaderMaterial? material;
    private readonly DrawingOwners owners = new();
    private readonly List<InkMask> masks = [];

    public void Attach(Action<string> disable)
    {
        stop = disable;
        Callable.From(() =>
        {
            if (stop != null) RenderingServer.FramePreDraw += Render;
        }).CallDeferred();
    }

    private static Image Read(string id)
    {
        using var file = typeof(Module).Assembly.GetManifestResourceStream($"assets/images/StarBrush/{id}.png")
            ?? throw new InvalidDataException($"缺少星空素材 {id}");
        var image = new Image();
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        if (image.LoadPngFromBuffer(bytes) == Error.Ok) return image;
        image.Dispose();
        throw new InvalidDataException(id);
    }

    private void Render()
    {
        if (stop == null) return;
        try
        {
            var run = NRun.Instance;
            var map = IsInstanceValid(run) && run!.IsNodeReady() ? run.GlobalUi?.MapScreen : null;
            if (!IsInstanceValid(map) || !map!.IsInsideTree() || !map.IsNodeReady()) map = null;
            if (screen != null && (map != screen || (sky != null && !IsInstanceValid(sky)))) Release();
            if (map == null || !IsInstanceValid(map.Drawings)) return;
            screen = map;
            owners.Update(map.Drawings, brush.StarsEnabled);

            if (!map.IsOpen || !map.IsVisibleInTree() ||
                map.GetNode<NMapShareButton>(ShareButton).IsTakingScreenshot())
            {
                if (sky != null)
                {
                    ClearMasks();
                    SetRunning(sky, false);
                }
                return;
            }

            // Match the rendered viewport pixels, not the game's logical UI units.
            var viewport = map.GetViewport();
            var size = (Vector2I)(viewport.GetVisibleRect().Size * viewport.GetStretchTransform().Scale).Round();
            if (size.X < 2 || size.Y < 2) return;
            if (sky == null)
            {
                sky = new SubViewport
                {
                    Name = "OCU_StarTide", Disable3D = true, Size = size, GuiDisableInput = true,
                    // Additive layers need zero RGB, regardless of the game's default clear colour.
                    TransparentBg = true,
                    RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
                };
                map.AddChild(sky);
                ocean = new StarOcean(sky, Read, Fail);
                material = ScreenInk.Create(sky.GetTexture());
                brush.ScreenMaterial = material;
            }
            if (sky.GetParent() != map) throw new InvalidOperationException("星空视口已被移动");
            if (sky.Size != size) sky.Size = size;

            var drawings = map.Drawings;
            for (int i = masks.Count - 1; i >= 0; i--)
            {
                if (masks[i].StillNeeded(drawings) && owners.Enabled(masks[i].Source)) continue;
                masks[i].Dispose();
                masks.RemoveAt(i);
            }
            for (int i = 0; i < drawings.GetChildCount(); i++)
            {
                if (drawings.GetChild(i) is not Control player ||
                    player.GetNodeOrNull<SubViewport>(DrawViewport) is not { } ink ||
                    ink.GetChildCount() == 0) continue;
                var source = player.GetNode<TextureRect>(DrawTexture);
                if (!source.IsVisibleInTree() || source.VisibilityLayer == 0 || IsMounted(source) || !owners.Enabled(source)) continue;
                // Reuse clean game scenes, before character-specific styling runs.
                var pen = drawings.Get("_lineDrawScene").As<PackedScene>();
                var rubber = drawings.Get("_lineEraseScene").As<PackedScene>();
                if (pen == null || rubber == null) throw new InvalidOperationException("无法读取原版画笔或橡皮场景");
                var mask = new InkMask(source, ink, pen, rubber, Fail, brush, owners.IsRemote(source));
                masks.Add(mask);
                mask.Mount(material!);
            }

            bool visible = masks.Count != 0 || (brush.PreviewVisible && brush.StarsEnabled);
            SetRunning(sky, visible);
            if (!visible) return;
            double now = Time.GetTicksUsec() / 1_000_000.0;
            ocean!.Animate(size, now);
            foreach (var mask in masks) mask.Align(now);
        }
        catch (Exception error) { Fail(error); }
    }

    private static void SetRunning(SubViewport target, bool enabled)
    {
        var mode = enabled ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        if (target.RenderTargetUpdateMode != mode) target.RenderTargetUpdateMode = mode;
    }

    private bool IsMounted(TextureRect source)
    {
        foreach (var mask in masks)
            if (mask.Source == source) return true;
        return false;
    }

    private void Fail(Exception error)
    {
        var disable = stop;
        stop = null;
        if (disable != null) Callable.From(() => disable(error.Message)).CallDeferred();
    }

    private void ClearMasks()
    {
        foreach (var mask in masks) mask.Dispose();
        masks.Clear();
    }

    private void Release()
    {
        owners.Clear();
        ClearMasks();
        if (brush.ScreenMaterial == material) brush.ScreenMaterial = null;
        material?.Dispose();
        material = null;
        ocean?.Dispose();
        if (IsInstanceValid(sky)) sky!.QueueFree();
        ocean = null;
        sky = null;
        screen = null;
    }

    public void Dispose()
    {
        stop = null;
        RenderingServer.FramePreDraw -= Render;
        Release();
    }
}
