using Godot;
using OppressiveCombatUI.Core;
using static Godot.GodotObject;

namespace OppressiveCombatUI.Modules.StarBrush;

// One local, transparent drawing surface per player. Native lines only supply
// coordinates and order. Skin shaders, gradients, particles and widths never
// enter this surface. Erasers replay in order, so later ink can fill a gap.
internal sealed class StrokeCoverage(SubViewport ink, PackedScene pen, PackedScene rubber, BrushPresentation brush) : IDisposable
{
    private readonly SubViewport surface = new()
    {
        Name = "OCU_StrokeCoverage", Disable3D = true, TransparentBg = true, GuiDisableInput = true,
        RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
    };
    private readonly List<(Line2D Source, Line2D Copy)> strokes = [];
    private bool subscribed;
    private bool changed = true;
    private bool redrawPending;

    public Texture2D Mount(Node parent)
    {
        parent.AddChild(surface);
        ink.ChildOrderChanged += Invalidate;
        subscribed = true;
        return surface.GetTexture();
    }

    private void Invalidate() => changed = true;

    private bool first = true;
    private Func<Line2D, float>? factor;

    public void Update(RiftEffects effects)
    {
        if (factor != brush.WidthFactor)
        {
            factor = brush.WidthFactor;
            Trim(0);
            first = changed = true;
        }
        bool dirty = surface.Size != ink.Size;
        bool replay = first || dirty;
        first = false;
        if (dirty) surface.Size = ink.Size;
        if (changed)
        {
            changed = false;
            dirty = true;
            int index = 0;
            for (int i = 0; i < ink.GetChildCount(); i++)
            {
                if (ink.GetChild(i) is not Line2D line || line.IsQueuedForDeletion()) continue;
                if (index >= strokes.Count || strokes[index].Source != line)
                {
                    replay |= index < strokes.Count;
                    Trim(index);
                    var scene = line.SceneFilePath == rubber.ResourcePath ? rubber : pen;
                    var copy = scene.Instantiate<Line2D>();
                    copy.Position = Vector2.Zero;
                    copy.DefaultColor = Colors.White;
                    if (scene == pen && factor != null) copy.Width *= factor(line);
                    var points = line.Points;
                    copy.Points = points;
                    if (!replay) effects.Stroke(points, 0, copy.Width, scene == rubber, true);
                    surface.AddChild(copy);
                    strokes.Add((line, copy));
                }
                else Sync(index, effects, ref replay);
                index++;
            }
            replay |= index < strokes.Count;
            Trim(index);
        }
        // The game appends points to one active line at the end of each player's list.
        else if (strokes.Count != 0) dirty |= Sync(strokes.Count - 1, effects, ref replay);

        if (replay)
        {
            effects.Reset(ink.Size);
            foreach (var (line, copy) in strokes)
                effects.Stroke(copy.Points, 0, copy.Width, line.SceneFilePath == rubber.ResourcePath, false);
        }

        // FramePreDraw can run after Godot has submitted this frame's Line2D mesh.
        // Keep the next render too, then reuse the finished mask while idle.
        if (dirty || redrawPending) surface.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        redrawPending = dirty;
    }

    private bool Sync(int index, RiftEffects effects, ref bool replay)
    {
        var (line, copy) = strokes[index];
        int previous = copy.GetPointCount();
        if (line.GetPointCount() == previous) return false;
        var points = line.Points;
        copy.Points = points;
        replay |= points.Length < previous;
        if (!replay) effects.Stroke(points, previous, copy.Width, line.SceneFilePath == rubber.ResourcePath, true);
        return true;
    }

    private void Trim(int count)
    {
        for (int i = strokes.Count - 1; i >= count; i--)
        {
            strokes[i].Copy.Hide();
            strokes[i].Copy.QueueFree();
            strokes.RemoveAt(i);
        }
    }

    public void Dispose()
    {
        if (subscribed && IsInstanceValid(ink)) ink.ChildOrderChanged -= Invalidate;
        subscribed = false;
        if (IsInstanceValid(surface)) surface.QueueFree();
        strokes.Clear();
    }
}
