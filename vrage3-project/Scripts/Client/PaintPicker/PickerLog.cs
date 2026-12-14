// FNS Paint Gun Color Picker (vanilla mod): logging, as the plugin's ClientPlugin/Diag.cs. Problems are always written;
// step-by-step detail only with debug logging on. Lines carry the kit app's prefix "[FNS Paint Color Picker] ".
#nullable enable
using System;
using Fns.ModUi;

namespace Farvane.PaintColorPicker.Mod;

/// <summary>Mod logging through the kit host.</summary>
internal sealed class PickerLog
{
    // KN023: the one piece of state lives in this singleton.
    private static readonly PickerLog Instance = new PickerLog();

    private bool _debug;

    private PickerLog()
    {
    }

    /// <summary>Writes [debug] lines when true (settings: Debug logging).</summary>
    internal static bool DebugEnabled
    {
        get => Instance._debug;
        set => Instance._debug = value;
    }

    /// <summary>Always logged: startup, failures and setting changes.</summary>
    internal static void Info(string message) => FnsUi.Session.Log(message);

    /// <summary>Logged only with debug logging on.</summary>
    internal static void Debug(string message)
    {
        if (DebugEnabled)
            FnsUi.Session.Log("[debug] " + message);
    }

    /// <summary>A user action failed. Expected refusals are logged in debug mode only; faults always.</summary>
    internal static void Failed(string action, Exception error)
    {
        if (error is InvalidOperationException || error is ArgumentException)
            Debug(action + " refused: " + error.Message);
        else
            Info(action + " failed: " + error.GetType().Name + ": " + error.Message + (DebugEnabled ? Environment.NewLine + error : string.Empty));
    }

    /// <summary>The text a screen shows for a failed action.</summary>
    internal static string Describe(Exception error) =>
        error is InvalidOperationException || error is ArgumentException || error is FormatException
            ? error.Message
            : "Failed (" + error.GetType().Name + "). Check the SE2 log.";
}
