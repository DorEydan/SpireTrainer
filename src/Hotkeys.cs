using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Logging;

namespace SpireTrainer;

/// <summary>
/// User-configurable hotkeys. Every menu item registers an action id; a binding is a key plus exact
/// Ctrl/Alt/Shift state. Bindings are saved to mod_configs/SpireTrainer.keys.cfg.
/// </summary>
public static class Hotkeys
{
    public readonly record struct Binding(Key Key, bool Ctrl, bool Alt, bool Shift)
    {
        public override string ToString()
        {
            var parts = new List<string>();
            if (Ctrl) parts.Add("Ctrl");
            if (Alt) parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            parts.Add(OS.GetKeycodeString(Key));
            return string.Join("+", parts);
        }
    }

    public const string MenuId = "__menu__";
    private static readonly Binding DefaultMenu = new(Key.F1, false, false, false);

    private static readonly Dictionary<string, Binding> _binds = new();
    private static readonly Dictionary<string, Action> _actions = new();
    private static readonly Dictionary<string, Button> _buttons = new();
    private static readonly HashSet<string> _down = new();
    private static HashSet<Key> _prevPressed = new();
    private static string? _capturing;
    private static Key[]? _allKeys;

    private static string FilePath => Path.Combine(OS.GetUserDataDir(), "mod_configs", "SpireTrainer.keys.cfg");

    public static bool IsCapturing => _capturing != null;

    // ---------------- registration / UI ----------------

    /// <summary>Registers an action and returns the small button used to (re)bind it.</summary>
    public static Button Register(string id, Action action)
    {
        _actions[id] = action;
        var b = new Button { FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(70, 0) };
        b.AddThemeFontSizeOverride("font_size", 12);
        b.TooltipText = "Click, then press a key (Esc = clear)";
        b.Pressed += () => StartCapture(id);
        _buttons[id] = b;
        RefreshButton(id);
        return b;
    }

    private static void RefreshButton(string id)
    {
        if (!_buttons.TryGetValue(id, out var b)) return;
        if (_capturing == id) { b.Text = "press key…"; b.Modulate = new Color(1f, 0.85f, 0.3f); return; }
        b.Modulate = Colors.White;
        b.Text = _binds.TryGetValue(id, out var k) ? k.ToString() : "＋ key";
    }

    private static void StartCapture(string id)
    {
        string? prev = _capturing;
        _capturing = id;
        _prevPressed = PressedKeys();
        if (prev != null) RefreshButton(prev);
        RefreshButton(id);
    }

    // ---------------- persistence ----------------

    public static void Load()
    {
        _binds.Clear();
        try
        {
            if (File.Exists(FilePath))
            {
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    var p = line.Split('\t');
                    if (p.Length != 5 || !long.TryParse(p[1], out var key)) continue;
                    _binds[p[0]] = new Binding((Key)key, p[2] == "1", p[3] == "1", p[4] == "1");
                }
            }
        }
        catch (Exception e)
        {
            Log.Warn($"[SpireTrainer] Failed to load hotkeys: {e.Message}");
        }
        if (!_binds.ContainsKey(MenuId)) _binds[MenuId] = DefaultMenu;
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath, _binds.Select(kv =>
                $"{kv.Key}\t{(long)kv.Value.Key}\t{(kv.Value.Ctrl ? 1 : 0)}\t{(kv.Value.Alt ? 1 : 0)}\t{(kv.Value.Shift ? 1 : 0)}"));
        }
        catch (Exception e)
        {
            Log.Warn($"[SpireTrainer] Failed to save hotkeys: {e.Message}");
        }
    }

    // ---------------- per-frame ----------------

    private static bool IsModifier(Key k) =>
        k is Key.Shift or Key.Ctrl or Key.Alt or Key.Meta or Key.None or Key.Unknown or Key.Capslock;

    private static HashSet<Key> PressedKeys()
    {
        _allKeys ??= Enum.GetValues<Key>().Where(k => !IsModifier(k)).Distinct().ToArray();
        var set = new HashSet<Key>();
        foreach (var k in _allKeys)
            if (Input.IsKeyPressed(k)) set.Add(k);
        return set;
    }

    public static void Tick(Viewport? root)
    {
        if (!DisplayServer.WindowIsFocused()) { _down.Clear(); return; }

        bool ctrl = Input.IsKeyPressed(Key.Ctrl);
        bool alt = Input.IsKeyPressed(Key.Alt);
        bool shift = Input.IsKeyPressed(Key.Shift);

        if (_capturing != null)
        {
            var now = PressedKeys();
            Key? fresh = now.FirstOrDefault(k => !_prevPressed.Contains(k));
            _prevPressed = now;
            if (fresh is { } k && k != Key.None)
            {
                string id = _capturing;
                _capturing = null;
                if (k == Key.Escape)
                {
                    if (id == MenuId) _binds[id] = DefaultMenu; else _binds.Remove(id);
                }
                else
                {
                    var bind = new Binding(k, ctrl, alt, shift);
                    // One key combo -> one action.
                    foreach (var other in _binds.Where(kv => kv.Value == bind && kv.Key != id).Select(kv => kv.Key).ToList())
                    {
                        _binds.Remove(other);
                        RefreshButton(other);
                    }
                    _binds[id] = bind;
                    _down.Add(id); // don't fire on the press that set it
                }
                Save();
                RefreshButton(id);
            }
            return;
        }

        // Don't fire hotkeys while typing in a text field (relic search, spin boxes).
        bool typing = root?.GuiGetFocusOwner() is LineEdit;

        foreach (var (id, b) in _binds)
        {
            bool down = Input.IsKeyPressed(b.Key) && b.Ctrl == ctrl && b.Alt == alt && b.Shift == shift;
            if (!down) { _down.Remove(id); continue; }
            if (!_down.Add(id)) continue; // still held
            if (typing && id != MenuId) continue;

            try
            {
                if (id == MenuId) TrainerUi.Toggle();
                else if (_actions.TryGetValue(id, out var act)) act();
            }
            catch (Exception e)
            {
                Log.Error($"[SpireTrainer] hotkey {id}: {e}");
            }
        }
    }
}
