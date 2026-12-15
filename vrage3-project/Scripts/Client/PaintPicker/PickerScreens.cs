// FNS Paint Gun Color Picker (vanilla mod): the standard FNS screens (kit FnsScreen; docs/UI_STANDARDS.md section 3).
// Ports of the plugin's PaletteScreen (now "Palette" plus "Settings") and WheelScreens (slot editor, presets). Screens
// opened from the stock colour wheel use the Top layer so they draw above it; the wheel stays open behind them.
#nullable enable
using System;
using System.Collections.Generic;
using Fns.ModUi;
using Keen.VRage.Library.Mathematics;

namespace Farvane.PaintColorPicker.Mod;

/// <summary>Opens and refreshes the mod's screens.</summary>
internal sealed class PickerScreens
{
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(1);

    private readonly FnsUi _ui;
    private readonly PickerApp _app;
    private PaletteView? _paletteView;
    private DateTime _nextRefresh;

    public PickerScreens(FnsUi ui, PickerApp app)
    {
        _ui = ui;
        _app = app;
    }

    /// <summary>Per frame: the open Palette screen follows the game's palette once a second (the plugin's timer).</summary>
    public void Tick()
    {
        if (_paletteView == null)
            return;

        if (!_paletteView.Screen.IsOpen)
        {
            _paletteView = null;
            return;
        }

        if (DateTime.UtcNow < _nextRefresh)
            return;

        _nextRefresh = DateTime.UtcNow + RefreshEvery;
        Guard("Palette refresh", () => _paletteView.Refresh());
    }

    /// <summary>"Edit slot N": type a hex code for one slot. Enter saves and closes; Esc or Close cancels.</summary>
    public void OpenEditor(int slot, bool top, Action<ColorHSV>? saved)
    {
        FnsScreen.Open(_ui, "Edit slot " + (slot + 1), screen =>
        {
            object current = Swatch(null, 40);
            object currentText = FnsAvalonia.Text(string.Empty);
            object input = FnsAvalonia.Input("#RRGGBB", 7, 150);
            object preview = Swatch(null, 40);
            object hint = FnsAvalonia.Text(string.Empty);
            foreach (object control in new[] { currentText, hint })
                FnsAvalonia.Align(control, null, "Center");

            List<HexColor> palette = _app.Palette.ReadPalette();
            if (slot < palette.Count)
            {
                HexColor color = palette[slot];
                Paint(current, color);
                FnsAvalonia.SetText(currentText, "Slot " + (slot + 1) + " is " + color);
                FnsAvalonia.SetText(input, color.ToString());
            }
            else
            {
                screen.Feedback(_app.Palette.Status, FnsTokens.Caution);
            }

            Action save = () => Run(screen, "Slot editor", () =>
            {
                if (!HexColor.TryParse(FnsAvalonia.TextOf(input), out HexColor color, out string error))
                    return error;

                bool sent = _app.Palette.SetSlot(slot, color, "Slot editor");
                if (sent)
                    saved?.Invoke(PaletteAccess.ToHsv(color));

                screen.Close();
                // The wheel's slice shows the result when opened from the wheel; from the radial nothing else does.
                if (saved == null)
                    _ui.Toast(sent ? "Slot " + (slot + 1) + " set to " + color + "." : "Slot " + (slot + 1) + " already holds " + color + ".");
                return null;
            });

            FnsAvalonia.OnTextChanged(input, () => ShowPreview(input, preview, hint));
            FnsAvalonia.OnEnter(input, save);
            FnsAvalonia.FocusWhenShown(input);
            ShowPreview(input, preview, hint);

            FnsAvalonia.Add(screen.Body, FnsAvalonia.Row(current, currentText));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Row(input, preview, hint));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Row(FnsAvalonia.Button("Save", save, 120)));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Hint("Type #RRGGBB or #RGB. Enter saves; Esc cancels."));
        }, top);
    }

    /// <summary>"Palette": every slot with a hex input, preview and Set; Apply all entered; fill inputs from a preset.</summary>
    public void OpenPalette()
    {
        FnsScreen? opened = FnsScreen.Open(_ui, "Palette", screen =>
        {
            var view = new PaletteView(this, screen);
            _paletteView = view;
            _nextRefresh = DateTime.UtcNow + RefreshEvery;
            view.Build();
        });

        if (opened == null)
            _paletteView = null;
    }

    /// <summary>"Presets": apply, delete, save the current palette under a name. Stays open after Apply.</summary>
    public void OpenPresets(bool top, Action<Dictionary<int, ColorHSV>>? applied)
    {
        FnsScreen.Open(_ui, "Presets", screen =>
        {
            object list = FnsAvalonia.Stack();
            object name = FnsAvalonia.Input("New preset name", PickerSettings.MaxPresetNameLength, 260);
            Action rebuild = null!;
            Action save = () => Run(screen, "Presets", () =>
            {
                string saved = _app.Store.SaveCurrent(FnsAvalonia.TextOf(name));
                FnsAvalonia.SetText(name, string.Empty);
                rebuild();
                return "Saved " + saved + ".";
            });

            rebuild = () =>
            {
                FnsAvalonia.Clear(list);
                if (_app.Store.Error != null)
                    FnsAvalonia.Add(list, FnsAvalonia.Text(_app.Store.Error, FnsTokens.BodySize, FnsTokens.Caution));

                List<PresetView> presets = _app.Store.Presets();
                foreach (PresetView preset in presets)
                {
                    string presetName = preset.Name;
                    object label = PresetLabel(preset);
                    object apply = FnsAvalonia.Button("Apply", () => Run(screen, "Presets", () =>
                    {
                        PresetApplied result = _app.Store.Apply(presetName);
                        applied?.Invoke(result.Shown);
                        return result.Describe(presetName);
                    }), 100);
                    object row = FnsAvalonia.Row(label, Swatches(preset.Colors, 14), apply);
                    if (!preset.IsBuiltIn)
                    {
                        FnsAvalonia.Add(row, FnsAvalonia.Button("Delete", () => Run(screen, "Presets", () =>
                        {
                            _app.Store.Delete(presetName);
                            rebuild();
                            return "Deleted " + presetName + ".";
                        }), 100));
                    }

                    FnsAvalonia.Add(list, row);
                }

                if (presets.Count == 1)
                    FnsAvalonia.Add(list, FnsAvalonia.Hint("No saved presets yet. Name the current palette below and save it."));
            };

            FnsAvalonia.OnEnter(name, save);
            rebuild();
            FnsAvalonia.Add(screen.Body, Scroll(list, 480));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Heading("Save the current palette"));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Row(name, FnsAvalonia.Button("Save current palette", save)));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Hint("Presets are kept for every world. The palette itself belongs to each world."));
        }, top);
    }

    /// <summary>"Settings": hotkey, colour wheel extension, debug logging, where the settings file lives.</summary>
    public void OpenSettings()
    {
        FnsScreen.Open(_ui, "Settings", screen =>
        {
            object hotkey = FnsAvalonia.Input(PickerSettings.DefaultHotkey, 40, 260);
            FnsAvalonia.SetText(hotkey, _app.Store.Settings.Hotkey);
            Action saveHotkey = () => Run(screen, "Settings", () => _app.SetHotkey(FnsAvalonia.TextOf(hotkey)));
            FnsAvalonia.OnEnter(hotkey, saveHotkey);

            object wheelState = FnsAvalonia.Text(string.Empty);
            object debugState = FnsAvalonia.Text(string.Empty);
            FnsAvalonia.Align(wheelState, null, "Center");
            FnsAvalonia.Align(debugState, null, "Center");
            FnsReflect.Set(wheelState, "Width", 360.0);
            FnsReflect.Set(debugState, "Width", 360.0);
            Action show = () =>
            {
                FnsAvalonia.SetText(wheelState, "Colour wheel extension: " + (_app.PluginLoaded ? "off (the Pulsar plugin has it)" : _app.WheelOn ? "on" : "off"));
                FnsAvalonia.SetText(debugState, "Debug logging: " + (PickerLog.DebugEnabled ? "on" : "off"));
            };

            object wheel = FnsAvalonia.Button("Turn on or off", () => Run(screen, "Settings", () =>
            {
                string result = _app.SetWheel(!_app.WheelOn);
                show();
                return result;
            }), 180);
            FnsReflect.Set(wheel, "IsEnabled", !_app.PluginLoaded);
            object debug = FnsAvalonia.Button("Turn on or off", () => Run(screen, "Settings", () =>
            {
                bool on = !PickerLog.DebugEnabled;
                bool saved = _app.Store.SetDebugLogging(on);
                show();
                return saved
                    ? "Debug logging " + (on ? "on. Look for [FNS Paint Color Picker] [debug] lines in the SE2 log." : "off.")
                    : "Debug logging " + (on ? "on" : "off") + " for this session only (settings could not be saved).";
            }), 180);
            show();

            FnsAvalonia.Add(screen.Body, FnsAvalonia.Heading("Hotkey"));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Row(hotkey, FnsAvalonia.Button("Save hotkey", saveHotkey)));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Hint("Opens this tool's menu. Use Ctrl+Alt+<key> or Ctrl+Alt+Shift+<key>; leave it empty to turn the hotkey off."));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Heading("Colour wheel"));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Row(wheelState, wheel));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Hint("Middle-click a colour on the paint gun's wheel to type its hex code; Presets sits in the wheel's centre."));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Heading("Troubleshooting"));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Row(debugState, debug));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Hint("Debug logging writes detailed [debug] lines to the SE2 log. Leave it off for normal play."));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Hint("Settings file: " + (_app.Store.File ?? PickerSettings.DefaultFile()) +
                ". To reuse presets from the Pulsar plugin, close the game and copy its settings.json here."));
            if (_app.Store.Error != null)
                FnsAvalonia.Add(screen.Body, FnsAvalonia.Text(_app.Store.Error, FnsTokens.BodySize, FnsTokens.Caution));

            FnsAvalonia.Add(screen.Body, FnsAvalonia.Hint("Mod v" + PickerApp.Version + " (needs -loadScripts) on SE2 " + PaletteAccess.GameBuild +
                (PaletteAccess.GameBuild == PickerApp.ValidatedBuild ? "." : " (checked on " + PickerApp.ValidatedBuild + ").")));
        });
    }

    /// <summary>Runs a screen action and shows its result (null = the action closed the screen itself).</summary>
    internal static void Run(FnsScreen screen, string what, Func<string?> action)
    {
        try
        {
            string? message = action();
            if (message != null && screen.IsOpen)
                screen.Feedback(message);

            PickerLog.Debug(what + ": " + (message ?? "done, closed"));
        }
        catch (Exception error)
        {
            PickerLog.Failed(what, error);
            if (screen.IsOpen)
                screen.Feedback(PickerLog.Describe(error), FnsTokens.Warning);
        }
    }

    private static void Guard(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception error)
        {
            FnsUi.Session.LogOnce(what + ":" + error.GetType().Name, what + " failed: " + error.GetType().Name + ": " + error.Message);
        }
    }

    /// <summary>Shows what the game will store for the typed value ("Exact" or "Stored as #…"), or the parse error.</summary>
    internal static void ShowPreview(object input, object preview, object hint)
    {
        string text = FnsAvalonia.TextOf(input);
        if (string.IsNullOrWhiteSpace(text))
        {
            FnsReflect.Set(preview, "IsVisible", false);
            FnsAvalonia.SetText(hint, string.Empty);
        }
        else if (HexColor.TryParse(text, out HexColor color, out string error))
        {
            HexColor stored = PaletteAccess.Stored(color);
            Paint(preview, stored);
            FnsReflect.Set(preview, "IsVisible", true);
            FnsReflect.Set(hint, "Foreground", FnsAvalonia.Brush(FnsTokens.TextPrimary));
            FnsAvalonia.SetText(hint, stored == color ? "Exact" : "Stored as " + stored);
        }
        else
        {
            FnsReflect.Set(preview, "IsVisible", false);
            FnsReflect.Set(hint, "Foreground", FnsAvalonia.Brush(FnsTokens.Warning));
            FnsAvalonia.SetText(hint, error);
        }
    }

    /// <summary>A colour swatch with a 1 px outline (empty until painted).</summary>
    internal static object Swatch(HexColor? color, double size)
    {
        object swatch = FnsAvalonia.Control("Controls.Border");
        FnsReflect.Set(swatch, "Width", size);
        FnsReflect.Set(swatch, "Height", size);
        FnsReflect.Set(swatch, "BorderBrush", FnsAvalonia.Brush(FnsTokens.PanelBorder));
        FnsReflect.Set(swatch, "BorderThickness", FnsAvalonia.Thickness(1));
        FnsAvalonia.Align(swatch, null, "Center");
        if (color != null)
            Paint(swatch, color.Value);

        return swatch;
    }

    internal static void Paint(object swatch, HexColor color) => FnsReflect.Set(swatch, "Background", FnsAvalonia.Brush(color.ToString()));

    internal static object Swatches(IReadOnlyList<string> colors, double size)
    {
        object row = FnsAvalonia.Row();
        FnsReflect.Set(row, "Spacing", 2.0);
        FnsAvalonia.Align(row, null, "Center");
        foreach (string hex in colors)
            if (HexColor.TryParse(hex, out HexColor color, out _))
                FnsAvalonia.Add(row, Swatch(color, size));

        return row;
    }

    private static object PresetLabel(PresetView preset)
    {
        object label = FnsAvalonia.Text(preset.IsBuiltIn ? preset.Name + " (built in)" : preset.Name);
        FnsReflect.Set(label, "Width", 260.0);
        FnsReflect.Set(label, "TextWrapping", FnsAvalonia.Enum("Media.TextWrapping", "NoWrap"));
        FnsReflect.Set(label, "TextTrimming", TextTrimming());
        FnsAvalonia.Align(label, null, "Center");
        return label;
    }

    internal static object Scroll(object content, double maxHeight)
    {
        object scroll = FnsAvalonia.Control("Controls.ScrollViewer");
        FnsReflect.Set(scroll, "Content", content);
        FnsReflect.Set(scroll, "MaxHeight", maxHeight);
        return scroll;
    }

    // Avalonia 11: TextTrimming is a class with static instances; older builds had an enum.
    private static object TextTrimming()
    {
        Type type = FnsReflect.Avalonia("Avalonia.Media.TextTrimming");
        return type.IsEnum
            ? Enum.Parse(type, "CharacterEllipsis")
            : type.GetProperty("CharacterEllipsis")?.GetValue(null) ?? throw new MissingMemberException(type.Name, "CharacterEllipsis");
    }

    /// <summary>The Palette screen's live content.</summary>
    private sealed class PaletteView
    {
        private readonly PickerScreens _owner;
        private readonly List<SlotRow> _rows = new List<SlotRow>();
        private readonly object _status = FnsAvalonia.Text(string.Empty);
        private readonly object _slots = FnsAvalonia.Stack();

        public PaletteView(PickerScreens owner, FnsScreen screen)
        {
            _owner = owner;
            Screen = screen;
        }

        public FnsScreen Screen { get; }

        private PickerApp App => _owner._app;

        public void Build()
        {
            FnsAvalonia.Add(Screen.Body, _status);
            FnsAvalonia.Add(Screen.Body, FnsAvalonia.Hint("Type #RRGGBB or #RGB next to a slot. \"Stored as\" shows the colour the game will actually keep. " +
                                                          "The palette belongs to this world; use presets to reuse it elsewhere."));
            FnsAvalonia.Add(Screen.Body, Scroll(_slots, 440));
            FnsAvalonia.Add(Screen.Body, FnsAvalonia.Row(FnsAvalonia.Button("Apply all entered", () => Run(Screen, "Palette", ApplyAll))));

            // As in the plugin: a saved preset fills the inputs for review; SE2 Default is exact HSV, so it applies directly.
            object presets = FnsAvalonia.Stack();
            foreach (PresetView preset in App.Store.Presets())
            {
                string name = preset.Name;
                IReadOnlyList<string> colors = preset.Colors;
                object use = preset.IsBuiltIn
                    ? FnsAvalonia.Button("Apply to all slots", () => Run(Screen, "Palette", () => ApplyPreset(name)), 180)
                    : FnsAvalonia.Button("Load into slots", () => Run(Screen, "Palette", () => Fill(colors)), 180);
                FnsAvalonia.Add(presets, FnsAvalonia.Row(PresetLabel(preset), Swatches(colors, 16), use));
            }

            FnsAvalonia.Add(Screen.Body, FnsAvalonia.Heading("Presets"));
            if (App.Store.Error != null)
                FnsAvalonia.Add(Screen.Body, FnsAvalonia.Text(App.Store.Error, FnsTokens.BodySize, FnsTokens.Caution));

            FnsAvalonia.Add(Screen.Body, Scroll(presets, 180));
            FnsAvalonia.Add(Screen.Body, FnsAvalonia.Hint("Load into slots fills the inputs: review, then Apply all entered. Save and delete presets on the Presets screen."));

            Refresh();
        }

        public void Refresh()
        {
            FnsAvalonia.SetText(_status, "Status: " + App.Palette.Status);
            List<HexColor> palette = App.Palette.ReadPalette();
            if (palette.Count != _rows.Count)
                Rebuild(palette.Count);

            int current = App.Palette.CurrentIndex;
            for (int i = 0; i < palette.Count; i++)
                _rows[i].Show(palette[i], i == current);
        }

        private void Rebuild(int count)
        {
            _rows.Clear();
            FnsAvalonia.Clear(_slots);
            for (int i = 0; i < count; i++)
            {
                int slot = i;
                var row = new SlotRow(slot, color => Run(Screen, "Palette", () => Set(slot, color)));
                _rows.Add(row);
                FnsAvalonia.Add(_slots, row.View);
            }

            if (count == 0)
                FnsAvalonia.Add(_slots, FnsAvalonia.Hint("No palette yet. Wait a moment after the world loads."));
        }

        private string Set(int slot, HexColor color)
        {
            string result = App.Palette.SetSlot(slot, color, "Palette slot " + (slot + 1))
                ? "Sent slot " + (slot + 1) + " = " + color + ". The swatch updates when the game confirms."
                : "Slot " + (slot + 1) + " already holds " + color + ".";
            Refresh();
            return result;
        }

        private string ApplyAll()
        {
            var slots = new List<KeyValuePair<int, ColorHSV>>();
            foreach (SlotRow row in _rows)
            {
                if (!row.TryGetEntered(out HexColor color, out string error))
                {
                    if (error.Length > 0)
                        return "Slot " + (row.Index + 1) + ": " + error + ". Nothing sent.";

                    continue;
                }

                slots.Add(new KeyValuePair<int, ColorHSV>(row.Index, PaletteAccess.ToHsv(color)));
            }

            if (slots.Count == 0)
                return "Enter at least one hex value.";

            SlotWriteResult result = App.Palette.SetSlots(slots, "Palette apply all");
            Refresh();
            if (result.Sent.Count == 0)
                return "Entered colours already match the palette.";

            return "Sent " + result.Sent.Count + " slot(s)." + (result.Unchanged.Count > 0 ? " " + result.Unchanged.Count + " already matched." : string.Empty);
        }

        private string ApplyPreset(string name)
        {
            string result = App.Store.Apply(name).Describe(name);
            Refresh();
            return result;
        }

        private string Fill(IReadOnlyList<string> colors)
        {
            if (_rows.Count == 0)
                throw new InvalidOperationException(App.Palette.Status);

            for (int i = 0; i < _rows.Count; i++)
                _rows[i].Enter(i < colors.Count ? colors[i] : string.Empty);

            return "Preset entered into the slots. Review, then click Apply all entered." + (colors.Count > _rows.Count ? " Extra preset colours were ignored." : string.Empty);
        }
    }

    /// <summary>One palette slot: current swatch and label, hex input, preview, hint, Set.</summary>
    private sealed class SlotRow
    {
        private readonly object _current = Swatch(null, 28);
        private readonly object _label = FnsAvalonia.Text(string.Empty);
        private readonly object _input = FnsAvalonia.Input("#RRGGBB", 7, 130);
        private readonly object _preview = Swatch(null, 28);
        private readonly object _hint = FnsAvalonia.Text(string.Empty);

        public SlotRow(int index, Action<HexColor> set)
        {
            Index = index;
            FnsReflect.Set(_label, "Width", 240.0);
            FnsReflect.Set(_hint, "Width", 200.0);
            FnsAvalonia.Align(_label, null, "Center");
            FnsAvalonia.Align(_hint, null, "Center");
            FnsReflect.Set(_preview, "IsVisible", false);
            Action apply = () =>
            {
                if (HexColor.TryParse(FnsAvalonia.TextOf(_input), out HexColor color, out string error))
                    set(color);
                else
                    FnsAvalonia.SetText(_hint, error);
            };

            FnsAvalonia.OnTextChanged(_input, () => ShowPreview(_input, _preview, _hint));
            FnsAvalonia.OnEnter(_input, apply);
            View = FnsAvalonia.Row(_current, _label, _input, _preview, _hint, FnsAvalonia.Button("Set", apply, 80));
        }

        public int Index { get; }

        public object View { get; }

        public void Show(HexColor color, bool selected)
        {
            Paint(_current, color);
            FnsReflect.Set(_current, "BorderThickness", FnsAvalonia.Thickness(selected ? 3 : 1));
            FnsAvalonia.SetText(_label, (Index + 1) + ". " + color + (selected ? "  (selected)" : string.Empty));
        }

        public void Enter(string hex)
        {
            FnsAvalonia.SetText(_input, hex);
            ShowPreview(_input, _preview, _hint);
        }

        public bool TryGetEntered(out HexColor color, out string error)
        {
            color = default;
            error = string.Empty;
            string text = FnsAvalonia.TextOf(_input);
            if (string.IsNullOrWhiteSpace(text))
                return false;

            return HexColor.TryParse(text, out color, out error);
        }
    }
}
