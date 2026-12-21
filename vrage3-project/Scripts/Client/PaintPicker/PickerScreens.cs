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
    private FnsWindowForm? _form;
    private DateTime _nextRefresh;

    public PickerScreens(FnsUi ui, PickerApp app)
    {
        _ui = ui;
        _app = app;
    }

    /// <summary>Per frame: key capture; the open Palette screen follows the game's palette once a second.</summary>
    public void Tick()
    {
        _form?.Tick();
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
            FnsWindowForm form = Form(screen, "Slot editor");
            object before = Swatch(null, 40);
            object beforeText = FnsWindowForm.Text(string.Empty, 260);
            object input = FnsWindowForm.Input("#RRGGBB", 7, 150);
            object preview = Swatch(null, 40);
            object hint = FnsWindowForm.Text(string.Empty, 260);

            List<HexColor> palette = _app.Palette.ReadPalette();
            if (slot < palette.Count)
            {
                HexColor color = palette[slot];
                Paint(before, color);
                FnsAvalonia.SetText(beforeText, "Now " + color);
                FnsAvalonia.SetText(input, color.ToString());
            }
            else
            {
                screen.Feedback(_app.Palette.Status, FnsTokens.Caution);
            }

            Func<string?> save = () =>
            {
                if (!HexColor.TryParse(FnsAvalonia.TextOf(input), out HexColor color, out string error))
                    throw new InvalidOperationException(error);

                bool sent = _app.Palette.SetSlot(slot, color, "Slot editor");
                if (sent)
                    saved?.Invoke(PaletteAccess.ToHsv(color));

                screen.Close();
                // The wheel's slice shows the result when opened from the wheel; from the menu nothing else does.
                if (saved == null)
                    _ui.Toast("Slot " + (slot + 1) + (sent ? " is now " : " is already ") + color + ".");
                return null;
            };

            object button = form.Button("Save", save, 120);
            void Changed()
            {
                ShowPreview(input, preview, hint);
                FnsAvalonia.SetEnabled(button, HexColor.TryParse(FnsAvalonia.TextOf(input), out _, out _));
            }

            FnsAvalonia.OnTextChanged(input, Changed);
            FnsAvalonia.OnEnter(input, () => form.Run(save));
            FnsAvalonia.FocusWhenShown(input);
            Changed();

            FnsAvalonia.Add(screen.Body, FnsAvalonia.Row(before, beforeText));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Row(preview, input, hint));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Row(button));
            FnsAvalonia.Add(screen.Body, FnsWindowForm.Note("A hex code such as #E96512 or #F80. Enter saves, Esc cancels.", 480));
        }, top);
    }

    /// <summary>"Palette": every slot with a hex input, preview and Set; Apply all; presets to load or apply.</summary>
    public void OpenPalette()
    {
        FnsScreen? opened = FnsScreen.Open(_ui, "Palette", screen =>
        {
            var view = new PaletteView(this, screen, Form(screen, "Palette"));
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
            FnsWindowForm form = Form(screen, "Presets");
            object list = FnsAvalonia.Stack();
            object name = FnsWindowForm.Input("New name", PickerSettings.MaxPresetNameLength, 260);
            string Typed() => PickerSettings.NormalizeName(FnsAvalonia.TextOf(name));
            Func<string?> save = () =>
            {
                string preset = Typed();
                if (preset.Length == 0)
                    throw new InvalidOperationException("Type a name first");

                if (_app.Store.Settings.Presets.ContainsKey(preset) && !form.Confirmed("save " + preset))
                    return "\"" + preset + "\" already exists. Press Save again to replace it.";

                string saved = _app.Store.SaveCurrent(preset);
                FnsAvalonia.SetText(name, string.Empty);
                return "Saved \"" + saved + "\".";
            };
            object saveButton = form.Button("Save current palette", save);
            void NameChanged() => FnsAvalonia.SetEnabled(saveButton, Typed().Length > 0 && _app.Store.Error == null);

            form.OnUpdate(() =>
            {
                FnsAvalonia.Clear(list);
                if (_app.Store.Error != null)
                    FnsAvalonia.Add(list, FnsWindowForm.Text(_app.Store.Error, 640, FnsTokens.Caution));

                List<PresetView> presets = _app.Store.Presets();
                foreach (PresetView preset in presets)
                {
                    string presetName = preset.Name;
                    object apply = form.Button("Apply", () =>
                    {
                        PresetApplied result = _app.Store.Apply(presetName);
                        applied?.Invoke(result.Shown);
                        return result.Describe(presetName);
                    }, 100);
                    object row = FnsAvalonia.Row(PresetLabel(preset), Swatches(preset.Colors, 14), apply);
                    if (!preset.IsBuiltIn)
                    {
                        FnsAvalonia.Add(row, form.Button("Delete", () =>
                        {
                            if (!form.Confirmed("delete " + presetName))
                                return "Press Delete again to delete \"" + presetName + "\".";

                            _app.Store.Delete(presetName);
                            return "Deleted \"" + presetName + "\".";
                        }, 100));
                    }

                    FnsAvalonia.Add(list, row);
                }

                NameChanged();
            });

            FnsAvalonia.OnTextChanged(name, NameChanged);
            FnsAvalonia.OnEnter(name, () => form.Run(save));
            FnsAvalonia.Add(screen.Body, FnsWindowForm.Scroll(list, 480));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Heading("Save the current palette"));
            FnsAvalonia.Add(screen.Body, FnsAvalonia.Row(name, saveButton));
            FnsAvalonia.Add(screen.Body, FnsWindowForm.Note("Type a name first. Presets work in every world; the palette itself belongs to this world.", 640));
            form.Update();
        }, top);
    }

    /// <summary>"Settings": hotkey, colour wheel buttons, debug logging, where the settings file lives.</summary>
    public void OpenSettings()
    {
        FnsScreen.Open(_ui, "Settings", screen =>
        {
            FnsWindowForm form = Form(screen, "Settings");
            const double width = 760;
            FnsAvalonia.Add(screen.Body, form.KeyRow("Menu hotkey", () => _app.Store.Settings.Hotkey, _app.SetHotkey, PickerSettings.DefaultHotkey));

            FnsAvalonia.Add(screen.Body, FnsAvalonia.Heading("Paint gun colour wheel"));
            object wheel = FnsWindowForm.CheckBox("Edit colours on the wheel", _app.WheelOn, on => form.Run(() => _app.SetWheel(on)));
            FnsAvalonia.SetEnabled(wheel, !_app.PluginLoaded);
            FnsAvalonia.Add(screen.Body, wheel);
            FnsAvalonia.Add(screen.Body, FnsWindowForm.Note(_app.PluginLoaded
                ? "The Pulsar plugin is loaded and does this already."
                : "Middle-click a colour on the wheel to type its code. A Presets button sits in the middle of the wheel.", width));

            FnsAvalonia.Add(screen.Body, FnsAvalonia.Heading("Troubleshooting"));
            FnsAvalonia.Add(screen.Body, FnsWindowForm.CheckBox("Write detailed steps to the game log", PickerLog.DebugEnabled, on => form.Run(() =>
                _app.Store.SetDebugLogging(on)
                    ? on ? "Detailed logging is on." : "Detailed logging is off."
                    : "Detailed logging is " + (on ? "on" : "off") + " until you quit the game (the settings could not be saved).")));
            FnsAvalonia.Add(screen.Body, FnsWindowForm.Note("Settings file: " + (_app.Store.File ?? PickerSettings.DefaultFile()) +
                Environment.NewLine + "To bring presets over from the Pulsar plugin, close the game and copy its settings.json there.", width));
            if (_app.Store.Error != null)
                FnsAvalonia.Add(screen.Body, FnsWindowForm.Text(_app.Store.Error, width, FnsTokens.Caution));

            FnsAvalonia.Add(screen.Body, FnsWindowForm.Note("Mod v" + PickerApp.Version + " on SE2 " + PaletteAccess.GameBuild +
                (PaletteAccess.GameBuild == PickerApp.ValidatedBuild ? string.Empty : " (checked on " + PickerApp.ValidatedBuild + ")"), width));
            form.Update();
        });
    }

    private FnsWindowForm Form(FnsScreen screen, string what) => _form = new FnsWindowForm(_ui, screen, error =>
    {
        PickerLog.Failed(what, error);
        return PickerLog.Describe(error);
    });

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

    /// <summary>Shows what the game will store for the typed code (only when that differs), or what is wrong with it.</summary>
    private static void ShowPreview(object input, object preview, object hint)
    {
        string text = FnsAvalonia.TextOf(input);
        if (string.IsNullOrWhiteSpace(text))
        {
            FnsReflect.Set(preview, "Background", null);
            FnsAvalonia.SetText(hint, string.Empty);
        }
        else if (HexColor.TryParse(text, out HexColor color, out string error))
        {
            HexColor stored = PaletteAccess.Stored(color);
            Paint(preview, stored);
            FnsReflect.Set(hint, "Foreground", FnsAvalonia.Brush(FnsTokens.TextSecondary));
            FnsAvalonia.SetText(hint, stored == color ? string.Empty : "Stored as " + stored);
        }
        else
        {
            FnsReflect.Set(preview, "Background", null);
            FnsReflect.Set(hint, "Foreground", FnsAvalonia.Brush(FnsTokens.Warning));
            FnsAvalonia.SetText(hint, error);
        }
    }

    /// <summary>A colour swatch with a 1 px outline (empty until painted).</summary>
    private static object Swatch(HexColor? color, double size)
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

    private static void Paint(object swatch, HexColor color) => FnsReflect.Set(swatch, "Background", FnsAvalonia.Brush(color.ToString()));

    private static object Swatches(IReadOnlyList<string> colors, double size)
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
        object label = FnsWindowForm.Text(preset.IsBuiltIn ? preset.Name + " (built in)" : preset.Name, 260);
        FnsReflect.Set(label, "TextWrapping", FnsAvalonia.Enum("Media.TextWrapping", "NoWrap"));
        FnsReflect.Set(label, "TextTrimming", TextTrimming());
        return label;
    }

    // Avalonia 11: TextTrimming is a class with static instances; older builds had an enum.
    private static object TextTrimming()
    {
        Type type = FnsReflect.Avalonia("Avalonia.Media.TextTrimming");
        return type.IsEnum
            ? Enum.Parse(type, "CharacterEllipsis")
            : type.GetProperty("CharacterEllipsis")?.GetValue(null) ?? throw new MissingMemberException(type.Name, "CharacterEllipsis");
    }

    /// <summary>The Palette screen's live content: the slots in two columns, so all of them show at once.</summary>
    private sealed class PaletteView
    {
        private readonly PickerScreens _owner;
        private readonly FnsWindowForm _form;
        private readonly List<SlotRow> _rows = new List<SlotRow>();
        private readonly object _status = FnsWindowForm.Text(string.Empty, 900, FnsTokens.Caution);
        private readonly object _slots = FnsAvalonia.Row();
        private object? _applyAll;

        public PaletteView(PickerScreens owner, FnsScreen screen, FnsWindowForm form)
        {
            _owner = owner;
            _form = form;
            Screen = screen;
        }

        public FnsScreen Screen { get; }

        private PickerApp App => _owner._app;

        public void Build()
        {
            FnsReflect.Set(_slots, "Spacing", 40.0);
            _applyAll = _form.Button("Apply all typed codes", ApplyAll);
            FnsAvalonia.Add(Screen.Body, _status);
            FnsAvalonia.Add(Screen.Body, FnsWindowForm.Note("Type a hex code such as #E96512 next to a slot, then Set it. The small square shows the colour you will get.", 1000));
            FnsAvalonia.Add(Screen.Body, FnsWindowForm.Scroll(_slots, 460));
            FnsAvalonia.Add(Screen.Body, FnsAvalonia.Row(_applyAll));

            // As in the plugin: a saved preset fills the inputs for review; SE2 Default is exact, so it applies directly.
            object presets = FnsAvalonia.Stack();
            foreach (PresetView preset in App.Store.Presets())
            {
                string name = preset.Name;
                IReadOnlyList<string> colors = preset.Colors;
                object row = FnsAvalonia.Row(PresetLabel(preset), Swatches(colors, 16), _form.Button("Apply to all slots", () => ApplyPreset(name), 180));
                if (!preset.IsBuiltIn)
                    FnsAvalonia.Add(row, _form.Button("Load into slots", () => Fill(colors), 160));

                FnsAvalonia.Add(presets, row);
            }

            FnsAvalonia.Add(Screen.Body, FnsAvalonia.Heading("Presets"));
            if (App.Store.Error != null)
                FnsAvalonia.Add(Screen.Body, FnsWindowForm.Text(App.Store.Error, 1000, FnsTokens.Caution));

            FnsAvalonia.Add(Screen.Body, FnsWindowForm.Scroll(presets, 150));
            if (App.Store.Settings.Presets.Count > 0)
                FnsAvalonia.Add(Screen.Body, FnsWindowForm.Note("Load into slots only fills in the codes, so you can change some before you apply them.", 1000));

            _form.OnUpdate(Refresh);
            Refresh();
        }

        public void Refresh()
        {
            string status = App.Palette.Status;
            FnsWindowForm.SetNote(_status, status.StartsWith("Ready", StringComparison.Ordinal) ? string.Empty : status);
            List<HexColor> palette = App.Palette.ReadPalette();
            if (palette.Count != _rows.Count)
                Rebuild(palette.Count);

            int current = App.Palette.CurrentIndex;
            for (int i = 0; i < palette.Count; i++)
                _rows[i].Show(palette[i], i == current);

            UpdateApplyAll();
        }

        private void Rebuild(int count)
        {
            _rows.Clear();
            FnsAvalonia.Clear(_slots);
            object? column = null;
            for (int i = 0; i < count; i++)
            {
                if (i == 0 || i == (count + 1) / 2)
                {
                    column = FnsAvalonia.Stack();
                    FnsAvalonia.Add(_slots, column);
                }

                int slot = i;
                var row = new SlotRow(slot, () => _form.Run(() => Set(slot)), UpdateApplyAll);
                _rows.Add(row);
                FnsAvalonia.Add(column!, row.View);
            }
        }

        /// <summary>Ready when at least one code is typed and none is wrong.</summary>
        private void UpdateApplyAll()
        {
            int typed = 0;
            bool wrong = false;
            foreach (SlotRow row in _rows)
            {
                if (row.TryGetEntered(out _, out string error))
                    typed++;
                else
                    wrong |= error.Length > 0;
            }

            if (_applyAll != null)
                FnsAvalonia.SetEnabled(_applyAll, typed > 0 && !wrong);
        }

        private string Set(int slot)
        {
            if (!_rows[slot].TryGetEntered(out HexColor color, out string error))
                throw new InvalidOperationException(error.Length > 0 ? error : "Type a code first");

            bool sent = App.Palette.SetSlot(slot, color, "Palette slot " + (slot + 1));
            _rows[slot].Enter(string.Empty);
            return "Slot " + (slot + 1) + (sent ? " is now " : " is already ") + color + ".";
        }

        private string ApplyAll()
        {
            var slots = new List<KeyValuePair<int, HexColor>>();
            foreach (SlotRow row in _rows)
            {
                if (row.TryGetEntered(out HexColor color, out string error))
                    slots.Add(new KeyValuePair<int, HexColor>(row.Index, color));
                else if (error.Length > 0)
                    throw new InvalidOperationException("Slot " + (row.Index + 1) + ": " + error + ". Nothing was changed");
            }

            if (slots.Count == 0)
                throw new InvalidOperationException("Type a code first");

            SlotWriteResult result = App.Palette.SetHex(slots, "Palette apply all");
            ClearInputs();
            return PresetApplied.Changed(result.Sent.Count, result.Unchanged.Count);
        }

        private string ApplyPreset(string name)
        {
            string result = App.Store.Apply(name).Describe(name);
            // Typed codes belong to the palette from before; applying them now would undo the preset.
            ClearInputs();
            return result;
        }

        private string Fill(IReadOnlyList<string> colors)
        {
            if (_rows.Count == 0)
                throw new InvalidOperationException(App.Palette.Status);

            for (int i = 0; i < _rows.Count; i++)
                _rows[i].Enter(i < colors.Count ? colors[i] : string.Empty);

            return "The codes are filled in. Change what you like, then press Apply all typed codes." +
                   (colors.Count > _rows.Count ? " The preset has more colours than this palette has slots." : string.Empty);
        }

        private void ClearInputs()
        {
            foreach (SlotRow row in _rows)
                row.Enter(string.Empty);
        }
    }

    /// <summary>One palette slot: current swatch and code, hex input, Set, preview and hint.</summary>
    private sealed class SlotRow
    {
        private readonly object _current = Swatch(null, 28);
        private readonly object _label = FnsWindowForm.Text(string.Empty, 210);
        private readonly object _input = FnsWindowForm.Input("#RRGGBB", 7, 120);
        private readonly object _preview = Swatch(null, 28);
        private readonly object _hint = FnsWindowForm.Text(string.Empty, 170);
        private readonly object _set;

        public SlotRow(int index, Action set, Action changed)
        {
            Index = index;
            _set = FnsAvalonia.Button("Set", set, 70);
            void Changed()
            {
                ShowPreview(_input, _preview, _hint);
                FnsAvalonia.SetEnabled(_set, TryGetEntered(out _, out _));
                changed();
            }

            FnsAvalonia.OnTextChanged(_input, Changed);
            FnsAvalonia.OnEnter(_input, set);
            FnsAvalonia.SetEnabled(_set, false);
            View = FnsAvalonia.Row(_current, _label, _input, _preview, _set, _hint);
        }

        public int Index { get; }

        public object View { get; }

        public void Show(HexColor color, bool selected)
        {
            Paint(_current, color);
            FnsReflect.Set(_current, "BorderThickness", FnsAvalonia.Thickness(selected ? 3 : 1));
            FnsAvalonia.SetText(_label, (Index + 1) + ". " + color + (selected ? " (in use)" : string.Empty));
        }

        public void Enter(string hex) => FnsAvalonia.SetText(_input, hex);

        public bool TryGetEntered(out HexColor color, out string error)
        {
            color = default;
            error = string.Empty;
            string text = FnsAvalonia.TextOf(_input);
            return !string.IsNullOrWhiteSpace(text) && HexColor.TryParse(text, out color, out error);
        }
    }
}
