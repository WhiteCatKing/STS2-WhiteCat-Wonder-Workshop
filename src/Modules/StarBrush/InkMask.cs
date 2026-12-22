using Godot;
using static Godot.GodotObject;

namespace OppressiveCombatUI.Modules.StarBrush;

// Mask the whole original presentation branch, including child effects, without
// detaching it or changing any of the skin's materials or callbacks.
internal sealed class InkMask(TextureRect source, SubViewport ink, PackedScene pen, PackedScene rubber) : IDisposable
{
    private readonly StrokeCoverage coverage = new(ink, pen, rubber);
    public TextureRect Source => source;
    private readonly Node parent = source.GetParent();
    private readonly uint originalLayer = source.VisibilityLayer;
    private readonly TextureRect mask = new()
    {
        Name = "OCU_StarMask", ClipChildren = CanvasItem.ClipChildrenMode.Only,
        MouseFilter = Control.MouseFilterEnum.Ignore, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize
    };
    private readonly Sprite2D field = new() { Centered = false };
    private bool ownsLayer;

    public void Mount(Texture2D sky)
    {
        if (originalLayer == 0 || parent.HasNode(mask.Name.ToString()))
            throw new InvalidOperationException("绘图显示层已被占用");
        mask.Texture = coverage.Mount(mask);
        field.Texture = sky;
        mask.AddChild(field);
        parent.AddChild(mask);
        parent.MoveChild(mask, source.GetIndex() + 1);
        mask.VisibilityLayer = field.VisibilityLayer = originalLayer;
        source.VisibilityLayer = 0;
        ownsLayer = true;
    }

    public bool StillNeeded(Control drawings)
    {
        if (!IsInstanceValid(source) || !IsInstanceValid(ink) || !IsInstanceValid(parent) ||
            !parent.IsInsideTree() || parent.GetParent() != drawings) return false;
        if (!IsInstanceValid(mask) || !IsInstanceValid(field) || field.GetParent() != mask ||
            mask.GetParent() != parent || source.GetParent() != parent || ink.GetParent() != parent ||
            source.VisibilityLayer != 0)
            throw new InvalidOperationException("绘图输出层发生变化，已让出显示");
        return source.IsVisibleInTree() && ink.GetChildCount() > 0;
    }

    public void Align(Transform2D toScreen)
    {
        coverage.Update();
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
        // Only the aperture moves with the map. Sample the same viewport pixel
        // under every stroke even while the map is turning or changing scale.
        field.Transform = mask.GetGlobalTransformWithCanvas().AffineInverse() * toScreen;
    }

    public void Dispose()
    {
        if (ownsLayer && IsInstanceValid(source) && source.VisibilityLayer == 0)
            source.VisibilityLayer = originalLayer;
        ownsLayer = false;
        coverage.Dispose();
        if (IsInstanceValid(mask)) { mask.Hide(); mask.QueueFree(); }
        if (IsInstanceValid(field) && field.GetParent() != mask) field.QueueFree();
    }
}
