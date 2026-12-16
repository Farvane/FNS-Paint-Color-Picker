// FNS Paint Gun Color Picker (vanilla mod): the built-in SE2 Default palette and the preset store. Port of the plugin's
// ClientPlugin/StockPalette.cs and the preset half of ClientPlugin/Plugin.cs (the masters), without LINQ.
#nullable enable
using System;
using System.Collections.Generic;
using Keen.VRage.Library.Mathematics;

namespace Farvane.PaintColorPicker.Mod;

/// <summary>The paint gun's out-of-the-box palette (PaintToolConfiguration.DefaultColors), sent as exact HSV.</summary>
internal static class StockPalette
{
    internal static readonly ColorHSV[] Colors =
    {
        Hsv(0f, 0f, 0.45f), Hsv(0f, 0f, 0.65f),
        Hsv(0f, 0.8f, 0.5f), Hsv(0f, 0.95f, 0.7f),
        Hsv(0.33333334f, 0.32f, 0.2f), Hsv(0.33333334f, 0.47f, 0.4f),
        Hsv(0.575f, 0.8f, 0.45f), Hsv(0.575f, 0.95f, 0.65f),
        Hsv(0.12222222f, 0.7f, 0.71f), Hsv(0.12222222f, 0.85f, 0.91f),
        Hsv(0f, 0f, 0.85f), Hsv(0f, 0f, 1f),
        Hsv(0f, 0f, 0f), Hsv(0f, 0f, 0.15f),
    };

    internal static List<string> Hex()
    {
        var hex = new List<string>();
        foreach (ColorHSV color in Colors)
            hex.Add(PaletteAccess.ToHex(color).ToString());

        return hex;
    }

    private static ColorHSV Hsv(float h, float s, float v) => new ColorHSV(h, s, v, 1f);
}

/// <summary>A preset as the screens list it.</summary>
internal sealed class PresetView
{
    public PresetView(string name, IReadOnlyList<string> colors, bool isBuiltIn)
    {
        Name = name;
        Colors = colors;
        IsBuiltIn = isBuiltIn;
    }

    public string Name { get; }

    public IReadOnlyList<string> Colors { get; }

    public bool IsBuiltIn { get; }
}

/// <summary>What applying a preset did.</summary>
internal sealed class PresetApplied
{
    public PresetApplied(Dictionary<int, ColorHSV> shown, int sent, int unchanged, int ignored)
    {
        Shown = shown;
        Sent = sent;
        Unchanged = unchanged;
        Ignored = ignored;
    }

    /// <summary>Slot -> colour, for recolouring an open stock wheel.</summary>
    public Dictionary<int, ColorHSV> Shown { get; }

    public int Sent { get; }

    public int Unchanged { get; }

    public int Ignored { get; }

    public string Describe(string name)
    {
        string text = Sent == 0 ? "The palette already is " + name + "." : name + " applied. " + Changed(Sent, Unchanged);
        return Ignored > 0 ? text + " The preset has more colours than this palette has slots." : text;
    }

    /// <summary>"12 slots changed, 2 already had their colour."</summary>
    public static string Changed(int sent, int unchanged) => sent == 0
        ? "Nothing to change: the slots already have these colours."
        : sent + (sent == 1 ? " slot changed" : " slots changed") + (unchanged > 0 ? ", " + unchanged + " already had " + (unchanged == 1 ? "its" : "their") + " colour." : ".");
}

/// <summary>Owns the settings file: presets, hotkey, wheel extension and debug logging.</summary>
internal sealed class PresetStore
{
    private readonly PaletteAccess _palette;
    private PickerSettings _settings = new PickerSettings();

    public PresetStore(PaletteAccess palette)
    {
        _palette = palette;
        string? file = null;
        try
        {
            file = PickerSettings.DefaultFile();
            _settings = PickerSettings.Load(file);
            // Keep saving disabled after a load failure so an unreadable file is never overwritten.
            File = file;
        }
        catch (Exception error)
        {
            Error = "Saved presets unavailable: " + (file ?? "the settings file") + " could not be loaded (" + error.GetType().Name + "). " +
                    "Close the game and fix or rename the file to reset it.";
            PickerLog.Info(Error + " " + error.Message);
        }

        PickerLog.DebugEnabled = _settings.DebugLogging;
    }

    /// <summary>The settings file, or null when it could not be loaded.</summary>
    public string? File { get; }

    /// <summary>Why presets are unavailable, or null.</summary>
    public string? Error { get; }

    public PickerSettings Settings => _settings;

    /// <summary>The built-in stock palette first, then saved presets by name.</summary>
    public List<PresetView> Presets()
    {
        var list = new List<PresetView> { new PresetView(PickerSettings.BuiltInPresetName, StockPalette.Hex(), true) };
        foreach (KeyValuePair<string, List<string>> preset in _settings.Presets)
            list.Add(new PresetView(preset.Key, preset.Value, false));

        return list;
    }

    /// <summary>Sends a preset's colours to the matching palette slots.</summary>
    public PresetApplied Apply(string name)
    {
        bool builtIn = PickerSettings.IsBuiltIn(name);
        List<string>? colors = null;
        if (!builtIn && !_settings.Presets.TryGetValue(name, out colors))
            throw new InvalidOperationException("Preset " + name + " no longer exists");

        int count = builtIn ? StockPalette.Colors.Length : colors!.Count;
        int slotsInPalette = _palette.ReadHsv().Count;
        if (slotsInPalette == 0)
            throw new InvalidOperationException(_palette.Status);

        PickerLog.Debug("Applying " + (builtIn ? "built-in" : "saved") + " preset '" + name + "': " + count + " colour(s) to a " + slotsInPalette + "-slot palette");
        var slots = new List<KeyValuePair<int, ColorHSV>>();
        var shown = new Dictionary<int, ColorHSV>();
        for (int i = 0; i < Math.Min(count, slotsInPalette); i++)
        {
            ColorHSV color;
            if (builtIn)
                color = StockPalette.Colors[i];
            else if (HexColor.TryParse(colors![i], out HexColor hex, out _))
                color = PaletteAccess.ToHsv(hex);
            else
                continue;

            slots.Add(new KeyValuePair<int, ColorHSV>(i, color));
            shown[i] = color;
        }

        SlotWriteResult result = _palette.SetSlots(slots, "Preset '" + name + "'");
        return new PresetApplied(shown, result.Sent.Count, result.Unchanged.Count, Math.Max(0, count - slotsInPalette));
    }

    public string SaveCurrent(string name)
    {
        List<HexColor> palette = _palette.ReadPalette();
        if (palette.Count == 0)
            throw new InvalidOperationException(_palette.Status);

        string key = PickerSettings.NormalizeName(name);
        Store(_settings.With(key, palette), "Saved preset '" + key + "'");
        return key;
    }

    public void Delete(string name) => Store(_settings.Without(name), "Deleted preset '" + name + "'");

    public void SetHotkey(string chord) => Store(_settings.WithHotkey(chord), "Saved hotkey '" + chord + "'");

    public void SetWheelExtension(bool enabled) => Store(_settings.WithWheelExtension(enabled), "Saved colour wheel extension " + (enabled ? "on" : "off"));

    /// <summary>Turns debug logging on or off; false when it applies to this session only (settings not saved).</summary>
    public bool SetDebugLogging(bool enabled)
    {
        bool saved = File != null;
        if (saved)
            Store(_settings.WithDebugLogging(enabled), "Saved debug logging setting");

        PickerLog.DebugEnabled = enabled;
        PickerLog.Info("Debug logging " + (enabled ? "on" : "off") + (saved ? string.Empty : " (this session only)"));
        return saved;
    }

    private void Store(PickerSettings next, string what)
    {
        if (File == null)
            throw new InvalidOperationException(Error ?? "Settings are unavailable");

        // Save first: a disk failure leaves the in-memory settings unchanged.
        next.Save(File);
        _settings = next;
        PickerLog.Debug(what + " (" + next.Presets.Count + " preset(s) on disk)");
    }
}
