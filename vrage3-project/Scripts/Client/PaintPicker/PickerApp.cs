// FNS Paint Gun Color Picker (vanilla mod, needs -loadScripts): the kit app. One hotkey (default Ctrl+Alt+Home, see
// FNS-Dev-MCP docs/UI_STANDARDS.md) opens the FNS radial: Edit, Palette, Apply, Presets, Wheel, Settings. The stock paint
// wheel keeps the plugin's middle-click editor and centre Presets button (WheelExtension). Client-only: nothing is
// added to definitions and nothing script-defined is saved; palette changes go through the game's own networked call.
#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using Fns.ModUi;

namespace Farvane.PaintColorPicker.Mod;

/// <summary>The mod's kit app.</summary>
public sealed class PickerApp : IFnsModUiApp
{
    /// <summary>Mod version (tags mod-vX.Y.Z).</summary>
    public const string Version = "1.1.1";

    /// <summary>The build this release was checked on. Other builds load.</summary>
    internal const string ValidatedBuild = "4.1.1.97";

    private const string PluginAssembly = "FNSPaintColorPicker";

    private const string EditIcon = "M4 20 L5 15 L16 4 L20 8 L9 19 Z M14 6 L18 10";
    private const string PaletteIcon = "M4 4 H10 V10 H4 Z M14 4 H20 V10 H14 Z M4 14 H10 V20 H4 Z M14 14 H20 V20 H14 Z";
    private const string ApplyIcon = "M12 3 L7 11 A6 6 0 1 0 17 11 Z";
    private const string PresetsIcon = "M6 3 H18 V21 L12 16 L6 21 Z";
    private const string WheelIcon = "M12 3 A9 9 0 1 0 12.01 3 M12 3 V21 M3 12 H21";
    private const string SettingsIcon = "M4 6 H20 M4 12 H20 M4 18 H20 M9 4 V8 M15 10 V14 M7 16 V20";

    private PaletteAccess? _palette;
    private PresetStore? _store;
    private WheelExtension? _wheel;
    private PickerScreens? _screens;
    private FnsChord? _hotkey;
    private bool _pluginLoaded;

    /// <inheritdoc/>
    public string Name => "Paint Gun Color Picker";

    /// <inheritdoc/>
    public string LogPrefix => "[FNS Paint Color Picker] ";

    internal PaletteAccess Palette => _palette!;

    internal PresetStore Store => _store!;

    internal FnsChord? Hotkey => _hotkey;

    internal bool PluginLoaded => _pluginLoaded;

    internal bool WheelOn => _wheel != null && _wheel.Enabled;

    /// <inheritdoc/>
    public void Start(FnsUi ui)
    {
        _palette = new PaletteAccess(ui);
        _store = new PresetStore(_palette);
        _screens = new PickerScreens(ui, this);
        _pluginLoaded = IsPluginLoaded();
        _hotkey = ParseHotkey(_store.Settings.Hotkey);
        _wheel = new WheelExtension(ui,
            (slot, saved) => _screens.OpenEditor(slot, true, saved),
            applied => _screens.OpenPresets(true, applied));
        ApplyWheelSetting();

        string build = PaletteAccess.GameBuild;
        PickerLog.Info("mod v" + Version + " loaded on SE2 " + build + "; hotkey " + (_hotkey?.Text ?? "off") +
                       "; colour wheel extension " + (WheelOn ? "on" : _pluginLoaded ? "off (the Pulsar plugin is loaded)" : "off") +
                       "; debug logging " + (PickerLog.DebugEnabled ? "on" : "off"));
        if (_pluginLoaded)
            ui.Toast("The Pulsar plugin is also loaded: it keeps the colour wheel. The mod's hotkey menu still works.");
    }

    /// <inheritdoc/>
    public void Tick(FnsUi ui)
    {
        _palette!.Tick();
        _wheel!.Tick();
        _screens!.Tick();
        if (_hotkey != null && _hotkey.Pressed(ui) && !ui.AnyOpen)
            OpenRadial(ui);
    }

    /// <summary>Saves a new chord ("" turns the hotkey off) and starts using it.</summary>
    internal string SetHotkey(string text)
    {
        string chord = text.Trim();
        FnsChord? parsed = chord.Length == 0 ? null : FnsChord.Parse(chord);
        Store.SetHotkey(chord);
        _hotkey = parsed;
        return parsed == null
            ? "Hotkey off. The colour wheel still works; to open this menu again, set a hotkey before you close this window."
            : "The menu now opens with " + parsed.Text + ".";
    }

    /// <summary>Turns the colour wheel extension on or off (saved).</summary>
    internal string SetWheel(bool on)
    {
        if (_pluginLoaded)
            throw new InvalidOperationException("The Pulsar plugin is loaded and handles the colour wheel");

        Store.SetWheelExtension(on);
        ApplyWheelSetting();
        return on ? "You can edit colours on the paint gun's wheel." : "The paint gun's wheel is the game's own again.";
    }

    private void OpenRadial(FnsUi ui)
    {
        PickerLog.Debug("Hotkey: opening the radial");
        FnsRadial.Open(ui, new[]
        {
            new FnsRadialItem("Edit") { Icon = EditIcon, Disabled = NotReady, Run = () => EditSelected() },
            new FnsRadialItem("Palette") { Icon = PaletteIcon, Disabled = NotReady, Run = () => _screens!.OpenPalette() },
            new FnsRadialItem("Apply") { Icon = ApplyIcon, Disabled = NotReady, Children = ApplyRing },
            new FnsRadialItem("Presets") { Icon = PresetsIcon, Run = () => _screens!.OpenPresets(false, null) },
            new FnsRadialItem("Wheel")
            {
                Icon = WheelIcon,
                IsOn = () => WheelOn,
                Disabled = () => _pluginLoaded ? "The Pulsar plugin is loaded and handles the colour wheel" : null,
                Run = () => ToastResult(ui, () => SetWheel(!WheelOn)),
            },
            new FnsRadialItem("Settings") { Icon = SettingsIcon, Run = () => _screens!.OpenSettings() },
        });
    }

    private string? NotReady()
    {
        string status = Palette.Status;
        return status.StartsWith("Ready", StringComparison.Ordinal) ? null : status;
    }

    private void EditSelected()
    {
        int slot = Palette.CurrentIndex;
        if (slot < 0)
        {
            FnsUi.Session.Toast(Palette.Status);
            return;
        }

        _screens!.OpenEditor(slot, false, null);
    }

    // Presets to apply directly (up to 7), then Save current and the full Presets screen: 3 to 9 items.
    private IReadOnlyList<FnsRadialItem> ApplyRing()
    {
        var items = new List<FnsRadialItem>();
        List<PresetView> presets = Store.Presets();
        for (int i = 0; i < presets.Count && i < 7; i++)
        {
            string name = presets[i].Name;
            items.Add(new FnsRadialItem(name) { Run = () => ToastResult(FnsUi.Session, () => Store.Apply(name).Describe(name)) });
        }

        items.Add(new FnsRadialItem("Save current…") { Run = () => _screens!.OpenPresets(false, null) });
        items.Add(new FnsRadialItem(presets.Count > 7 ? "More presets…" : "All presets…") { Run = () => _screens!.OpenPresets(false, null) });
        return items;
    }

    private static void ToastResult(FnsUi ui, Func<string> action)
    {
        try
        {
            ui.Toast(action());
        }
        catch (Exception error)
        {
            PickerLog.Failed("Radial action", error);
            ui.Toast(PickerLog.Describe(error));
        }
    }

    private void ApplyWheelSetting() => _wheel!.Enabled = !_pluginLoaded && Store.Settings.WheelExtension;

    private static FnsChord? ParseHotkey(string text)
    {
        try
        {
            return FnsChord.Parse(text);
        }
        catch (FormatException error)
        {
            PickerLog.Info("Hotkey '" + text + "' in settings.json is not valid (" + error.Message + "); using " + PickerSettings.DefaultHotkey);
            return FnsChord.Parse(PickerSettings.DefaultHotkey);
        }
    }

    // The plugin's Harmony patches already extend the wheel; two middle-click editors would open at once.
    private static bool IsPluginLoaded()
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            if (assembly.GetName().Name == PluginAssembly)
                return true;

        return false;
    }
}
