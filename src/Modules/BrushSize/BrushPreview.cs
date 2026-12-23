using Godot;
using HarmonyLib;
using OppressiveCombatUI.Core;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Runs;
using static Godot.GodotObject;

namespace OppressiveCombatUI.Modules.BrushSize;

internal sealed class BrushPreview : IDisposable
{
    // All frame measurements are in toolbar units, independent of the skin and map zoom.
    private const float Radius = 32, WindowRadius = Radius - 2, Gap = 14;
    private const int Sides = 64;
    private static readonly Vector2 Center = Vector2.One * Radius;
    private readonly Control badge = new()
    {
        Name = "OCU_BrushPreview", MouseFilter = Control.MouseFilterEnum.Ignore,
        Size = Center * 2, ZIndex = 202, Visible = false
    };
    private readonly Polygon2D disc = new() { Name = "Swatch", Position = Center };
    private readonly Node2D rim = new() { Name = "Rim" };
    private readonly Vector2[] circle = new Vector2[Sides];
    private readonly Vector2[] sampleUv = new Vector2[Sides];
    private float sampledFraction;
    // Wrap the *rendered* cross-section of the current pen around a disc.
    // Line2D.Width includes transparent texels. Keep the native shader here
    // and sample the screen-space sky only in the final UI pass.
    private const int Side = 128;
    private readonly SubViewport swatch = new()
    {
        Size = new(Side, Side), Disable3D = true, TransparentBg = true, GuiDisableInput = true,
        RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
    };
    private readonly Polygon2D profile = new();

    private sealed record PenStyle(float Width, Color Color, Texture2D? Texture, Material? Material);
    private PenStyle? native;
    private float skyWidth;
    private ShaderMaterial? currentMaterial;

    public void Mount(Control parent)
    {
        parent.AddChild(badge);
        badge.AddChild(disc);
        badge.AddChild(rim);
        badge.AddChild(swatch);
        swatch.AddChild(profile);
        disc.Texture = swatch.GetTexture();
        var points = new Vector2[Sides + 1];
        var triangles = new Godot.Collections.Array();
        points[0] = Vector2.One * (Side * .5f);
        for (int i = 0; i < Sides; i++)
        {
            circle[i] = Vector2.FromAngle(i * Mathf.Tau / Sides);
            points[i + 1] = points[0] + circle[i] * (Side * .5f);
            triangles.Add(new int[] { 0, i + 1, (i + 1) % Sides + 1 });
        }
        profile.Polygon = points;
        profile.Polygons = triangles;
        disc.Polygon = circle;
        badge.Draw += DrawBacking;
        rim.Draw += DrawRim;
    }

    public void Show(NMapDrawings drawings, PackedScene pen, ShaderMaterial? material,
        Vector2 anchor, float factor, bool shared)
    {
        bool stars = material != null;
        if (native == null)
        {
            var basePen = pen.Instantiate<Line2D>();
            try { skyWidth = basePen.Width * BrushPresentation.SolidWidth; }
            finally { basePen.Free(); }

            var player = LocalContext.GetMe(RunManager.Instance.DebugOnlyGetState()!);
            var factory = AccessTools.DeclaredMethod(typeof(NMapDrawings), "CreateLineForPlayer");
            var sample = (Line2D)factory.Invoke(drawings, [player, false])!;
            try { native = new(sample.Width, sample.DefaultColor, sample.Texture, sample.Material); }
            finally { sample.Free(); }
        }
        if (!badge.Visible || currentMaterial != material)
        {
            profile.Color = stars ? Colors.White : native.Color;
            profile.Texture = stars ? null : native.Texture;
            profile.Material = stars ? null : native.Material;
            if (profile.Texture is { } texture)
            {
                var size = texture.GetSize();
                var uv = new Vector2[profile.Polygon.Length];
                uv[0] = size * .5f;
                Array.Fill(uv, new Vector2(size.X * .5f, size.Y), 1, uv.Length - 1);
                profile.UV = uv;
            }
            else profile.UV = [];
            disc.Material = currentMaterial = material;
            swatch.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        }
        float scale = drawings.GetGlobalTransformWithCanvas().X.Length() /
            badge.GetGlobalTransformWithCanvas().X.Length();
        float basis = stars ? skyWidth : native.Width;
        float diameter = (basis + (shared ? skyWidth : basis) * (factor - 1)) * 2 * scale;
        badge.Position = anchor + new Vector2(Gap, -Radius);
        // The window can reveal just the middle of a wide pen. Crop its UVs
        // by the same ratio as the geometry so each texel keeps its true scale.
        float visibleRadius = Math.Min(WindowRadius, diameter * .5f);
        disc.Scale = Vector2.One * visibleRadius;
        float fraction = diameter > WindowRadius * 2 ? WindowRadius * 2 / diameter : 1;
        if (sampledFraction != fraction)
        {
            sampledFraction = fraction;
            for (int i = 0; i < Sides; i++)
                sampleUv[i] = (Vector2.One + circle[i] * fraction) * (Side * .5f);
            disc.UV = sampleUv;
        }
        badge.Show();
    }

    private void DrawBacking() => badge.DrawCircle(Center, Radius, new Color("0e1119e8"), true, -1, true);

    private void DrawRim() => rim.DrawArc(Center, WindowRadius, 0, Mathf.Tau, Sides,
        new Color("d5bf86c0"), 1.4f, true);

    public void Hide()
    {
        if (IsInstanceValid(swatch)) swatch.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        if (IsInstanceValid(profile))
        {
            profile.Texture = null;
            profile.Material = null;
        }
        native = null;
        currentMaterial = null;
        if (IsInstanceValid(badge)) badge.Hide();
        if (IsInstanceValid(disc)) disc.Material = null;
    }

    public void Dispose()
    {
        Hide();
        if (IsInstanceValid(badge))
        {
            badge.Draw -= DrawBacking;
            badge.QueueFree();
        }
        if (IsInstanceValid(rim))
        {
            rim.Draw -= DrawRim;
            if (rim.GetParent() == null) rim.QueueFree();
        }
        if (IsInstanceValid(disc) && disc.GetParent() == null) disc.QueueFree();
        if (IsInstanceValid(swatch) && swatch.GetParent() == null) swatch.QueueFree();
        if (IsInstanceValid(profile) && profile.GetParent() == null) profile.QueueFree();
    }
}
