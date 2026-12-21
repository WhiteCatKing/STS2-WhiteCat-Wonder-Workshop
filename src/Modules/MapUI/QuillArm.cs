using Godot;

namespace OppressiveCombatUI.Modules.MapUI;

// Inner and outer contours in the hand drawing's coordinate system.
// Continue the forearm into a rounded elbow, then turn back towards the body.
internal static class QuillArm
{
    internal readonly record struct Section(float Y, float Left, float Right)
    {
        internal float SourceY => 856 + (Y - 856) * (563f / (1630 - 856));
        internal Vector2 At(float x)
        {
            float start = 388 + .42f * (SourceY - 856);
            return new Vector2(Left + (x - start) * ((Right - Left) / 257f), Y);
        }
    }

    internal static readonly Section[] Sections =
    [
        new(856,388,645), new(875,395,654), new(895,403,662),
        new(915,412,668), new(935,422,672), new(955,434,675),
        new(970,445,676), new(980,453,676), new(985,455,676),
        new(995,452,676), new(1010,445,675), new(1030,434,673),
        new(1050,421,670), new(1070,407,665), new(1090,393,659),
        new(1110,379,652), new(1130,365,643), new(1150,352,633),
        new(1170,340,621), new(1190,328,608), new(1230,306,582),
        new(1270,285,557), new(1350,248,514), new(1450,204,470),
        new(1630,128,402)
    ];
}
