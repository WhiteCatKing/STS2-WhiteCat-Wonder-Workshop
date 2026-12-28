using Godot;
using OppressiveCombatUI.Core;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Potions;
using MegaCrit.Sts2.Core.Models.Potions;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using STS2RitsuMetrics.Api;
using STS2RitsuMetrics.Ui;

namespace OppressiveCombatUI.Modules.PartyRanking;

internal sealed class Ranking(NMultiplayerPlayerStateContainer list, Control window, CombatHudLayers layers, Action<Exception> fail) : IDisposable
{
    internal NMultiplayerPlayerStateContainer List => list;
    internal Control Window => window;
    internal bool Valid => Alive(list) && Alive(window) && window.IsVisibleInTree() && Alive(root);
    internal static bool Alive(Node? node) => node != null && GodotObject.IsInstanceValid(node) && node.IsInsideTree() && !node.IsQueuedForDeletion();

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
    private bool hidden, locked, picking;
    private NPotionPopup? potionMenu;
    private SceneTree? tree;
    private void ObservePopup(Node node)
    {
        // Foul Potion resolves on everyone without starting the single-target arrow.
        if (node is NPotionPopup popup && popup.GetParent() is NPotionHolder { Potion.Model: FoulPotion })
            potionMenu = popup;
    }
    private static readonly LocalOption<bool> ShowPowers = new("PartyRanking", "show-powers", true);
    private static readonly LocalOption<bool> Pin = new("PartyRanking", "pin", false);
    private readonly Button toggle = new() { Name = "StatusToggle" };
    private readonly Button pin = new() { Name = "LayerToggle" };
    private SoftFocus? softFocus;
    private PowerTips? tips;
    private ulong previousFrame;
    private readonly List<PlayerRow> visual = [];

    internal bool Matches(IReadOnlyList<Player> players)
    {
        if (rows.Count != players.Count) return false;
        for (int i = 0; i < rows.Count; ++i)
            if (!rows[i].Represents(players[i])) return false;
        return true;
    }

    internal bool CheckRows(Dictionary<NMultiplayerPlayerState, RowHandoff> moved)
    {
        foreach (var row in rows)
        {
            if (!row.Attached(list)) return false;
            row.CheckPlacement(moved);
        }
        return moved.Count == 0;
    }

    // A container can already have enough children while old players are still
    // queued for deletion, or while the rebuilt rows are not bound to players.
    internal static string? Prepare(NMultiplayerPlayerStateContainer list, IReadOnlyList<Player> players,
        Dictionary<NMultiplayerPlayerState, RowHandoff> moved, out NMultiplayerPlayerState?[] seats)
    {
        seats = new NMultiplayerPlayerState?[players.Count];
        if (list.GetParent().GetNodeOrNull("OCU_PartyRanking")?.IsQueuedForDeletion() == true)
            return "waiting for previous UI cleanup";
        if (players.Count == 1) return null;
        foreach (var row in list.GetChildren().OfType<NMultiplayerPlayerState>())
        {
            if (!Alive(row) || !row.IsNodeReady() || row.Player == null) return "waiting for player rows";
            int seat = 0;
            while (seat < players.Count && players[seat].NetId != row.Player.NetId) seat++;
            if (seat == players.Count || seats[seat] != null || !ReferenceEquals(players[seat], row.Player))
                return "waiting for player bindings";
            if (row.GetNodeOrNull("OCU_Meter")?.IsQueuedForDeletion() == true) return "waiting for previous UI cleanup";
            var icon = row.GetNodeOrNull<Control>("%CharacterIcon");
            if (icon == null || !Alive(icon) || !Alive(row.Hitbox)
                || !Alive(row.GetNodeOrNull<Control>("%HealthBar")) || !Alive(row.GetNodeOrNull<Control>("TopInfoContainer"))
                || !Alive(row.GetNodeOrNull<Control>("%SelectionReticle"))) return "waiting for player controls";
            bool available = moved.TryGetValue(row, out var handoff)
                ? handoff.Released(RowPose.Read(row, icon))
                : row.Scale.IsEqualApprox(Vector2.One);
            if (!available) return "player layout in use";
            seats[seat] = row;
        }
        return Array.IndexOf(seats, null) >= 0 ? "waiting for player rows" : null;
    }

    internal void Mount(IReadOnlyList<Player> players, NMultiplayerPlayerState?[] seats,
        Dictionary<NMultiplayerPlayerState, RowHandoff> moved)
    {
        var parent = list.GetParent();
        if (parent.HasNode("OCU_PartyRanking") || layer == 0 || mouse == Control.MouseBehaviorRecursiveEnum.Disabled)
            throw new InvalidOperationException("Player list or dashboard already managed by another UI.");
        parent.AddChild(root);
        tips = new(root);
        // The transparent bottom of TopBar/BgImage extends over the title's click target.
        var top = parent.GetNodeOrNull<Control>("TopBar");
        parent.MoveChild(root, Math.Max(list.GetIndex(), top?.GetIndex() ?? 0) + 1);
        var font = Metrics.Selector(window).GetThemeFont("font");
        ButtonStyle(picker, font, 21, Colors.White);
        ButtonStyle(settings, font, 18, new Color("bcd0d3"));
        softFocus = new SoftFocus(root);
        AddToggle(toggle, font, ShowPowers);
        AddToggle(pin, font, Pin);
        Decorate(picker, true);
        Decorate(settings, false);
        picker.ItemSelected += Choose;
        settings.Pressed += Settings;
        root.AddChild(picker);
        root.AddChild(settings);
        foreach (var player in players)
        {
            var state = seats[rows.Count];
            RowPose? original = state != null && moved.TryGetValue(state, out var handoff) ? handoff.Original : null;
            rows.Add(new PlayerRow(player, state, root, font, rows.Count, fail, original));
        }
        visual.AddRange(rows);
        if (rows.Count > 1)
        {
            tree = root.GetTree();
            tree.NodeAdded += ObservePopup;
            if (top != null)
                foreach (var popup in top.FindChildren("*", "Control", true, false).OfType<NPotionPopup>()) ObservePopup(popup);
        }
        settings.Size = new(118, 30);
        // Visible is RitsuMetrics' refresh/auto-hide switch. Keep it entirely under its control.
        hidden = true;
        window.VisibilityLayer = 0;
        window.MouseBehaviorRecursive = Control.MouseBehaviorRecursiveEnum.Disabled;
        window.FocusBehaviorRecursive = Control.FocusBehaviorRecursiveEnum.Disabled;
    }

    private void AddToggle(Button toggle, Font font, LocalOption<bool> option)
    {
        ButtonStyle(toggle, font, 16, new Color("d4e4e7"));
        toggle.Alignment = HorizontalAlignment.Right;
        foreach (var style in new[] { "normal", "hover", "pressed", "focus", "hover_pressed" })
            toggle.AddThemeStyleboxOverride(style, new StyleBoxEmpty { ContentMarginRight = 28 });
        toggle.Draw += () =>
        {
            var pos = new Vector2(toggle.Size.X - 21, 8);
            toggle.DrawRect(new Rect2(pos, new(17, 17)), new Color("071520cc"));
            toggle.DrawRect(new Rect2(pos, new(17, 17)), new Color("cde1e8"), false, 1.5f, true);
            if (toggle.ButtonPressed)
                toggle.DrawPolyline([pos + new Vector2(3, 8), pos + new Vector2(7, 12), pos + new Vector2(14, 4)], new Color("91e6ed"), 2.4f, true);
        };
        toggle.ToggleMode = true;
        toggle.SetPressedNoSignal(option.Value);
        toggle.Toggled += value => option.Value = value;
        toggle.Size = new(130, 33);
        root.AddChild(toggle);
    }

    private static void Decorate(Button button, bool header)
    {
        var ink = new Color(header ? "e0eeee" : "bdd8df");
        button.Draw += () =>
        {
            var p = new Vector2(12, button.Size.Y / 2);
            if (header)
            {
                RowArt.Bars(button, p - new Vector2(8, 0), ink);
                float x = button.Size.X - 11;
                button.DrawPolyline([new(x - 5, 14), new(x, 19), new(x + 5, 14)], ink, 2, true);
            }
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
            toggle.Text = LocManager.Instance.Language switch
            {
                "zhs" => "状态栏显示",
                "zht" => "狀態欄顯示",
                "jpn" => "状態表示",
                "kor" => "상태 표시",
                _ => "Status effects"
            };
            pin.Text = LocManager.Instance.Language switch
            {
                "zhs" => "图层提高", "zht" => "圖層提高", "jpn" => "前面に固定", "kor" => "앞에 고정", _ => "Pin on top"
            };
            settings.Text = LocManager.Instance.Language switch
            {
                "zhs" => "排名设置",
                "zht" => "排名設定",
                "jpn" => "順位設定",
                "kor" => "순위 설정",
                _ => "Settings"
            };
        }
        bool changed = selection != title.Selected;
        selection = title.Selected;
        int i = Array.FindIndex(options, option => option.Index == selection);
        if (i < 0) throw new InvalidOperationException("Unknown RitsuMetrics meter selection.");
        if (changed || picker.Text != options[i].Name)
        {
            picker.Select(i);
            picker.Text = options[i].Name;
            float width = picker.GetThemeFont("font").GetStringSize(picker.Text, fontSize: 21).X;
            picker.ClipText = true;
            picker.Size = new(Math.Min(222, width + 56), 33);
            toggle.Position = new(228, 0);
        }
        foreach (var row in rows) row.Refresh();
        if (Metrics.Read(window) is not { } context || (!changed && ReferenceEquals(previous, context))) return;
        previous = context;
        // Preserve RitsuMetrics' ordering. Keep a row even for players awaiting their first snapshot.
        int rank = 0;
        var pending = rows.ToDictionary(row => row.Id);
        foreach (var score in Metrics.Scores(context, options[i].Metric))
        {
            if (!pending.Remove(score.Id, out var row)) continue;
            row.Update(score);
            row.Desired = rank++;
        }
        foreach (var row in pending.Values)
        {
            row.Update(new(row.Id, "0", "", 0));
            row.Desired = rank++;
        }
    }

    internal void Draw(ulong now)
    {
        bool solo = rows.Count == 1;
        root.Visible = solo || list.IsVisibleInTree();
        root.Modulate = solo ? Colors.White : list.Modulate;
        root.Position = new(16 + (solo ? 0 : Math.Min(0, list.Position.X)), 85);
        float dt = previousFrame == 0 ? 0 : Math.Min(.1f, (now - previousFrame) * .001f);
        previousFrame = now;
        var manager = NTargetManager.Instance;
        bool targeting = !solo && manager is { IsInSelection: true };
        // Ask vanilla about the actual target, including mixed-target potions and modded filters.
        if (!targeting) picking = false;
        else if (!picking) picking = rows.Any(row => row.CanTarget(manager!));
        bool freeze = picking || (GodotObject.IsInstanceValid(potionMenu) && !potionMenu!.IsMarkedForRemoval
            && potionMenu.IsVisibleInTree());
        foreach (var row in rows) row.Layout(dt, toggle.ButtonPressed, freeze, freeze && !locked);
        locked = freeze;
        visual.Sort((a, b) => a.Slot.CompareTo(b.Slot));
        float y = 0;
        foreach (var row in visual)
        {
            row.Draw(now, dt, y, list);
            y += 97 + row.Extra;
        }
        settings.Position = new(0, 39 + y);
        pin.Position = new(228, settings.Position.Y - 1);
        layers.RankingBounds = root.IsVisibleInTree() ? PanelBounds() : default;
        bool behind = layers.UpperBandOccupied && !pin.ButtonPressed && !PointerInside();
        root.ZIndex = behind ? CombatHudLayers.Recessed : 0;
        softFocus!.Set(behind);
        foreach (var row in rows) row.SetDepth(behind);
        Inspect();
    }

    private void Inspect()
    {
        if (tips == null) return;
        if (PowerTips.CanInspect(root, out var point, out var hit) && layers.RankingBounds.HasPoint(point))
        {
            foreach (var row in visual)
            {
                if (hit != null && !row.Owns(hit) && !PowerTips.Background(hit)) continue;
                if (row.Inspect(point) is not { } target) continue;
                tips.Show(target);
                return;
            }
        }
        tips.Clear();
    }

    private Rect2 PanelBounds()
    {
        var bounds = root.GetGlobalTransformWithCanvas() * new Rect2(0, 0, 358, pin.Position.Y + pin.Size.Y);
        foreach (var row in rows) bounds = bounds.Merge(row.Bounds);
        return bounds;
    }

    private bool PointerInside()
    {
        // Use actual transformed bounds, including gaps and the visible part of each
        // drawer. No extra Control consuming mouse input over the combat scene.
        var hit = root.GetViewport().GuiGetHoveredControl();
        if (hit != null && root.IsAncestorOf(hit)) return true;
        foreach (var row in rows)
            if (hit != null && row.Owns(hit)) return true;
        return layers.RankingBounds.HasPoint(root.GetViewport().GetMousePosition());
    }

    public void Dispose()
    {
        layers.RankingBounds = default;
        tips?.Clear();
        softFocus?.Set(false);
        if (GodotObject.IsInstanceValid(tree)) tree!.NodeAdded -= ObservePopup;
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
