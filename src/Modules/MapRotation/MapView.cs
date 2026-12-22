using Godot;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

namespace OppressiveCombatUI.Modules.MapRotation;

internal sealed class MapView : IDisposable
{
    private readonly Control paper, points, background;
    private readonly NMapMarker marker;
    private readonly NMapShareButton share;
    private readonly Vector2 initialPivot, markerPivot;
    private readonly List<NMapPoint> icons = new();
    private readonly FlipButton button;
    private Vector2 pivot, lastMarkerPivot;
    private float applied, clearance;
    private Vector2 measured;
    private bool dirty = true;
    private bool open;
    private ulong last;
    private NMapPoint? marked;
    internal readonly NMapScreen Map;
    internal readonly MapTurn Turn;

    internal MapView(NMapScreen map, bool horizontal, Action click)
    {
        Map = map;
        Turn = new MapTurn(horizontal);
        paper = map.GetNode<Control>("TheMap");
        points = paper.GetNode<Control>("Points");
        marker = paper.GetNode<NMapMarker>("MapMarker");
        background = paper.GetNode<Control>("MapBg");
        share = map.GetNode<NMapShareButton>("%ShareButton");
        var legend = map.GetNode<Control>("MapLegend");
        pivot = initialPivot = paper.PivotOffset;
        lastMarkerPivot = markerPivot = marker.PivotOffset;
        if (legend.HasNode("OCU_FlipMap") || !pivot.IsZeroApprox() || !LayoutOwned())
            throw new InvalidOperationException("地图已有其他布局，保留原效果");
        button = new FlipButton(legend, click);
        points.ChildOrderChanged += Refresh;
    }

    private void Refresh() => dirty = true;
    internal bool Active => open && Map.IsOpen && !share.IsTakingScreenshot()
        && paper.GetParent() == Map && Map.IsVisibleInTree();

    internal bool OnButton(Vector2 screen) => Active && button.Hit.IsVisibleInTree() &&
        new Rect2(Vector2.Zero, button.Hit.Size).HasPoint(
            button.Hit.GetGlobalTransformWithCanvas().AffineInverse() * screen);

    private bool LayoutOwned() =>
        paper.GetParent() == Map && points.GetParent() == paper && marker.GetParent() == paper &&
        Map.Drawings.GetParent() == paper && background.GetParent() == paper &&
        Mathf.IsEqualApprox(paper.Rotation, applied) && paper.PivotOffset.IsEqualApprox(pivot)
        && paper.Scale.IsEqualApprox(Vector2.One) && points.Scale.IsEqualApprox(Vector2.One)
        && Mathf.IsZeroApprox(points.Rotation) && Mathf.IsEqualApprox(marker.Rotation, -applied)
        && marker.PivotOffset.IsEqualApprox(lastMarkerPivot);

    internal void Advance()
    {
        // Vanilla borrows TheMap for a full vertical export in a SubViewport.
        if (share.IsTakingScreenshot() || !Map.IsVisibleInTree())
        {
            if (open) Restore();
            open = false;
            return;
        }
        if (!LayoutOwned()) throw new InvalidOperationException("地图画布已被其他布局接管");
        if (dirty)
        {
            foreach (var icon in icons)
                if (GodotObject.IsInstanceValid(icon) && Mathf.IsEqualApprox(icon.Rotation, -applied))
                    icon.Rotation = 0;
            icons.Clear();
            foreach (var child in points.GetChildren())
            {
                if (child is not NMapPoint node || node.IsQueuedForDeletion()) continue;
                if (!Mathf.IsZeroApprox(node.Rotation))
                    throw new InvalidOperationException("地图节点已有旋转布局");
                icons.Add(node);
                node.Rotation = -applied;
            }
            dirty = false;
            marked = null;
            measured = Vector2.Zero;
        }

        ulong now = Time.GetTicksUsec();
        float dt = open ? (now - last) / 1_000_000f : 0;
        last = now;
        if (!open) Turn.Finish();
        open = true;
        button.Update(dt);
        Turn.Step(dt);
        float angle = Turn.Angle;

        foreach (var icon in icons)
            if (!Mathf.IsEqualApprox(icon.Rotation, -applied) || icon.GetParent() != points)
                throw new InvalidOperationException("地图节点布局已更改");

        // Preserve the game's Position property, including its start-of-act
        // tween, row centring, resize and close animation.
        var frame = MapTurn.Frame(Map.Size);
        if (measured != Map.Size && icons.Count > 0)
        {
            // Jitter on the outermost columns can put a node below the
            // toolbar. Pan just enough to keep both edges in view at 1:1.
            float left = icons.Min(n => n.Position.X);
            float right = icons.Max(n => n.Position.X + n.Size.X);
            clearance = MapTurn.Clearance(frame, left, right);
            measured = Map.Size;
        }
        var nextPivot = angle == 0 ? initialPivot :
            MapTurn.Pivot(frame.GetCenter(), paper.Position, angle, clearance);
        if (pivot != nextPivot) paper.PivotOffset = pivot = nextPivot;
        UpdateMarker(angle);
        if (angle == applied) return;
        paper.Rotation = angle;
        foreach (var icon in icons) icon.Rotation = -angle;
        marker.Rotation = -angle;
        applied = angle;
    }

    private void UpdateMarker(float angle)
    {
        // Vanilla anchors the separate portrait to the top middle of a point.
        // Match that anchor, including the native bounce, then use the same
        // junction as the node and its selection circle.
        var centre = markerPivot;
        if (angle != 0 && marker.Visible && icons.Count != 0)
        {
            var top = marker.Position + new Vector2(marker.Size.X / 2, 35);
            static Vector2 Anchor(Control n) => n.Position + new Vector2(n.Size.X / 2, 0);
            if (marked == null || Anchor(marked).DistanceSquaredTo(top) > 40 * 40)
                marked = icons.MinBy(n => Anchor(n).DistanceSquaredTo(top))!;
            centre = marked.Position + marked.PivotOffset - marker.Position;
        }
        if (lastMarkerPivot != centre) marker.PivotOffset = lastMarkerPivot = centre;
    }

    internal float Rebound(float y, float dt)
    {
        // Exclude the transparent end margins of the vanilla parchment.
        var paperRect = new Rect2(background.Position, background.Size).GrowIndividual(0, -80, 0, -80);
        return MapTurn.Rebound(y, MapTurn.Frame(Map.Size), paperRect, dt);
    }

    private void Restore()
    {
        if (GodotObject.IsInstanceValid(paper))
        {
            if (Mathf.IsEqualApprox(paper.Rotation, applied)) paper.Rotation = 0;
            if (paper.PivotOffset.IsEqualApprox(pivot)) paper.PivotOffset = initialPivot;
        }
        if (GodotObject.IsInstanceValid(marker))
        {
            if (Mathf.IsEqualApprox(marker.Rotation, -applied)) marker.Rotation = 0;
            if (marker.PivotOffset.IsEqualApprox(lastMarkerPivot)) marker.PivotOffset = markerPivot;
        }
        foreach (var icon in icons)
            if (GodotObject.IsInstanceValid(icon) && Mathf.IsEqualApprox(icon.Rotation, -applied))
                icon.Rotation = 0;
        applied = 0;
        pivot = initialPivot;
        lastMarkerPivot = markerPivot;
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(points)) points.ChildOrderChanged -= Refresh;
        Restore();
        button.Dispose();
    }
}
