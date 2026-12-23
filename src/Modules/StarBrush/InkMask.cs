using Godot;
using OppressiveCombatUI.Core;
using static Godot.GodotObject;

namespace OppressiveCombatUI.Modules.StarBrush;

// Mask the whole original presentation branch, including child effects, without
// detaching it or changing any of the skin's materials or callbacks.
internal sealed class InkMask(TextureRect source, SubViewport ink, PackedScene pen, PackedScene rubber, Action<Exception> fail, BrushPresentation brush, bool remote = false) : IDisposable
{
    private readonly RiftEffects effects = new(fail, remote);
    private readonly StrokeCoverage coverage = new(ink, pen, rubber, brush);
    public TextureRect Source => source;
    private readonly Node parent = source.GetParent();
    private readonly uint originalLayer = source.VisibilityLayer;
    private readonly TextureRect mask = new()
    {
        Name = "OCU_StarMask",
        MouseFilter = Control.MouseFilterEnum.Ignore, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize
    };
    private bool ownsLayer;

    public void Mount(ShaderMaterial material)
    {
        if (originalLayer == 0 || parent.HasNode(mask.Name.ToString()))
            throw new InvalidOperationException("绘图显示层已被占用");
        mask.Texture = coverage.Mount(mask);
        mask.Material = material;
        mask.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
        effects.Mount(mask);
        parent.AddChild(mask);
        parent.MoveChild(mask, source.GetIndex() + 1);
        mask.VisibilityLayer = originalLayer;
        source.VisibilityLayer = 0;
        ownsLayer = true;
    }

    public bool StillNeeded(Control drawings)
    {
        if (!IsInstanceValid(source) || !IsInstanceValid(ink) || !IsInstanceValid(parent) ||
            !parent.IsInsideTree() || parent.GetParent() != drawings) return false;
        if (!IsInstanceValid(mask) || mask.Material == null ||
            mask.GetParent() != parent || source.GetParent() != parent || ink.GetParent() != parent ||
            source.VisibilityLayer != 0)
            throw new InvalidOperationException("绘图输出层发生变化，已让出显示");
        return source.IsVisibleInTree() && ink.GetChildCount() > 0;
    }

    public void Align(double now)
    {
        effects.Begin(now);
        coverage.Update(effects);
        mask.ZIndex = source.ZIndex;
        mask.ZAsRelative = source.ZAsRelative;
        mask.Size = source.Size;
        mask.PivotOffset = source.PivotOffset;
        mask.Position = source.Position;
        mask.Rotation = source.Rotation;
        mask.Scale = source.Scale;
        mask.StretchMode = source.StretchMode;
        mask.FlipH = source.FlipH;
        mask.FlipV = source.FlipV;
        effects.Update(mask, ink.Size);
    }

    public void Dispose()
    {
        if (ownsLayer && IsInstanceValid(source) && source.VisibilityLayer == 0)
            source.VisibilityLayer = originalLayer;
        ownsLayer = false;
        effects.Dispose();
        coverage.Dispose();
        if (IsInstanceValid(mask)) { mask.Hide(); mask.QueueFree(); }
    }
}
