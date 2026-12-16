// FNS Paint Gun Color Picker (vanilla mod): reads and writes the local player's paint palette. Replaces the plugin's
// PaletteController and its Harmony postfix on PaintToolControllableComponent.PaintData: the client paint tool fills
// PaintData from IPerPlayerDataClient.GetPerPlayerData<PaintToolPerPlayerData>(owner), so the mod reads that same object
// for the local identity, without waiting for the paint gun. Writes use the game's networked
// PaintToolPerPlayerData.SetPaintColor (the server edits only the sender's palette). Colour conversion is the game's
// own (Keen.VRage.UI.Shared.Extensions.AvaloniaMathExtensions), as in the plugin. Everything Game2, VRage.UI and
// Avalonia goes through reflection so Keen's SDK Builder can compile the scripts.
#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Fns.ModUi;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Library.Mathematics;

namespace Farvane.PaintColorPicker.Mod;

/// <summary>Slots sent and slots that already held the colour.</summary>
internal sealed class SlotWriteResult
{
    public List<int> Sent { get; } = new List<int>();

    public List<int> Unchanged { get; } = new List<int>();
}

/// <summary>The local player's paint palette.</summary>
internal sealed class PaletteAccess
{
    private const string PerPlayerDataType = "Keen.Game2.Simulation.WorldObjects.Tools.PaintToolPerPlayerData";
    private const string PerPlayerClientType = "Keen.Game2.Simulation.GameSystems.Player.IPerPlayerDataClient";
    private const string PerPlayerType = "Keen.Game2.Simulation.GameSystems.Player.IPerPlayerData";
    private const string ClientPlayersType = "Keen.Game2.Client.GameSystems.PlayerControl.ClientPlayersSessionComponent";
    private const string IdentityProviderType = "Keen.Game2.Simulation.GameSystems.Ownership.IPlayerIdentityProvider";
    private static readonly TimeSpan VerifyDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RebindEvery = TimeSpan.FromSeconds(1);
    private static readonly GameMembers M = new GameMembers();

    private readonly FnsUi _ui;
    private readonly List<PendingCheck> _checks = new List<PendingCheck>();
    private Session? _session;
    private object? _perPlayer;
    private object? _players;
    private string _identityMember = "LocalPlayerIdentity";
    private MethodInfo? _getData;
    private PropertyInfo? _isReplicated;
    private string? _unsupported;
    private DateTime _nextBind;
    private bool _bindLogged;


    internal PaletteAccess(FnsUi ui)
    {
        _ui = ui;
    }

    /// <summary>The running SE2 build (Game2.Simulation's assembly version).</summary>
    internal static string GameBuild
    {
        get
        {
            try
            {
                return FnsReflect.Type(PerPlayerDataType, "Game2.Simulation").Assembly.GetName().Version?.ToString() ?? "unknown";
            }
            catch (Exception)
            {
                return "unknown";
            }
        }
    }

    /// <summary>"Ready…" or why the palette cannot be edited right now.</summary>
    internal string Status => TryGetData(out _, out string reason) ? "Ready: editing your paint gun palette in this world" : reason;

    /// <summary>The palette as hex (empty when unavailable).</summary>
    internal List<HexColor> ReadPalette()
    {
        var result = new List<HexColor>();
        foreach (ColorHSV color in ReadHsv())
            result.Add(ToHex(color));

        return result;
    }

    /// <summary>The palette as the game stores it (empty when unavailable).</summary>
    internal List<ColorHSV> ReadHsv()
    {
        var result = new List<ColorHSV>();
        if (TryGetData(out object data, out _) && Palette(data) is IList palette)
            foreach (object? color in palette)
                if (color is ColorHSV hsv)
                    result.Add(hsv);

        return result;
    }

    /// <summary>The selected slot, or -1.</summary>
    internal int CurrentIndex =>
        TryGetData(out object data, out _) && FnsReflect.Get(data, "PaletteIndex") is int index ? index : -1;

    /// <summary>Sends one slot; false when it already holds the colour.</summary>
    internal bool SetSlot(int index, HexColor color, string source) =>
        SetHex(new List<KeyValuePair<int, HexColor>> { new KeyValuePair<int, HexColor>(index, color) }, source).Sent.Count == 1;

    /// <summary>
    /// Sends several slots by hex code. A slot that already shows the code keeps its exact value: converting the code
    /// again would shift it slightly, and blocks painted before would no longer match the slot.
    /// </summary>
    internal SlotWriteResult SetHex(IReadOnlyList<KeyValuePair<int, HexColor>> slots, string source)
    {
        List<ColorHSV> now = ReadHsv();
        var exact = new List<KeyValuePair<int, ColorHSV>>();
        foreach (KeyValuePair<int, HexColor> slot in slots)
        {
            bool same = slot.Key >= 0 && slot.Key < now.Count && ToHex(now[slot.Key]) == slot.Value;
            exact.Add(new KeyValuePair<int, ColorHSV>(slot.Key, same ? now[slot.Key] : ToHsv(slot.Value)));
        }

        return SetSlots(exact, source);
    }

    /// <summary>Sends several slots (exact HSV); slots that already hold the colour are not sent.</summary>
    internal SlotWriteResult SetSlots(IReadOnlyList<KeyValuePair<int, ColorHSV>> slots, string source)
    {
        var result = new SlotWriteResult();
        PickerLog.Debug(source + ": sending " + slots.Count + " slot(s)");
        var sent = new List<KeyValuePair<int, ColorHSV>>();
        foreach (KeyValuePair<int, ColorHSV> slot in slots)
        {
            if (SetSlotCore(slot.Key, slot.Value, source))
            {
                result.Sent.Add(slot.Key);
                sent.Add(slot);
            }
            else
            {
                result.Unchanged.Add(slot.Key);
            }
        }

        PickerLog.Debug(source + ": sent " + result.Sent.Count + ", already matched " + result.Unchanged.Count);
        if (PickerLog.DebugEnabled && sent.Count > 0)
            _checks.Add(new PendingCheck(DateTime.UtcNow + VerifyDelay, source, sent));

        return result;
    }

    /// <summary>Per frame: debug-only confirmation that the game applied what was sent.</summary>
    internal void Tick()
    {
        if (_checks.Count == 0)
            return;

        DateTime now = DateTime.UtcNow;
        for (int i = _checks.Count - 1; i >= 0; i--)
        {
            PendingCheck check = _checks[i];
            if (now < check.Due)
                continue;

            _checks.RemoveAt(i);
            Verify(check);
        }
    }

    /// <summary>The HSV sent for a hex colour: the game's own value for a stock colour, else the plugin's ToHsv.</summary>
    internal static ColorHSV ToHsv(HexColor color)
    {
        EnsureConversions();
        foreach (ColorHSV stock in StockPalette.Colors)
            if (ToHex(stock) == color)
                return stock;

        object avalonia = Activator.CreateInstance(M.AvaloniaColor!, (byte)255, color.R, color.G, color.B)!;
        return (ColorHSV)FnsReflect.Invoke(M.ToHsv!, null, avalonia)!;
    }

    /// <summary>The hex colour of a stored HSV value (the plugin's ToHex).</summary>
    internal static HexColor ToHex(ColorHSV color)
    {
        EnsureConversions();
        object avalonia = FnsReflect.Invoke(M.ToAvalonia!, null, color)!;
        return new HexColor((byte)FnsReflect.Get(avalonia, "R")!, (byte)FnsReflect.Get(avalonia, "G")!, (byte)FnsReflect.Get(avalonia, "B")!);
    }

    /// <summary>The colour the game will keep for this hex value (may differ by rounding).</summary>
    internal static HexColor Stored(HexColor color) => ToHex(ToHsv(color));

    private bool SetSlotCore(int index, ColorHSV hsv, string source)
    {
        if (!TryGetData(out object data, out string reason))
            throw new InvalidOperationException(reason);

        if (Palette(data) is not IList palette)
            throw new InvalidOperationException("The paint palette is unavailable");

        // The server writes Palette[index] without a range check; never send an invalid slot.
        if (index < 0 || index >= palette.Count)
            throw new InvalidOperationException("Slot " + (index + 1) + " does not exist in this palette");

        ColorHSV old = palette[index] is ColorHSV value ? value : default;
        if (old == hsv)
        {
            PickerLog.Debug(source + ": slot " + (index + 1) + " already holds " + ToHex(hsv) + "; not sent");
            return false;
        }

        Session session = _ui.GameSession ?? throw new InvalidOperationException("The world session is unavailable");
        object? story = FnsReflect.Invoke(M.SetPaintColor!, null, session, hsv, index);
        if (story != null)
            FnsReflect.Call(story, "SkipWait");

        PickerLog.Debug(source + ": slot " + (index + 1) + " " + ToHex(old) + " -> " + ToHex(hsv) + " sent");
        return true;
    }

    private void Verify(PendingCheck check)
    {
        try
        {
            List<HexColor> palette = ReadPalette();
            if (palette.Count == 0)
            {
                PickerLog.Debug(check.Source + ": could not confirm; " + Status);
                return;
            }

            var wrong = new List<string>();
            foreach (KeyValuePair<int, ColorHSV> sent in check.Slots)
            {
                HexColor expected = ToHex(sent.Value);
                if (sent.Key >= palette.Count || !Close(palette[sent.Key], expected))
                    wrong.Add("slot " + (sent.Key + 1) + " expected " + expected + ", has " + (sent.Key < palette.Count ? palette[sent.Key].ToString() : "nothing"));
            }

            PickerLog.Debug(wrong.Count == 0
                ? check.Source + ": game confirmed all " + check.Slots.Count + " slot(s)"
                : check.Source + ": " + wrong.Count + " of " + check.Slots.Count + " slot(s) not applied after 2 s: " + string.Join("; ", wrong));
        }
        catch (Exception error)
        {
            PickerLog.Failed(check.Source + " confirmation", error);
        }
    }

    // Network round-trips of HSV floats can shift a channel by one.
    private static bool Close(HexColor a, HexColor b) =>
        Math.Abs(a.R - b.R) <= 1 && Math.Abs(a.G - b.G) <= 1 && Math.Abs(a.B - b.B) <= 1;

    private static object? Palette(object data) => FnsReflect.Get(data, "Palette");

    private bool TryGetData(out object data, out string reason)
    {
        data = null!;
        Session? session = _ui.GameSession;
        if (session == null)
        {
            reason = "Waiting: load a world";
            return false;
        }

        if (!ReferenceEquals(session, _session))
        {
            _session = session;
            _perPlayer = null;
            _players = null;
            _getData = null;
            _bindLogged = false;
            _nextBind = default;
            _checks.Clear();
        }

        // Session components can join after the first frame: retry (once a second) until every piece is found.
        if ((_perPlayer == null || _players == null || _getData == null) && DateTime.UtcNow >= _nextBind)
        {
            _nextBind = DateTime.UtcNow + RebindEvery;
            Bind(session);
        }

        if (_unsupported != null)
        {
            reason = _unsupported;
            return false;
        }

        if (_perPlayer == null || _players == null || _getData == null)
        {
            reason = "Waiting: the world is still loading";
            return false;
        }

        try
        {
            if (_isReplicated?.GetValue(_perPlayer) is false)
            {
                reason = "Waiting: your player data is still loading";
                return false;
            }

            object? identity = FnsReflect.Get(_players, _identityMember);
            object? result = identity == null ? null : FnsReflect.Invoke(_getData, _perPlayer, identity);
            if (result == null || Palette(result) is not IList)
            {
                reason = "Waiting: no paint palette for your player yet";
                return false;
            }

            data = result;
            reason = string.Empty;
            return true;
        }
        catch (Exception error)
        {
            FnsUi.Session.LogOnce("palette-read:" + error.GetType().Name, "Reading the palette failed: " + error.GetType().Name + ": " + error.Message);
            reason = "Waiting: your paint palette is not readable yet";
            return false;
        }
    }

    /// <summary>Finds the session's per-player data and local identity components.</summary>
    private void Bind(Session session)
    {
        _perPlayer = null;
        _players = null;
        _getData = null;
        _isReplicated = null;
        _unsupported = null;
        try
        {
            EnsureStatics();
            Type perPlayerClient = FnsReflect.Type(PerPlayerClientType, "Game2.Simulation");
            Type perPlayer = FnsReflect.Type(PerPlayerType, "Game2.Simulation");
            Type identityProvider = FnsReflect.Type(IdentityProviderType, "Game2.Simulation");
            object? fallbackPlayers = null;
            if (FnsReflect.Get(session.SessionComponents, "Components") is IEnumerable components)
            {
                foreach (object? component in components)
                {
                    if (component == null)
                        continue;

                    Type type = component.GetType();
                    if (_perPlayer == null && perPlayerClient.IsAssignableFrom(type))
                        _perPlayer = component;

                    if (_players == null && type.FullName == ClientPlayersType)
                        _players = component;
                    else if (fallbackPlayers == null && identityProvider.IsAssignableFrom(type))
                        fallbackPlayers = component;
                }
            }

            _identityMember = "LocalPlayerIdentity";
            if (_players == null && fallbackPlayers != null)
            {
                _players = fallbackPlayers;
                _identityMember = "LocalIdentity";
            }

            MethodInfo? generic = perPlayer.GetMethod("GetPerPlayerData");
            _getData = generic?.MakeGenericMethod(M.DataType!);
            _isReplicated = perPlayerClient.GetProperty("IsReplicated");
            bool complete = _perPlayer != null && _players != null && _getData != null;
            if (complete || !_bindLogged)
            {
                // Once per session (and once more when it completes): this path replaces the plugin's PaintData hook.
                PickerLog.Info("Palette access " + (complete ? "ready" : "waiting") + ": per-player data " + (_perPlayer?.GetType().Name ?? "missing") +
                               ", local player " + (_players?.GetType().Name ?? "missing") + " (" + _identityMember + ")" +
                               (_getData == null ? ", GetPerPlayerData missing" : string.Empty));
                _bindLogged = true;
            }
        }
        catch (Exception error)
        {
            _unsupported = "Unavailable on this game build (" + error.GetType().Name + "); see the SE2 log";
            FnsUi.Session.LogOnce("bind:" + error.GetType().Name, "Palette access unavailable: " + error.GetType().Name + ": " + error.Message);
        }
    }

    private static void EnsureStatics()
    {
        if (M.SetPaintColor != null)
            return;

        M.DataType = FnsReflect.Type(PerPlayerDataType, "Game2.Simulation");
        foreach (MethodInfo m in M.DataType.GetMethods(BindingFlags.Public | BindingFlags.Static))
            if (m.Name == "SetPaintColor" && m.GetParameters().Length == 3)
                M.SetPaintColor = m;

        if (M.SetPaintColor == null)
            throw new MissingMemberException(M.DataType.Name, "SetPaintColor(Session, ColorHSV, int)");

        EnsureConversions();
    }

    private static void EnsureConversions()
    {
        if (M.ToHsv != null && M.ToAvalonia != null)
            return;

        M.AvaloniaColor = FnsReflect.Avalonia("Avalonia.Media.Color");
        Type extensions = FnsReflect.Type("Keen.VRage.UI.Shared.Extensions.AvaloniaMathExtensions", "VRage.UI.Shared");
        foreach (MethodInfo m in extensions.GetMethods(BindingFlags.Public | BindingFlags.Static))
        {
            ParameterInfo[] ps = m.GetParameters();
            if (ps.Length != 1)
                continue;

            if (m.Name == "ToHSV" && ps[0].ParameterType == M.AvaloniaColor)
                M.ToHsv = m;
            else if (m.Name == "ToAvalonia" && ps[0].ParameterType == typeof(ColorHSV))
                M.ToAvalonia = m;
        }

        if (M.ToHsv == null || M.ToAvalonia == null)
            throw new MissingMemberException(extensions.Name, "ToHSV(Color) / ToAvalonia(ColorHSV)");
    }

    /// <summary>Game members found by reflection (KN023: state lives in this singleton, not in loose statics).</summary>
    private sealed class GameMembers
    {
        public Type? DataType;

        public MethodInfo? SetPaintColor;

        public MethodInfo? ToHsv;

        public MethodInfo? ToAvalonia;

        public Type? AvaloniaColor;
    }

    private sealed class PendingCheck
    {
        public PendingCheck(DateTime due, string source, List<KeyValuePair<int, ColorHSV>> slots)
        {
            Due = due;
            Source = source;
            Slots = slots;
        }

        public DateTime Due { get; }

        public string Source { get; }

        public List<KeyValuePair<int, ColorHSV>> Slots { get; }
    }
}
