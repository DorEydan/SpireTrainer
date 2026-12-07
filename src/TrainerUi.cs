using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace SpireTrainer;

/// <summary>
/// Trainer overlay built from stock Godot controls (no custom Node subclasses needed).
/// Every option has a small key button next to it for assigning a hotkey.
/// </summary>
public static class TrainerUi
{
    private static CanvasLayer? _layer;
    private static PanelContainer? _panel;
    private static ScrollContainer? _scroll;
    private static Control? _content;
    private static Label? _status;
    private static Label? _mode;
    private static Label? _toast;
    private static ulong _toastUntil;

    public static bool Visible => _panel?.Visible ?? false;

    public static void Build(Node root)
    {
        _layer = new CanvasLayer { Layer = 120, Name = "SpireTrainerLayer" };

        _panel = new PanelContainer { Name = "SpireTrainerPanel", Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        _panel.Position = new Vector2(20, 20);
        var bg = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.07f, 0.1f, 0.95f),
            BorderColor = new Color(0.85f, 0.65f, 0.25f),
            ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 10, ContentMarginBottom = 10,
        };
        bg.SetBorderWidthAll(2);
        bg.SetCornerRadiusAll(8);
        _panel.AddThemeStyleboxOverride("panel", bg);

        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 4);
        _panel.AddChild(outer);

        var titleRow = new HBoxContainer();
        titleRow.AddThemeConstantOverride("separation", 12);
        titleRow.AddChild(Title("SPIRE TRAINER"));
        var menuKeyLabel = Small("Menu key:");
        menuKeyLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        titleRow.AddChild(menuKeyLabel);
        titleRow.AddChild(Hotkeys.Register(Hotkeys.MenuId, () => { }));
        _mode = Small("");
        _mode.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        titleRow.AddChild(_mode);
        outer.AddChild(titleRow);
        outer.AddChild(Small("Click a key button next to an option, then press a key (Ctrl/Alt/Shift allowed). Esc clears it."));

        _scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
        };
        outer.AddChild(_scroll);

        var cols = new HBoxContainer();
        cols.AddThemeConstantOverride("separation", 24);
        _scroll.AddChild(cols);
        _content = cols;

        var left = Column(cols);
        var mid = Column(cols);
        var right = Column(cols);
        BuildLeftColumn(left);
        BuildMiddleColumn(mid);
        BuildRightColumn(right);

        _status = Small("");
        _status.Modulate = new Color(0.6f, 1f, 0.6f);
        outer.AddChild(_status);

        _layer.AddChild(_panel);

        _toast = new Label
        {
            Visible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _toast.AddThemeFontSizeOverride("font_size", 20);
        _toast.AddThemeColorOverride("font_outline_color", Colors.Black);
        _toast.AddThemeConstantOverride("outline_size", 6);
        _toast.Modulate = new Color(1f, 0.9f, 0.45f);
        _toast.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        _toast.Position = new Vector2(_toast.Position.X, 70);
        _layer.AddChild(_toast);

        root.CallDeferred(Node.MethodName.AddChild, _layer);
    }

    private static VBoxContainer Column(HBoxContainer parent)
    {
        var v = new VBoxContainer { CustomMinimumSize = new Vector2(420, 0) };
        v.AddThemeConstantOverride("separation", 4);
        parent.AddChild(v);
        return v;
    }

    private static void BuildLeftColumn(VBoxContainer v)
    {
        v.AddChild(Header("Combat"));
        v.AddChild(Check("Infinite energy", Settings.InfiniteEnergy, b => Settings.InfiniteEnergy = b));
        v.AddChild(Spin("Extra energy / turn", 0, 20, Settings.ExtraEnergyPerTurn, 1, n => Settings.ExtraEnergyPerTurn = (int)n));
        v.AddChild(Spin("Extra draw / turn", 0, 20, Settings.ExtraDrawPerTurn, 1, n => Settings.ExtraDrawPerTurn = (int)n));
        v.AddChild(Check("Infinite HP", Settings.InfiniteHp, b => Settings.InfiniteHp = b));
        v.AddChild(Check("Infinite block", Settings.InfiniteBlock, b => Settings.InfiniteBlock = b));
        v.AddChild(Btn("Heal to full", Cheats.HealFull));

        v.AddChild(Header("Gold"));
        v.AddChild(Check("Infinite gold", Settings.InfiniteGold, b => Settings.InfiniteGold = b));
        v.AddChild(Btn("+1000 gold", () => Cheats.AddGold(1000)));

        v.AddChild(Header("Card rewards"));
        v.AddChild(Spin("Rare chance % (0=normal)", 0, 100, Settings.RareChance, 10, n => Settings.RareChance = (int)n));
        v.AddChild(Spin("Extra cards / reward", 0, 7, Settings.ExtraRewardCards, 1, n => Settings.ExtraRewardCards = (int)n));
        v.AddChild(Check("Power cards only", Settings.PowerOnly, b => Settings.PowerOnly = b));
        v.AddChild(Small("Works on real rewards in singleplayer AND multiplayer."));
        v.AddChild(Btn("Open card reward now", () => { Hide(); TaskHelper.RunSafely(CardTools.OpenCustomReward()); }));
        v.AddChild(Btn("Remove cards from deck", () => { Hide(); TaskHelper.RunSafely(CardTools.OpenRemoveCards()); }));
        v.AddChild(Btn("Upgrade a card in deck", () => { Hide(); Relics.UpgradeCard(); }));
    }

    private static LineEdit? _relicSearch;
    private static ItemList? _relicList;
    private static List<RelicModel>? _allRelics;
    private static readonly List<RelicModel> _shownRelics = new();

    private static void BuildMiddleColumn(VBoxContainer r)
    {
        r.AddChild(Header("Relics"));
        r.AddChild(Spin("Extra relics per relic", 0, 5, Settings.ExtraRelics, 1, n => Settings.ExtraRelics = (int)n));
        r.AddChild(Btn("Get random relic", Relics.GiveRandom));

        _relicSearch = new LineEdit { PlaceholderText = "Search relic...", ClearButtonEnabled = true };
        _relicSearch.AddThemeFontSizeOverride("font_size", 15);
        _relicSearch.TextChanged += _ => RefreshRelicList();
        r.AddChild(_relicSearch);

        _relicList = new ItemList { CustomMinimumSize = new Vector2(0, 170), SelectMode = ItemList.SelectModeEnum.Single };
        _relicList.AddThemeFontSizeOverride("font_size", 14);
        _relicList.ItemActivated += i => GiveListed((int)i);
        r.AddChild(_relicList);
        var addSel = new Button { Text = "Add selected relic (or double-click)", FocusMode = Control.FocusModeEnum.None };
        addSel.AddThemeFontSizeOverride("font_size", 15);
        addSel.Pressed += () =>
        {
            var sel = _relicList.GetSelectedItems();
            if (sel.Length > 0) GiveListed(sel[0]);
        };
        r.AddChild(addSel);

        r.AddChild(Header("Potions"));
        r.AddChild(Btn("+2 potion slots", Relics.AddPotionSlots));
        r.AddChild(Check("Always get a potion after combat", Settings.AlwaysPotion, b => Settings.AlwaysPotion = b));

        r.AddChild(Header("Map & rooms"));
        r.AddChild(Check("Free map travel (any room)", Settings.FreeMapTravel, b => Settings.FreeMapTravel = b));
        r.AddChild(Btn("Jump to Treasure room", () => Extras.JumpTo("Treasure")));
        r.AddChild(Btn("Jump to Shop", () => Extras.JumpTo("Shop")));
        r.AddChild(Btn("Jump to Rest site", () => Extras.JumpTo("RestSite")));
        r.AddChild(Small("Map travel and room jumps affect the whole party."));
    }

    private static void BuildRightColumn(VBoxContainer x)
    {
        x.AddChild(Header("Combat extras"));
        x.AddChild(Check("Unlimited stars (Regent)", Settings.InfiniteStars, b => Settings.InfiniteStars = b));
        x.AddChild(Spin("Strength / combat", 0, 9999, Settings.StrengthBonus, 100, n => Settings.StrengthBonus = (int)n));
        x.AddChild(Spin("Dexterity / combat", 0, 9999, Settings.DexterityBonus, 10, n => Settings.DexterityBonus = (int)n));
        x.AddChild(Small("Strength 999 = one-hit kills."));
        x.AddChild(Check("Enemies Weak + Vulnerable", Settings.WeakenEnemies, b => Settings.WeakenEnemies = b));
        x.AddChild(Btn("Kill all enemies", Extras.KillAll));

        x.AddChild(Header("Shop & gold"));
        x.AddChild(Check("Upgrade card rewards (SP only)", Settings.UpgradeRewards, b => Settings.UpgradeRewards = b));
        x.AddChild(Check("Free purchases in shop", Settings.FreeShop, b => Settings.FreeShop = b));
        x.AddChild(Spin("Gold multiplier", 1, 10, Settings.GoldMultiplier, 1, n => Settings.GoldMultiplier = (int)n));

        x.AddChild(Header("Game speed (your screen only)"));
        x.AddChild(Spin("Speed", 0.25, 5, Settings.GameSpeed, 0.25, d => { Settings.GameSpeed = d; Extras.ApplyGameSpeed(); }, 0.25));
    }

    private static void GiveListed(int index)
    {
        if (index >= 0 && index < _shownRelics.Count) Relics.Give(_shownRelics[index]);
    }

    private static void RefreshRelicList()
    {
        if (_relicList == null) return;
        try { _allRelics ??= Relics.AllForPicker(); }
        catch { return; } // ModelDb not ready yet
        string q = _relicSearch?.Text?.Trim() ?? "";
        _relicList.Clear();
        _shownRelics.Clear();
        foreach (var relic in _allRelics)
        {
            string name = Relics.Name(relic);
            if (q.Length > 0 && name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
                             && relic.Id.Entry.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
            _shownRelics.Add(relic);
            _relicList.AddItem($"{name}  ({relic.Rarity})");
        }
    }

    public static void Toggle()
    {
        if (_panel == null) return;
        if (_panel.Visible) Hide(); else Show();
    }

    private static void Show()
    {
        if (_panel == null || _scroll == null || _content == null) return;
        RefreshMode();
        if (_relicList != null && _relicList.ItemCount == 0) RefreshRelicList();

        // Fit the panel inside the game window; scroll if the content is bigger.
        var view = _panel.GetViewportRect().Size;
        var want = _content.GetCombinedMinimumSize();
        _scroll.CustomMinimumSize = new Vector2(
            Math.Min(want.X + 16, view.X - 70),
            Math.Min(want.Y + 8, view.Y - 150));
        _panel.Size = Vector2.Zero; // shrink to fit the new minimum
        _panel.Visible = true;
    }

    public static void Hide()
    {
        if (_panel == null || !_panel.Visible) return;
        _panel.Visible = false;
        Settings.Save();
    }

    public static void SetStatus(string text)
    {
        if (_status != null) _status.Text = text;
        Toast(text);
    }

    /// <summary>Short on-screen message, visible even when the menu is closed (used by hotkeys).</summary>
    public static void Toast(string text)
    {
        if (_toast == null || string.IsNullOrEmpty(text)) return;
        _toast.Text = text;
        _toast.Visible = true;
        _toast.ResetSize();
        var view = _toast.GetViewportRect().Size;
        _toast.Position = new Vector2((view.X - _toast.Size.X) / 2f, 70);
        _toastUntil = Time.GetTicksMsec() + 1800;
    }

    public static void TickToast(ulong now)
    {
        if (_toast != null && _toast.Visible && now > _toastUntil) _toast.Visible = false;
    }

    private static void RefreshMode()
    {
        if (_mode == null) return;
        _mode.Text = Net.Me == null ? "Not in a run" : Net.IsMultiplayer ? "Multiplayer (synced)" : "Singleplayer";
    }

    // ---------- widget helpers (each registers a hotkey) ----------

    private static Label Title(string t)
    {
        var l = new Label { Text = t };
        l.AddThemeFontSizeOverride("font_size", 22);
        l.Modulate = new Color(1f, 0.82f, 0.35f);
        return l;
    }

    private static Label Header(string t)
    {
        var l = new Label { Text = "— " + t + " —" };
        l.AddThemeFontSizeOverride("font_size", 17);
        l.Modulate = new Color(0.75f, 0.85f, 1f);
        return l;
    }

    private static Label Small(string t)
    {
        var l = new Label { Text = t };
        l.AddThemeFontSizeOverride("font_size", 13);
        l.Modulate = new Color(0.8f, 0.8f, 0.8f);
        return l;
    }

    private static HBoxContainer Check(string text, bool initial, Action<bool> onChange)
    {
        var row = new HBoxContainer();
        var c = new CheckBox { Text = text, ButtonPressed = initial, FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        c.AddThemeFontSizeOverride("font_size", 16);
        c.Toggled += b => { onChange(b); Settings.Save(); };
        row.AddChild(c);
        row.AddChild(Hotkeys.Register("chk:" + text, () =>
        {
            c.ButtonPressed = !c.ButtonPressed; // emits Toggled -> applies + saves
            Toast($"{text}: {(c.ButtonPressed ? "ON" : "OFF")}");
        }));
        return row;
    }

    private static HBoxContainer Spin(string text, double min, double max, double initial, double hotkeyStep,
        Action<double> onChange, double step = 1)
    {
        var row = new HBoxContainer();
        var l = new Label { Text = text, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        l.AddThemeFontSizeOverride("font_size", 15);
        var s = new SpinBox { MinValue = min, MaxValue = max, Step = step, Value = initial, CustomMinimumSize = new Vector2(84, 0) };
        s.ValueChanged += d => { onChange(d); Settings.Save(); };
        row.AddChild(l);
        row.AddChild(s);
        row.AddChild(Arrow("▲"));
        row.AddChild(Hotkeys.Register("spin+:" + text, () => { s.Value += hotkeyStep; Toast($"{text}: {s.Value}"); }));
        row.AddChild(Arrow("▼"));
        row.AddChild(Hotkeys.Register("spin-:" + text, () => { s.Value -= hotkeyStep; Toast($"{text}: {s.Value}"); }));
        return row;
    }

    private static Label Arrow(string t)
    {
        var l = new Label { Text = t, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        l.AddThemeFontSizeOverride("font_size", 11);
        l.Modulate = new Color(0.7f, 0.7f, 0.7f);
        return l;
    }

    private static HBoxContainer Btn(string text, Action onPress)
    {
        var row = new HBoxContainer();
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        b.AddThemeFontSizeOverride("font_size", 16);
        void Run()
        {
            try { onPress(); }
            catch (Exception e) { SetStatus("Error: " + e.Message); }
        }
        b.Pressed += Run;
        row.AddChild(b);
        row.AddChild(Hotkeys.Register("btn:" + text, () => { Toast(text); Run(); }));
        return row;
    }
}
