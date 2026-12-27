using Godot;
using MegaCrit.Sts2.Core.Localization;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal sealed partial class Composer
{
    private readonly Dictionary<Silhouette,BubbleArt.Outline> samples = [];
    private readonly Dictionary<Silhouette,Vector2[]> thumbnails = [];

    private void StylePicker(Rect2 tray)
    {
        bool zh = Chinese || LocManager.Instance.Language is "zhs" or "zht";
        bool traditional = Lang.Id == "zht";
        var style = chat.Style;
        float width = Math.Min(410, screen.X - tray.End.X - 32);
        float left = screen.X - width - 18;
        float top = tray.Position.Y + 34;
        float buttonWidth = (width - 8) / 2;
        float height = Math.Min(52, tray.Size.Y * .16f);
        Button(new(left,top,buttonWidth,height),"shape", zh ? (traditional ? "氣泡框形狀  ▴" : "气泡框形状  ▴") : "Shape  ▴",19,true,menu == 3);
        Button(new(left + buttonWidth + 8,top,buttonWidth,height),"theme", zh ? (traditional ? "氣泡框配色  ▴" : "气泡框配色  ▴") : "Colors  ▴",19,true,menu == 4);

        var panel = new Rect2(left,top + height + 8,width,tray.End.Y - 30 - (top + height + 8));
        Box(surface,panel,new Color("57737a"),16);
        Box(surface,panel.Grow(-2),new Color("142833"),14);
        var area = panel.Grow(-12);
        area.Size -= new Vector2(0,35);
        Box(surface,area,new Color("0d1e28"),10);
        var shape = BubbleStyle.Shapes[(int)style.Shape];
        var palette = style.Colorset;
        string caption = zh ? shape.Name + "   ·   " + palette.Name : shape.English + "   ·   " + palette.English;
        Text(surface,new(left,area.End.Y + 4,width,34),caption,17,Muted);

        if (!samples.TryGetValue(style.Shape,out var sample))
        {
            var radius = new Vector2(109,54);
            var body = BubbleArt.Body(style.Shape,radius);
            samples[style.Shape] = sample = BubbleArt.Trace(body,radius,style.Shape,new(-66,103));
        }
        float zoom = Math.Min((area.Size.X-16)/228,(area.Size.Y-14)/158);
        surface.DrawSetTransform(area.GetCenter()-new Vector2(0,22*zoom),0,Vector2.One*zoom);
        surface.DrawColoredPolygon(sample.Fill,palette.Fill);
        if (sample.Stroke.Length > 2) surface.DrawPolyline([.. sample.Stroke,sample.Stroke[0]],palette.Stroke,2,true);
        foreach (var (point,radius) in sample.Dots)
        {
            surface.DrawCircle(point,radius,palette.Fill,true,-1,true);
            if (radius >= 4) surface.DrawCircle(point,radius * .7f,palette.Stroke,false,radius * .16f,true);
        }
        Text(surface,new(-76,-25,152,50),zh ? "出发吧！" : "Let's go!",Overlay.Size,palette.Text);
        surface.DrawSetTransform(Vector2.Zero);

        if (menu is not (3 or 4)) return;
        // Keep both columns clear of the text field and the history handle.
        width = Math.Min(344, screen.X - 86 - edit.Position.X - edit.Size.X);
        left = screen.X - 54 - width;
        buttonWidth = (width - 8) / 2;
        bool forms = menu == 3;
        int count = forms ? BubbleStyle.Shapes.Length : BubbleStyle.Themes.Length;
        int rows = (count+1)/2;
        float step = Math.Min(50,(top - 24)/rows);
        float py = top - rows*step - 10 + 34 * (1-menuSlide);
        Box(surface,new(left-6,py-6,width+12,rows*step+8),Dark,12);
        for (int i=0; i<count; i++)
        {
            var cell = new Rect2(left + i%2 * (buttonWidth+8),py+i/2*step,buttonWidth,step-5);
            bool active = forms ? i == (int)style.Shape : i == style.Theme;
            var action = (forms ? "shape/" : "theme/") + i;
            Button(cell,action,"",18,true,active);
            var fg = active ? Dark : Ivory;
            if (buttonWidth < 122)
            {
                var item = forms ? BubbleStyle.Shapes[i] : (BubbleStyle.Themes[i].Name, BubbleStyle.Themes[i].English);
                Text(surface,cell,zh ? item.Name : item.English,14,fg);
                continue;
            }
            var center = new Vector2(cell.Position.X + 24,cell.GetCenter().Y - 2);
            string label;
            if (forms)
            {
                var kind = (Silhouette)i;
                var item = BubbleStyle.Shapes[i];
                label = zh ? item.Name : item.English;
                if (!thumbnails.TryGetValue(kind,out var small))
                {
                    var r = new Vector2(15,10);
                    thumbnails[kind] = small = BubbleArt.Trace(BubbleArt.Body(kind,r),r,kind,new(-10,17)).Fill;
                }
                surface.DrawColoredPolygon(small.Select(v => center+v).ToArray(),fg);
            }
            else
            {
                var item = BubbleStyle.Themes[i];
                label = zh ? item.Name : item.English;
                surface.DrawCircle(center,13,item.Fill,true,-1,true);
                surface.DrawCircle(center,10,item.Stroke,false,2,true);
            }
            Text(surface,new(cell.Position+new Vector2(43,-1),cell.Size-new Vector2(48,0)),label,17,fg);
        }
    }
}
