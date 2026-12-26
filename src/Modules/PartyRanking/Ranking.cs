using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using STS2RitsuMetrics.Api;
using STS2RitsuMetrics.Ui;

namespace OppressiveCombatUI.Modules.PartyRanking;

internal sealed class Ranking(NMultiplayerPlayerStateContainer list, Control window, Action<Exception> fail) : IDisposable
{
    internal NMultiplayerPlayerStateContainer List => list;
    internal Control Window => window;
    internal int Count => rows.Count;
    internal bool Valid => Alive(list) && Alive(window) && window.IsVisibleInTree() && Alive(root);
    private static bool Alive(Node node) => GodotObject.IsInstanceValid(node) && node.IsInsideTree() && !node.IsQueuedForDeletion();

    private readonly uint layer = window.VisibilityLayer;
    private readonly Control.MouseBehaviorRecursiveEnum mouse = window.MouseBehaviorRecursive;
    private readonly Control.FocusBehaviorRecursiveEnum focus = window.FocusBehaviorRecursive;
    private readonly Control root = new() { Name = "OCU_PartyRanking", MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly DashboardDropdown picker = new() { Name = "Metric", MinimumPopupWidth = 330, PopupRowHeight = 35 };
    private readonly Button settings = new() { Name = "Settings" };
    private readonly List<PlayerRow> rows = [];
    private Metrics.Option[] options = [];
    private Array? menu;
    private DashboardRenderContext? previous;
    private int selection = -1;
    private bool hidden;

    internal void Mount(IReadOnlyList<Player> players)
    {
        var parent = list.GetParent();
        if (parent.HasNode("OCU_PartyRanking") || layer == 0 || mouse == Control.MouseBehaviorRecursiveEnum.Disabled)
            throw new InvalidOperationException("Player list or dashboard already managed by another UI.");
        parent.AddChild(root);
        // The transparent bottom of TopBar/BgImage extends over the title's click target.
        var top = parent.GetNodeOrNull<Control>("TopBar");
        parent.MoveChild(root, Math.Max(list.GetIndex(), top?.GetIndex() ?? 0) + 1);
        var font = Metrics.Selector(window).GetThemeFont("font");
        ButtonStyle(picker, font, 21, new Color("ffe4a2"));
        ButtonStyle(settings, font, 18, new Color("bcd0d3"));
        picker.Position = new(0, 0);
        Decorate(picker, true);
        Decorate(settings, false);
        picker.ItemSelected += Choose;
        settings.Pressed += Settings;
        root.AddChild(picker);
        root.AddChild(settings);
        var native = list.GetChildren().OfType<NMultiplayerPlayerState>().ToDictionary(v => v.Player.NetId);
        foreach (var player in players)
        {
            var state = players.Count == 1 ? null : native[player.NetId];
            var row = new PlayerRow(player, state, root, font, fail);
            rows.Add(row);
        }
        settings.Position = new(0, 41 + PlayerRow.Step * players.Count);
        settings.Size = new(118, 30);
        // Visible is RitsuMetrics' refresh/auto-hide switch. Keep it entirely under its control.
        hidden = true;
        window.VisibilityLayer = 0;
        window.MouseBehaviorRecursive = Control.MouseBehaviorRecursiveEnum.Disabled;
        window.FocusBehaviorRecursive = Control.FocusBehaviorRecursiveEnum.Disabled;
    }

    private static void Decorate(Button button, bool header)
    {
        var ink = new Color(header ? "ffd77b" : "bdd8df");
        button.Draw += () =>
        {
            var p = new Vector2(12, button.Size.Y / 2);
            if (header) RowArt.Bars(button, p - new Vector2(8, 0), ink);
            else
            {
                button.DrawArc(p, 7, 0, Mathf.Tau, 24, ink, 2, true);
                button.DrawCircle(p, 2.5f, ink, true, -1, true);
                for (int i = 0; i < 8; i++)
                {
                    var axis = Vector2.FromAngle(i * Mathf.Pi / 4);
                    button.DrawLine(p + axis * 7, p + axis * 10, ink, 3, true);
                }
            }
            float x = button.Size.X + 4;
            if (x < 307)
            {
                var end = new Color(ink, .07f);
                var line = new Color(ink, .72f);
                button.DrawPolygon([new(x,p.Y-1),new(323,p.Y-1),new(323,p.Y+1),new(x,p.Y+1)], [line,end,end,line]);
                button.DrawColoredPolygon([new(x,p.Y-4),new(x+4,p.Y),new(x,p.Y+4),new(x-4,p.Y)],ink);
            }
        };
    }

    private static void ButtonStyle(Button button, Font font, int size, Color color)
    {
        button.CustomMinimumSize = Vector2.Zero;
        button.Icon = null;
        button.Alignment = HorizontalAlignment.Left;
        button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        button.FocusMode = Control.FocusModeEnum.Click;
        button.Flat = true;
        foreach (var style in new[] { "normal", "hover", "pressed", "focus", "hover_pressed" })
            button.AddThemeStyleboxOverride(style, new StyleBoxEmpty { ContentMarginLeft = 29 });
        button.AddThemeFontOverride("font", font);
        button.AddThemeFontSizeOverride("font_size", size);
        button.AddThemeConstantOverride("outline_size", 5);
        button.AddThemeColorOverride("font_outline_color", new Color("0a1119df"));
        button.AddThemeColorOverride("font_color", color);
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        button.AddThemeColorOverride("font_pressed_color", Colors.White);
    }

    private void Settings()
    {
        try { if (Valid) RankingPage.Open(); }
        catch (Exception error) { fail(error); }
    }

    private void Choose(long index)
    {
        try
        {
            if (Valid && index >= 0 && index < options.Length)
                Metrics.Choose(window, options[index].Metric);
        }
        catch (Exception error) { fail(error); }
    }

    internal void Refresh()
    {
        if (window.VisibilityLayer != 0 || window.MouseBehaviorRecursive != Control.MouseBehaviorRecursiveEnum.Disabled
            || window.FocusBehaviorRecursive != Control.FocusBehaviorRecursiveEnum.Disabled || root.GetParent() != list.GetParent())
            throw new InvalidOperationException("Dashboard visibility or player list owner changed.");
        var current = Metrics.Menu(window);
        var title = Metrics.Selector(window);
        if (!ReferenceEquals(menu, current))
        {
            options = Metrics.Options(current).ToArray();
            picker.Clear();
            foreach (var item in options) picker.AddItem(item.Name);
            menu = current;
            selection = -1;
            settings.Text = LocManager.Instance.Language switch
            {
                "zhs" => "排名设置", "zht" => "排名設定", "jpn" => "順位設定", "kor" => "순위 설정", _ => "Settings"
            };
        }
        bool changed = selection != title.Selected;
        selection = title.Selected;
        int i = Array.FindIndex(options, option => option.Index == selection);
        if (i < 0) throw new InvalidOperationException("Unknown RitsuMetrics meter selection.");
        if (changed || !picker.Text.EndsWith("▾"))
        {
            picker.Select(i);
            picker.Text = options[i].Name + "  ▾";
            float width = picker.GetThemeFont("font").GetStringSize(picker.Text, fontSize: 21).X;
            picker.Size = new(Math.Min(332, width + 38), 33);
        }
        if (Metrics.Read(window) is not { } context || (!changed && ReferenceEquals(previous, context))) return;
        previous = context;
        // Preserve RitsuMetrics' ordering. Keep a row even for players awaiting their first snapshot.
        int rank = 0;
        var pending = rows.ToDictionary(row => row.Id);
        foreach (var score in Metrics.Scores(context, options[i].Metric))
        {
            if (!pending.Remove(score.Id, out var row)) continue;
            row.Update(score);
            row.MoveTo(rank++);
        }
        foreach (var row in pending.Values)
        {
            row.Update(new(row.Id, "0", "", 0));
            row.MoveTo(rank++);
        }
    }

    internal void Draw(ulong now)
    {
        bool solo = rows.Count == 1;
        root.Visible = solo || list.IsVisibleInTree();
        root.Modulate = solo ? Colors.White : list.Modulate;
        root.Position = new(16 + (solo ? 0 : Math.Min(0, list.Position.X)), 85);
        foreach (var row in rows) row.Draw(now, list);
    }

    public void Dispose()
    {
        if (hidden && GodotObject.IsInstanceValid(window))
        {
            if (window.VisibilityLayer == 0) window.VisibilityLayer = layer;
            if (window.MouseBehaviorRecursive == Control.MouseBehaviorRecursiveEnum.Disabled) window.MouseBehaviorRecursive = mouse;
            if (window.FocusBehaviorRecursive == Control.FocusBehaviorRecursiveEnum.Disabled) window.FocusBehaviorRecursive = focus;
        }
        foreach (var row in rows) row.Dispose();
        if (GodotObject.IsInstanceValid(root))
        {
            root.Hide();
            root.QueueFree();
        }
    }
}
