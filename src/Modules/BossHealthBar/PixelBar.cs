using Godot;

namespace OppressiveCombatUI.Modules.BossHealthBar;

// Original pixel art. Coordinates are in a 512 x 22 grid, with the life reservoir at x=16..496.
internal static class PixelBar
{
    private static readonly Color Ink = new("150f20"), Iron = new("433045"), Edge = new("9a6659"),
        Brass = new("d6985d"), Light = new("ffe1a0"), Dark = new("271427"), Empty = new("401d30"),
        Blood = new("de1d43"), Red = new("fb3945"), Glint = new("ff8970"), Shade = new("a50e3a"),
        Deep = new("690d31"), Burn = new("ffb960");

    // The outer horn, stepped gold bevel and inner garnet form a single mirrored finial.
    private static readonly string[] Finial =
    [
        "  ##                 ",
        "  #l##               ",
        "  #lbm##       ###   ",
        "  #lbbsm##   ##lb#   ",
        "   #bbsms####lblm#   ",
        "   ##msm#lll#bsm#### ",
        "  ##smm#lbbb#m##sbb##",
        " ##bsm#lb###b#m##### ",
        "##lbm#lb#ggg#b#mmsb# ",
        "#llb#lb#ggwrr#b#mm## ",
        " #bs#b#ggwrrrd#b#s#  ",
        " #ms#b#grrrddd#b#s#  ",
        "#bbm#mb#rrddd#b#mm## ",
        "##bmw#mb#ddd#b#mmsb# ",
        " ##msm#mb###b#m##### ",
        "  ##smm#mbbb#m##sbb##",
        "   ##msm#mmm#bsm#### ",
        "   #ssmms####msbm#   ",
        "  #bssmm##   ##sm#   ",
        "  #bsm##       ###   ",
        "  #m##               ",
        "  ##                 "
    ];

    public static void Draw(Control view, float hp, float lag)
    {
        var size = view.Size;
        if (size.X <= 0 || size.Y <= 0) return;
        float px = size.X * .798f / 512;
        float py = Math.Min(px, size.Y * .062f / 22);
        var x0 = size.X * .5f - 256 * px;
        var y0 = size.Y * .106f - 11 * py;
        void Rect(float x, float y, float width, float height, Color c)
        {
            var left = Mathf.Round(x0 + x * px);
            var top = Mathf.Round(y0 + y * py);
            var w = Mathf.Round(x0 + (x + width) * px) - left;
            var h = Mathf.Round(y0 + (y + height) * py) - top;
            if (w > 0 && h > 0) view.DrawRect(new Rect2(left, top, w, h), c);
        }
        Rect(12, 3, 488, 16, Ink);
        Rect(13, 4, 486, 14, Iron);
        Rect(13, 4, 486, 1, Brass);
        Rect(14, 5, 484, 1, Edge);
        Rect(13, 17, 486, 1, Edge);
        Rect(14, 6, 484, 10, Ink);
        Rect(16, 7, 480, 8, Dark);
        Rect(16, 8, 480, 5, Empty);
        var width = hp * 480;
        if (lag > hp) Rect(16 + width, 7, 480 * (lag - hp), 8, Burn);
        Rect(16, 7, width, 8, Blood);
        Rect(16, 7, width, 1, Glint);
        Rect(16, 8, width, 2, Red);
        Rect(16, 12, width, 2, Shade);
        Rect(16, 14, width, 1, Deep);
        if (hp is > 0 and < 1) Rect(16 + Math.Max(0, width - 1), 7, Math.Min(1, width), 8, Light);
        for (int i = 1; i < 20; i++)
        {
            int x = 16 + i * 24;
            if (i % 5 == 0)
            {
                Rect(x - 2, 3, 4, 3, Ink);
                Rect(x - 1, 4, 2, 2, Light);
                Rect(x - 1, 6, 2, 2, Brass);
                Rect(x - 1, 14, 2, 3, Edge);
            }
            else Rect(x, 5, 1, 2, i % 2 == 0 ? Brass : Iron);
        }
        for (int y = 0; y < Finial.Length; y++)
        {
            var row = Finial[y];
            for (int x = 0; x < row.Length; x++)
            {
                if (row[x] == ' ') continue;
                var color = row[x] switch
                {
                    'l' => Light, 'b' => Brass, 'm' => Iron, 's' => Edge, 'r' => Blood,
                    'g' => Glint, 'd' => Deep, 'w' => Colors.White, _ => Ink
                };
                Rect(x, y, 1, 1, color);
                Rect(511 - x, y, 1, 1, color);
            }
        }
    }
}
