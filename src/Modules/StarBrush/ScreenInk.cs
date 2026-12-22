using Godot;

namespace OppressiveCombatUI.Modules.StarBrush;

// The paper moves the coverage UV only. The GPU reads the colour at this
// fragment's screen pixel even if a later renderer callback moves the map.
internal static class ScreenInk
{
    public static ShaderMaterial Create(Texture2D sky)
    {
        const VisualShader.Type fragment = VisualShader.Type.Fragment;
        const int output = 0, screen = 2, stars = 3, ink = 4, channels = 5, normalize = 6, limit = 7;
        var graph = new VisualShader();
        graph.SetMode(Shader.Mode.CanvasItem);
        graph.AddNode(fragment, new VisualShaderNodeInput { InputName = "screen_uv" }, new(-600, 0), screen);
        graph.AddNode(fragment, new VisualShaderNodeTexture { Texture = sky }, new(-300, 0), stars);
        graph.AddNode(fragment, new VisualShaderNodeTexture
        {
            Source = VisualShaderNodeTexture.SourceEnum.Source2DTexture
        }, new(-600, 300), ink);
        graph.AddNode(fragment, new VisualShaderNodeVectorDecompose
        {
            OpType = VisualShaderNodeVectorBase.OpTypeEnum.Vector4D
        }, new(-300, 300), channels);

        // Overlapping antialiased lines can leave a fully painted surface at
        // either 254 or 255 alpha. Map both to opaque without a hard edge.
        var opacity = new VisualShaderNodeFloatOp { Operator = VisualShaderNodeFloatOp.OperatorEnum.Mul };
        opacity.SetInputPortDefaultValue(1, 255f / 254f);
        graph.AddNode(fragment, opacity, new(0, 300), normalize);
        graph.AddNode(fragment, new VisualShaderNodeClamp(), new(300, 300), limit);

        void Wire(int from, int port, int to, int input)
        {
            if (graph.ConnectNodes(fragment, from, port, to, input) != Error.Ok)
                throw new InvalidOperationException("星潮贴图连接失败");
        }
        Wire(screen, 0, stars, 0);
        Wire(stars, 0, output, 0);
        Wire(ink, 0, channels, 0);
        Wire(channels, 3, normalize, 0);
        Wire(normalize, 0, limit, 0);
        Wire(limit, 0, output, 1);
        return new ShaderMaterial { Shader = graph };
    }
}
