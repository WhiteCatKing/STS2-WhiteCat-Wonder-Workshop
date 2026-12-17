using Godot;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace OppressiveCombatUI.Modules.BossHealthBar;

/// <summary>Each native reticle drives exactly its own frame, including multiselect previews.</summary>
internal sealed class TargetFrames(NCombatRoom room, Func<Bar?> currentBar) : IDisposable
{
    private readonly Control layer = new()
    {
        Name = "OppressiveTargets",
        MouseFilter = Control.MouseFilterEnum.Ignore,
        FocusMode = Control.FocusModeEnum.None
    };
    private readonly List<(Rect2 Bounds, bool Top)> frames = [];
    private readonly NodePath reticlePath = new("%SelectionReticle");
    private readonly NodePath healthPath = new("%HealthBar");
    private SceneTree? tree;
    private bool disposed;

    public void Mount()
    {
        room.Ui.AddChild(layer);
        layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.Draw += Paint;
        layer.TreeExiting += Dispose;
        tree = layer.GetTree();
        tree.ProcessFrame += Refresh;
    }

    private void Refresh()
    {
        if (disposed) return;
        try
        {
            bool hadFrames = frames.Count > 0;
            frames.Clear();
            foreach (var node in room.CreatureNodes)
            {
                if (!node.Entity.IsEnemy || !node.Entity.IsAlive ||
                    node.GetNodeOrNull<NSelectionReticle>(reticlePath)?.IsSelected != true) continue;
                if (currentBar() is { } bar && bar.IsFor(node.Entity))
                {
                    frames.Add((PixelBar.Bounds(layer), true));
                    continue;
                }
                // Native layout stays in place when multiple enemies are present.
                var native = node.GetNodeOrNull<NCreatureStateDisplay>(healthPath)
                    ?.GetNodeOrNull<NHealthBar>(healthPath)?.HpBarContainer;
                if (native == null || !native.IsVisibleInTree()) continue;
                var transform = layer.GetGlobalTransformWithCanvas().AffineInverse()
                                * native.GetGlobalTransformWithCanvas();
                frames.Add((transform * new Rect2(Vector2.Zero, native.Size), false));
            }
            if (hadFrames || frames.Count > 0) layer.QueueRedraw();
        }
        catch (Exception error) { Fail(error); }
    }

    private void Paint()
    {
        try
        {
            float time = (Time.GetTicksMsec() % 60000) / 1000f;
            foreach (var (rect, top) in frames)
            {
                if (rect.Size.X <= 0 || rect.Size.Y <= 0) continue;
                float s = Mathf.Clamp(rect.Size.Y / 63, .5f, 2);
                var edge = rect.Grow(1.4f * s);
                float pulse = .84f + .16f * Mathf.Sin(time * Mathf.Tau * 1.5f);
                for (int i = 7; i >= 1; i--)
                    Stroke(edge.Grow(i * 1.65f * s), top,
                        new Color(1, .58f, .03f, pulse * .38f * (8-i) / 7), 2.1f*s);
                Stroke(edge, top, new Color(.66f,.29f,.02f), 6*s);
                Stroke(edge, top, new Color(1,.78f,.09f), 4.8f*s);
                Stroke(edge, top, new Color(1,1,.72f), 2.2f*s);
                // Stagger the glints locally, without advancing the game's random stream.
                int count = top ? 34 : 10;
                for (int i = 0; i < count; i++)
                {
                    float phase = (time * 1.5f + i * .267949f) % 1;
                    int side = (i & 1) == 0 ? 1 : -1;
                    float x = edge.Position.X + edge.Size.X * ((i * .381966f + .18f) % 1);
                    float y = side == 1 ? edge.End.Y : edge.Position.Y;
                    if (!top && Math.Abs(x - edge.GetCenter().X) < Math.Min(76f, edge.Size.X * .31f))
                        y += side * edge.Size.Y * .62f;
                    float radius = s * (1 - .72f * phase) * (i % 3 == 0 ? 2.2f : 1.35f);
                    var point = new Vector2(x + 5*s*phase, y + side*s*(4+21*phase*phase));
                    var tint = new Color(1, .88f, .31f, Mathf.Sin(phase*Mathf.Pi) * .94f);
                    layer.DrawRect(new Rect2(point - new Vector2(radius,2*radius), new Vector2(2*radius,4*radius)),tint);
                }
            }
        }
        catch (Exception error) { Fail(error); }
    }

    // Native HP digits extend above and below the thin bar. Only widen the middle,
    // leaving room for the first status icon directly under the left end.
    private readonly Vector2[] outline = new Vector2[13];

    private void Stroke(Rect2 edge, bool top, Color color, float width)
    {
        if (top)
        {
            layer.DrawRect(edge, color, false, width);
            return;
        }
        float mid = edge.GetCenter().X;
        float rise = edge.Size.Y * .62f;
        float half = Math.Min(76f, edge.Size.X * .31f);
        float outer = Math.Min(edge.Size.X * .45f, half + rise);
        float a = edge.Position.Y, b = edge.End.Y;
        outline[0] = edge.Position;
        outline[1] = new Vector2(mid-outer, a);
        outline[2] = new Vector2(mid-half, a-rise);
        outline[3] = new Vector2(mid+half, a-rise);
        outline[4] = new Vector2(mid+outer, a);
        outline[5] = new Vector2(edge.End.X, a);
        outline[6] = edge.End;
        outline[7] = new Vector2(mid+outer, b);
        outline[8] = new Vector2(mid+half, b+rise);
        outline[9] = new Vector2(mid-half, b+rise);
        outline[10] = new Vector2(mid-outer, b);
        outline[11] = new Vector2(edge.Position.X, b);
        outline[12] = outline[0];
        layer.DrawPolyline(outline, color, width, true);
    }

    private void Fail(Exception error)
    {
        GD.PrintErr($"[OppressiveCombatUI] Target outline disabled: {error}");
        Dispose();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (GodotObject.IsInstanceValid(tree)) tree.ProcessFrame -= Refresh;
        reticlePath.Dispose();
        healthPath.Dispose();
        if (!GodotObject.IsInstanceValid(layer)) return;
        layer.Draw -= Paint;
        layer.TreeExiting -= Dispose;
        layer.QueueFree();
    }
}
