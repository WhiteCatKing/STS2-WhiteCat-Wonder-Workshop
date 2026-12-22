using Godot;
using HarmonyLib;
using OppressiveCombatUI.Core;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Runs;
using static Godot.GodotObject;

namespace OppressiveCombatUI.Modules.BrushSize;

// The swatch is drawn in UI space. Its diameter includes the map zoom and
// the conversion from the native half-resolution drawing viewport.
internal sealed class BrushPreview : IDisposable
{
    private readonly Control badge = new()
    {
        Name = "OCU_BrushPreview", MouseFilter = Control.MouseFilterEnum.Ignore,
        ZIndex = 202, Visible = false
    };
    private readonly TextureRect disc = new()
    {
        MouseFilter = Control.MouseFilterEnum.Ignore, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize
    };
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
        badge.AddChild(swatch);
        swatch.AddChild(profile);
        disc.Texture = swatch.GetTexture();
        const int sides = 64;
        var points = new Vector2[sides + 1];
        var triangles = new Godot.Collections.Array();
        points[0] = Vector2.One * (Side * .5f);
        for (int i = 0; i < sides; i++)
        {
            points[i + 1] = points[0] + Vector2.FromAngle(i * Mathf.Tau / sides) * (Side * .5f);
            triangles.Add(new int[] { 0, i + 1, (i + 1) % sides + 1 });
        }
        profile.Polygon = points;
        profile.Polygons = triangles;
        badge.Draw += DrawBadge;
    }

    public void Show(NMapDrawings drawings, PackedScene pen, ShaderMaterial? material,
        Vector2 anchor, Rect2 slider, float factor)
    {
        bool stars = material != null;
        if (native == null)
        {
            // Measure both pens once per opening. Changing the active pen
            // only changes the disc, never the backing plate or its anchor.
            var basePen = pen.Instantiate<Line2D>();
            try { skyWidth = basePen.Width * BrushPresentation.SolidWidth; }
            finally { basePen.Free(); }

            var player = LocalContext.GetMe(RunManager.Instance.DebugOnlyGetState()!);
            var factory = AccessTools.DeclaredMethod(typeof(NMapDrawings), "CreateLineForPlayer");
            var sample = (Line2D)factory.Invoke(drawings, [player, false])!;
            try { native = new(sample.Width, sample.DefaultColor, sample.Texture, sample.Material); }
            finally { sample.Free(); }

            float maxWidth = Math.Max(skyWidth, native.Width);
            badge.Size = Vector2.One * (2 * Math.Max(32, maxWidth * WidthScale.At(1) + 8));
            badge.QueueRedraw();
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
        float diameter = (stars ? skyWidth : native.Width) * 2 * scale * factor;
        float radius = badge.Size.X * .5f;
        // Large skin brushes need a separate space to the right of the track.
        float gap = anchor.Y - slider.End.Y;
        float x = Mathf.Lerp(anchor.X + 14, slider.End.X + 8,
            Mathf.SmoothStep(gap - 11, gap - 1, radius));
        float bottom = badge.GetViewportRect().End.Y;
        float room = (bottom - badge.GetParent<Control>().GetGlobalTransformWithCanvas().Origin.Y)
            / badge.GetGlobalTransformWithCanvas().Y.Length();
        badge.Position = new(x, Math.Min(anchor.Y - radius, room - radius * 2 - 4));
        disc.Size = Vector2.One * diameter;
        disc.Position = (badge.Size - disc.Size) * .5f;
        badge.Show();
    }

    private void DrawBadge()
    {
        float radius = badge.Size.X * .5f;
        var c = badge.Size * .5f;
        badge.DrawCircle(c, radius, new Color("0e1119e8"), true, -1, true);
        badge.DrawArc(c, radius - 2, 0, Mathf.Tau, 64, new Color("d5bf86c0"), 1.4f, true);
    }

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
            if (IsInstanceValid(disc) && disc.GetParent() == badge) badge.Draw -= DrawBadge;
            badge.QueueFree();
        }
        if (IsInstanceValid(disc) && disc.GetParent() == null) disc.QueueFree();
        if (IsInstanceValid(swatch) && swatch.GetParent() == null) swatch.QueueFree();
        if (IsInstanceValid(profile) && profile.GetParent() == null) profile.QueueFree();
    }
}
