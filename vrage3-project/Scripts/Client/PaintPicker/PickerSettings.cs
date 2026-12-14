// FNS Paint Gun Color Picker (vanilla mod): named presets and options. Port of the plugin's ClientPlugin/Settings.cs
// (the master for preset rules) without LINQ or System.Text.Json, which Keen's SDK Builder does not allow in Scripts/.
// The file keeps the plugin's layout ("Presets", "DebugLogging"), so a plugin settings.json can be copied in; the mod
// adds "Hotkey" and "WheelExtension". A file that does not load is never overwritten.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Farvane.PaintColorPicker.Mod;

/// <summary>Presets and options; immutable by convention (the With* methods return copies).</summary>
internal sealed class PickerSettings
{
    public const int MaxPresetNameLength = 40;

    /// <summary>The built-in, read-only stock palette. Never stored in the file.</summary>
    public const string BuiltInPresetName = "SE2 Default";

    /// <summary>The tool's one default chord (FNS-Dev-MCP docs/UI_STANDARDS.md registry).</summary>
    public const string DefaultHotkey = "Ctrl+Alt+Home";

    public SortedDictionary<string, List<string>> Presets { get; } = new SortedDictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

    public bool DebugLogging { get; private set; }

    /// <summary>Opens the radial; "" turns it off.</summary>
    public string Hotkey { get; private set; } = DefaultHotkey;

    /// <summary>Middle-click and the Presets button on the paint gun's stock colour wheel.</summary>
    public bool WheelExtension { get; private set; } = true;

    /// <summary>%AppData%\SpaceEngineers2\FNS\PaintGunColorPicker\settings.json.</summary>
    public static string DefaultFile() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SpaceEngineers2", "FNS", "PaintGunColorPicker", "settings.json");

    public static PickerSettings Load(string file)
    {
        var settings = new PickerSettings();
        if (!File.Exists(file))
            return settings;

        if (MiniJson.Parse(File.ReadAllText(file)) is not Dictionary<string, object?> root)
            throw new FormatException("Expected a settings object");

        if (MiniJson.Member(root, "DebugLogging") is bool debug)
            settings.DebugLogging = debug;

        if (MiniJson.Member(root, "Hotkey") is string hotkey)
            settings.Hotkey = hotkey.Trim();

        if (MiniJson.Member(root, "WheelExtension") is bool wheel)
            settings.WheelExtension = wheel;

        if (MiniJson.Member(root, "Presets") is Dictionary<string, object?> presets)
        {
            foreach (KeyValuePair<string, object?> preset in presets)
            {
                string key = NormalizeName(preset.Key);
                if (key.Length == 0 || preset.Value is not List<object?> colors)
                    continue;

                // Keep a hand-made preset that predates the built-in name instead of hiding or dropping it.
                if (IsBuiltIn(key))
                    key = BuiltInPresetName + " (saved)";

                var valid = new List<string>();
                foreach (object? color in colors)
                {
                    if (!HexColor.TryParse(color as string, out HexColor parsed, out _))
                        throw new FormatException("Preset '" + key + "' contains an invalid colour");

                    valid.Add(parsed.ToString());
                }

                settings.Presets[key] = valid;
            }
        }

        return settings;
    }

    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var json = new StringBuilder();
        json.Append("{\r\n  \"Presets\": {");
        bool first = true;
        foreach (KeyValuePair<string, List<string>> preset in Presets)
        {
            json.Append(first ? "\r\n" : ",\r\n").Append("    ").Append(MiniJson.Quote(preset.Key)).Append(": [");
            for (int i = 0; i < preset.Value.Count; i++)
                json.Append(i == 0 ? "\r\n" : ",\r\n").Append("      ").Append(MiniJson.Quote(preset.Value[i]));

            json.Append(preset.Value.Count == 0 ? "]" : "\r\n    ]");
            first = false;
        }

        json.Append(first ? "},\r\n" : "\r\n  },\r\n");
        json.Append("  \"DebugLogging\": ").Append(DebugLogging ? "true" : "false").Append(",\r\n");
        json.Append("  \"Hotkey\": ").Append(MiniJson.Quote(Hotkey)).Append(",\r\n");
        json.Append("  \"WheelExtension\": ").Append(WheelExtension ? "true" : "false").Append("\r\n}\r\n");

        string temporary = file + ".tmp";
        File.WriteAllText(temporary, json.ToString());
        File.Move(temporary, file, true);
    }

    public PickerSettings With(string name, IReadOnlyList<HexColor> colors)
    {
        string key = NormalizeName(name);
        if (key.Length == 0)
            throw new ArgumentException("Enter a preset name");

        if (IsBuiltIn(key))
            throw new ArgumentException(BuiltInPresetName + " is built in; choose another name");

        PickerSettings copy = Clone();
        var hex = new List<string>();
        foreach (HexColor color in colors)
            hex.Add(color.ToString());

        copy.Presets[key] = hex;
        return copy;
    }

    public PickerSettings Without(string name)
    {
        PickerSettings copy = Clone();
        copy.Presets.Remove(NormalizeName(name));
        return copy;
    }

    public PickerSettings WithDebugLogging(bool enabled)
    {
        PickerSettings copy = Clone();
        copy.DebugLogging = enabled;
        return copy;
    }

    public PickerSettings WithHotkey(string chord)
    {
        PickerSettings copy = Clone();
        copy.Hotkey = chord.Trim();
        return copy;
    }

    public PickerSettings WithWheelExtension(bool enabled)
    {
        PickerSettings copy = Clone();
        copy.WheelExtension = enabled;
        return copy;
    }

    public static bool IsBuiltIn(string? name) =>
        string.Equals(NormalizeName(name), BuiltInPresetName, StringComparison.OrdinalIgnoreCase);

    public static string NormalizeName(string? name)
    {
        string trimmed = string.Join(" ", (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return trimmed.Length > MaxPresetNameLength ? trimmed.Substring(0, MaxPresetNameLength) : trimmed;
    }

    private PickerSettings Clone()
    {
        var copy = new PickerSettings { DebugLogging = DebugLogging, Hotkey = Hotkey, WheelExtension = WheelExtension };
        foreach (KeyValuePair<string, List<string>> preset in Presets)
            copy.Presets[preset.Key] = new List<string>(preset.Value);

        return copy;
    }
}

/// <summary>
/// A small JSON reader and string quoting for the settings file: objects become Dictionary&lt;string, object?&gt;
/// (keys case-insensitive), arrays List&lt;object?&gt;, plus string, double, bool and null.
/// </summary>
internal static class MiniJson
{
    private const int MaxDepth = 32;

    public static object? Parse(string text)
    {
        int i = 0;
        object? value = Value(text, ref i, 0);
        SkipSpace(text, ref i);
        if (i != text.Length)
            throw Error(text, i, "unexpected text after the settings object");

        return value;
    }

    /// <summary>The member <paramref name="name"/> of <paramref name="obj"/>, or null.</summary>
    public static object? Member(Dictionary<string, object?> obj, string name) =>
        obj.TryGetValue(name, out object? value) ? value : null;

    public static string Quote(string text)
    {
        var quoted = new StringBuilder(text.Length + 2);
        quoted.Append('"');
        foreach (char c in text)
        {
            switch (c)
            {
                case '"': quoted.Append("\\\""); break;
                case '\\': quoted.Append("\\\\"); break;
                case '\n': quoted.Append("\\n"); break;
                case '\r': quoted.Append("\\r"); break;
                case '\t': quoted.Append("\\t"); break;
                default:
                    if (c < ' ')
                        quoted.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else
                        quoted.Append(c);
                    break;
            }
        }

        return quoted.Append('"').ToString();
    }

    private static object? Value(string s, ref int i, int depth)
    {
        if (depth > MaxDepth)
            throw Error(s, i, "nested too deeply");

        SkipSpace(s, ref i);
        if (i >= s.Length)
            throw Error(s, i, "unexpected end of file");

        char c = s[i];
        if (c == '{')
            return Object(s, ref i, depth);

        if (c == '[')
            return Array(s, ref i, depth);

        if (c == '"')
            return String(s, ref i);

        if (Word(s, ref i, "true"))
            return true;

        if (Word(s, ref i, "false"))
            return false;

        if (Word(s, ref i, "null"))
            return null;

        return Number(s, ref i);
    }

    private static Dictionary<string, object?> Object(string s, ref int i, int depth)
    {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        i++;
        SkipSpace(s, ref i);
        if (i < s.Length && s[i] == '}')
        {
            i++;
            return result;
        }

        while (true)
        {
            SkipSpace(s, ref i);
            if (i >= s.Length || s[i] != '"')
                throw Error(s, i, "expected a property name");

            string key = String(s, ref i);
            SkipSpace(s, ref i);
            Expect(s, ref i, ':');
            result[key] = Value(s, ref i, depth + 1);
            SkipSpace(s, ref i);
            if (i < s.Length && s[i] == ',')
            {
                i++;
                continue;
            }

            Expect(s, ref i, '}');
            return result;
        }
    }

    private static List<object?> Array(string s, ref int i, int depth)
    {
        var result = new List<object?>();
        i++;
        SkipSpace(s, ref i);
        if (i < s.Length && s[i] == ']')
        {
            i++;
            return result;
        }

        while (true)
        {
            result.Add(Value(s, ref i, depth + 1));
            SkipSpace(s, ref i);
            if (i < s.Length && s[i] == ',')
            {
                i++;
                continue;
            }

            Expect(s, ref i, ']');
            return result;
        }
    }

    private static string String(string s, ref int i)
    {
        var text = new StringBuilder();
        i++;
        while (i < s.Length)
        {
            char c = s[i++];
            if (c == '"')
                return text.ToString();

            if (c != '\\')
            {
                text.Append(c);
                continue;
            }

            if (i >= s.Length)
                break;

            char e = s[i++];
            switch (e)
            {
                case '"': text.Append('"'); break;
                case '\\': text.Append('\\'); break;
                case '/': text.Append('/'); break;
                case 'b': text.Append('\b'); break;
                case 'f': text.Append('\f'); break;
                case 'n': text.Append('\n'); break;
                case 'r': text.Append('\r'); break;
                case 't': text.Append('\t'); break;
                case 'u':
                    if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                        throw Error(s, i, "bad \\u escape");

                    text.Append((char)code);
                    i += 4;
                    break;
                default:
                    throw Error(s, i, "bad escape");
            }
        }

        throw Error(s, i, "unterminated string");
    }

    private static double Number(string s, ref int i)
    {
        int start = i;
        while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0)
            i++;

        if (i == start || !double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            throw Error(s, start, "unexpected character");

        return value;
    }

    private static bool Word(string s, ref int i, string word)
    {
        if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0)
            return false;

        i += word.Length;
        return true;
    }

    private static void Expect(string s, ref int i, char c)
    {
        if (i >= s.Length || s[i] != c)
            throw Error(s, i, "expected '" + c + "'");

        i++;
    }

    private static void SkipSpace(string s, ref int i)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i]))
            i++;
    }

    private static FormatException Error(string s, int i, string what)
    {
        int line = 1;
        for (int k = 0; k < i && k < s.Length; k++)
            if (s[k] == '\n')
                line++;

        return new FormatException("settings.json line " + line + ": " + what);
    }
}
