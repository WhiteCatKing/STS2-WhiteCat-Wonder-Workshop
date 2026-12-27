using Godot;
using System.Text;

namespace OppressiveCombatUI.Modules.ChatBubbles;

// Append only. These indices are shared between preferences and the wire.
internal enum Silhouette : byte { Oval, Round, Swoop, Burst, Cloud, Torn, Tilt, Bolt, Cushion, Corner }
internal readonly record struct Palette(string Name, string English, Color Fill, Color Stroke, Color Text);

internal readonly record struct BubbleStyle(Silhouette Shape, byte Theme)
{
    internal static readonly (string Name, string English)[] Shapes =
    [
        ("经典椭圆","Oval"), ("圆角对话","Rounded"), ("弯月","Swoop"), ("爆炸","Burst"),
        ("思绪云","Thought"), ("撕纸","Torn paper"), ("斜角","Tilt"), ("闪电","Lightning"),
        ("软糖","Cushion"), ("侧角","Corner")
    ];
    internal static readonly Palette[] Themes =
    [
        new("黑白","Ink",Colors.White,Colors.Black,Colors.Black),
        new("薄荷夜","Mint",new("122932eb"),new("96e5d7"),new("eafff8")),
        new("琥珀","Amber",new("fff0cdef"),new("a56423"),new("442318")),
        new("樱雾","Blush",new("ffe1e8eb"),new("b74a70"),new("501933")),
        new("星紫","Dusk",new("302447ec"),new("d7b4ff"),new("fff3ff")),
        new("冰川","Glacier",new("d9f5ffdf"),new("287696"),new("092c49"))
    ];
    internal Palette Colorset => Themes[Theme];
    internal bool Box => Shape is not (Silhouette.Oval or Silhouette.Swoop or Silhouette.Burst or Silhouette.Cloud);
    internal static BubbleStyle Read(int shape, int theme) =>
        new((uint)shape < Shapes.Length ? (Silhouette)shape : default, (uint)theme < Themes.Length ? (byte)theme : default);
}

// The lobby and local test transport use identical frames. Never put style
// information into chat text or accept an author ID from a frame.
internal static class BubblePacket
{
    internal const int Capacity = 4096;
    private static ReadOnlySpan<byte> Prefix => "OCU.Bubble.2 "u8;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    internal static bool Fits(string text) =>
        text.Length <= Capacity && Utf8.GetByteCount(text) <= Capacity - Prefix.Length - 2;

    internal static byte[] Encode(string text, BubbleStyle style)
    {
        var data = new byte[Prefix.Length + 2 + Utf8.GetByteCount(text)];
        Prefix.CopyTo(data);
        data[Prefix.Length] = (byte)style.Shape;
        data[Prefix.Length + 1] = style.Theme;
        Utf8.GetBytes(text, data.AsSpan(Prefix.Length + 2));
        return data;
    }

    internal static bool Decode(ReadOnlySpan<byte> data, out string text, out BubbleStyle style)
    {
        text = "";
        style = default;
        if (data.Length > Capacity) return false;
        if (data.StartsWith(Prefix))
        {
            data = data[Prefix.Length..];
            if (data.Length <= 2) return false;
            style = BubbleStyle.Read(data[0],data[1]);
            data = data[2..];
        }
        else if (data.StartsWith("OCU.Bubble.1 "u8)) data = data[Prefix.Length..];
        else return false;
        try { text = Utf8.GetString(data); }
        catch (DecoderFallbackException) { return false; }
        return !string.IsNullOrWhiteSpace(text);
    }
}
