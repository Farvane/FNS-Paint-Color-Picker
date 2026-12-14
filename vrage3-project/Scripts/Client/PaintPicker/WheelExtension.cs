// FNS Paint Gun Color Picker (vanilla mod): extends the paint gun's stock colour wheel (UI_STANDARDS section 4 allows
// extending this stock menu): middle-click a colour to type its hex code, and a Presets button in the wheel's empty
// centre. Replaces the plugin's Harmony postfix on the QuickMenuScreen constructor: every frame the mod looks through
// SharedUIComponent._activeScreenHandles for an open QuickMenuScreen (the game opens it there, Top layer) and attaches
// once per screen instance. Other tools' quick menus are left alone. All by reflection (Builder-safe).
#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Fns.ModUi;
using Keen.VRage.Library.Mathematics;

namespace Farvane.PaintColorPicker.Mod;

/// <summary>The middle-click editor and centre Presets button on the stock paint wheel.</summary>
internal sealed class WheelExtension
{
    private const string QuickMenuScreenType = "Keen.Game2.Client.UI.Library.Controls.QuickMenu.QuickMenuScreen";
    private const string PaintMenuType = "Keen.Game2.Client.GameSystems.Toolbars.PaintTool.PaintToolMenuScreenViewModel";
    private const string ColorPanelType = "Keen.Game2.Client.UI.Library.Controls.RadialMenu.ColorRadialMenuPanel";
    private const string RadialMenuType = "Keen.Game2.Client.UI.Library.Controls.RadialMenu.RadialMenu";

    private readonly FnsUi _ui;
    private readonly Action<int, Action<ColorHSV>> _editSlot;
    private readonly Action<Action<Dictionary<int, ColorHSV>>> _openPresets;
    private readonly List<Tracked> _tracked = new List<Tracked>();
    private bool _broken;

    /// <param name="editSlot">Opens the slot editor above the wheel; the callback recolours the slice.</param>
    /// <param name="openPresets">Opens the presets screen above the wheel; the callback recolours applied slices.</param>
    public WheelExtension(FnsUi ui, Action<int, Action<ColorHSV>> editSlot, Action<Action<Dictionary<int, ColorHSV>>> openPresets)
    {
        _ui = ui;
        _editSlot = editSlot;
        _openPresets = openPresets;
    }

    /// <summary>On unless turned off in settings or the Pulsar plugin owns the wheel.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Per frame: attach to a newly opened paint wheel; show the centre button only on its colour layer.</summary>
    public void Tick()
    {
        if (_broken)
            return;

        try
        {
            for (int i = _tracked.Count - 1; i >= 0; i--)
                if (!_tracked[i].Screen.TryGetTarget(out _))
                    _tracked.RemoveAt(i);

            object? screen = Enabled ? OpenQuickMenu() : null;
            foreach (Tracked tracked in _tracked)
            {
                if (tracked.Centre != null && tracked.Screen.TryGetTarget(out object? s))
                    FnsReflect.Set(tracked.Centre, "IsVisible", Enabled && ReferenceEquals(s, screen) && TryGetColorLayer(s, out _, out _));
            }

            if (screen == null)
                return;

            Tracked? current = Find(screen);
            if (current == null)
            {
                current = new Tracked(screen);
                _tracked.Add(current);
                AttachPointer(current);
            }

            // The view model may arrive after the screen opens; only the paint tool's menu gets the button.
            if (!current.CentreTried && FnsReflect.Get(screen, "DataContext")?.GetType().FullName == PaintMenuType)
            {
                current.CentreTried = true;
                current.Centre = AddCentre(screen);
                PickerLog.Debug("Paint tool wheel opened; Presets button " + (current.Centre == null ? "not added" : "added"));
                if (current.Centre != null)
                    FnsReflect.Set(current.Centre, "IsVisible", TryGetColorLayer(screen, out _, out _));
            }
        }
        catch (Exception error)
        {
            _broken = true;
            PickerLog.Info("Colour wheel extension turned off for this session: " + error.GetType().Name + ": " + error.Message);
        }
    }

    /// <summary>Recolours slices in place so the open wheel matches what was sent.</summary>
    private static void ShowColors(object screen, object layer, Dictionary<int, ColorHSV> colors)
    {
        List<object> panels = ColorPanels(layer);
        if (FnsReflect.Get(layer, "RadialMenuPanels") is not IList all)
            return;

        Type panelType = FnsReflect.Type(ColorPanelType, "Game2.Client");
        int shown = 0;
        foreach (KeyValuePair<int, ColorHSV> slot in colors)
        {
            if (slot.Key < 0 || slot.Key >= panels.Count)
            {
                PickerLog.Debug("Wheel has no slice for slot " + (slot.Key + 1) + " (" + panels.Count + " colour slices)");
                continue;
            }

            object old = panels[slot.Key];
            int position = all.IndexOf(old);
            if (position < 0)
                continue;

            // Vanilla locates the slot by exact HSV equality when a slice is selected, so a new panel carries the colour.
            object replacement = FnsReflect.New(panelType, slot.Value);
            foreach (string property in new[] { "DisplayName", "Icon", "HoverIcon", "IsEnabled" })
            {
                PropertyInfo? p = panelType.GetProperty(property, FnsReflect.Any);
                if (p != null && p.CanWrite)
                    p.SetValue(replacement, p.GetValue(old));
            }

            all[position] = replacement;
            shown++;
        }

        PickerLog.Debug("Recoloured " + shown + " of " + colors.Count + " wheel slice(s)");
        if (shown > 0)
            Redraw(screen, layer);
    }

    // The wheel control builds its slices in Draw() and does not watch the panel list, so it is redrawn explicitly.
    private static void Redraw(object screen, object layer)
    {
        try
        {
            Type extensions = FnsReflect.Type("Avalonia.VisualTree.VisualExtensions", "Avalonia.Base");
            MethodInfo? descendants = null;
            foreach (MethodInfo m in extensions.GetMethods(BindingFlags.Public | BindingFlags.Static))
                if (m.Name == "GetVisualDescendants" && m.GetParameters().Length == 1)
                    descendants = m;

            if (descendants == null || descendants.Invoke(null, new[] { screen }) is not IEnumerable visuals)
                throw new MissingMemberException("VisualExtensions", "GetVisualDescendants");

            int redrawn = 0;
            foreach (object? visual in visuals)
            {
                if (visual == null || visual.GetType().FullName != RadialMenuType)
                    continue;

                FieldInfo? model = visual.GetType().GetField("_viewModel", FnsReflect.Any);
                if (!ReferenceEquals(FnsReflect.Get(visual, "DataContext"), layer) && !ReferenceEquals(model?.GetValue(visual), layer))
                    continue;

                MethodInfo draw = visual.GetType().GetMethod("Draw", FnsReflect.Any, null, Type.EmptyTypes, null)
                    ?? throw new MissingMemberException("RadialMenu", "Draw");
                draw.Invoke(visual, null);
                redrawn++;
            }

            if (redrawn == 0)
                PickerLog.Info("Wheel redraw: no wheel control bound to the colour layer; colours update when the wheel reopens");
            else
                PickerLog.Debug("Redrew " + redrawn + " wheel control(s)");
        }
        catch (Exception error)
        {
            PickerLog.Failed("Wheel redraw", error);
        }
    }

    /// <summary>The colour layer of the paint tool's wheel, when it is the active layer.</summary>
    private static bool TryGetColorLayer(object screen, out object layer, out string reason)
    {
        layer = null!;
        object? menu = FnsReflect.Get(screen, "DataContext");
        if (menu?.GetType().FullName != PaintMenuType)
        {
            reason = "quick menu is not the paint tool's (" + (menu?.GetType().Name ?? "no view model") + ")";
            return false;
        }

        object? active = FnsReflect.Get(menu, "ActiveLayer");
        if (active == null)
        {
            reason = "paint tool menu has no active layer";
            return false;
        }

        if (ColorPanels(active).Count == 0)
        {
            reason = "active layer has no colour slices";
            return false;
        }

        layer = active;
        reason = string.Empty;
        return true;
    }

    // Vanilla builds the colour layer as [Return, palette[0], palette[1], ...].
    private static List<object> ColorPanels(object layer)
    {
        var panels = new List<object>();
        if (FnsReflect.Get(layer, "RadialMenuPanels") is IEnumerable all)
            foreach (object? panel in all)
                if (panel != null && panel.GetType().FullName == ColorPanelType)
                    panels.Add(panel);

        return panels;
    }

    private object? OpenQuickMenu()
    {
        object? shared = _ui.SharedUi();
        if (shared == null || FnsReflect.Get(shared, "_activeScreenHandles") is not IList handles)
            return null;

        foreach (object? handle in handles)
        {
            if (handle == null)
                continue;

            object? view = FnsReflect.Get(handle, "ScreenView");
            if (view != null && view.GetType().FullName == QuickMenuScreenType)
                return view;
        }

        return null;
    }

    private Tracked? Find(object screen)
    {
        foreach (Tracked tracked in _tracked)
            if (tracked.Screen.TryGetTarget(out object? s) && ReferenceEquals(s, screen))
                return tracked;

        return null;
    }

    private void AttachPointer(Tracked tracked)
    {
        if (!tracked.Screen.TryGetTarget(out object? screen))
            return;

        Type inputElement = FnsReflect.Avalonia("Avalonia.Input.InputElement");
        object routedEvent = inputElement.GetField("PointerReleasedEvent", BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
            ?? throw new MissingMemberException("InputElement", "PointerReleasedEvent");
        Type args = FnsReflect.Avalonia("Avalonia.Input.PointerReleasedEventArgs");
        Type handlerType = typeof(EventHandler<>).MakeGenericType(args);
        var relay = new FnsEventRelay((_, e) => OnPointerReleased(tracked, e));
        Delegate handler = Delegate.CreateDelegate(handlerType, relay, typeof(FnsEventRelay).GetMethod(nameof(FnsEventRelay.Handle))!);

        MethodInfo? add = null;
        foreach (MethodInfo m in screen.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
        {
            ParameterInfo[] ps = m.GetParameters();
            if (m.Name == "AddHandler" && !m.IsGenericMethodDefinition && ps.Length == 4 && ps[1].ParameterType == typeof(Delegate))
                add = m;
        }

        if (add == null)
            throw new MissingMemberException("Interactive", "AddHandler(RoutedEvent, Delegate, RoutingStrategies, bool)");

        object bubble = FnsAvalonia.Enum("Interactivity.RoutingStrategies", "Bubble");
        add.Invoke(screen, new[] { routedEvent, handler, bubble, true });
    }

    private void OnPointerReleased(Tracked tracked, EventArgs e)
    {
        if (!Enabled || FnsReflect.Get(e, "InitialPressMouseButton")?.ToString() != "Middle")
            return;

        if (!tracked.Screen.TryGetTarget(out object? screen))
            return;

        if (!TryGetColorLayer(screen, out object layer, out string reason))
        {
            PickerLog.Debug("Middle-click ignored: " + reason);
            return;
        }

        object? hovered = FnsReflect.Get(layer, "HoveredItem");
        if (hovered == null || hovered.GetType().FullName != ColorPanelType)
        {
            PickerLog.Debug("Middle-click ignored: no colour slice hovered (" + (hovered?.GetType().Name ?? "nothing") + ")");
            return;
        }

        int slot = ColorPanels(layer).IndexOf(hovered);
        if (slot < 0)
        {
            PickerLog.Debug("Middle-click ignored: hovered slice is not in the colour layer");
            return;
        }

        FnsReflect.Set(e, "Handled", true);
        PickerLog.Debug("Middle-click on wheel slot " + (slot + 1));
        _editSlot(slot, color => ShowColors(screen, layer, new Dictionary<int, ColorHSV> { [slot] = color }));
    }

    private void OpenPresets(Tracked tracked)
    {
        if (!tracked.Screen.TryGetTarget(out object? screen))
        {
            PickerLog.Info("Presets button: the colour wheel has already closed");
            return;
        }

        if (!TryGetColorLayer(screen, out object layer, out string reason))
        {
            PickerLog.Info("Presets button: " + reason);
            return;
        }

        PickerLog.Debug("Presets button clicked; " + ColorPanels(layer).Count + " colour slices");
        _openPresets(colors => ShowColors(screen, layer, colors));
    }

    // Overlays the wheel's empty centre without changing vanilla controls.
    private object? AddCentre(object screen)
    {
        Tracked tracked = Find(screen)!;
        object presets = FnsAvalonia.Button("Presets", () => OpenPresets(tracked));
        FnsAvalonia.Align(presets, "Center");
        object hint = FnsAvalonia.Text("Middle-click a colour\nto type a hex code", FnsTokens.BodySize, FnsTokens.TextPrimary);
        FnsReflect.Set(hint, "TextAlignment", FnsAvalonia.Enum("Media.TextAlignment", "Center"));
        FnsReflect.Set(hint, "Opacity", 0.8);
        FnsReflect.Set(hint, "IsHitTestVisible", false);
        object centre = FnsAvalonia.Stack(presets, hint);
        FnsAvalonia.Align(centre, "Center", "Center");
        FnsReflect.Set(centre, "IsVisible", false);

        object? content = FnsReflect.Get(screen, "Content");
        Type panel = FnsReflect.Avalonia("Avalonia.Controls.Panel");
        if (content != null && panel.IsInstanceOfType(content))
        {
            FnsAvalonia.Add(content, centre);
            return centre;
        }

        if (content != null && FnsReflect.Avalonia("Avalonia.Controls.Control").IsInstanceOfType(content))
        {
            FnsReflect.Set(screen, "Content", null);
            object grid = FnsAvalonia.Control("Controls.Grid");
            FnsAvalonia.Add(grid, content);
            FnsAvalonia.Add(grid, centre);
            FnsReflect.Set(screen, "Content", grid);
            return centre;
        }

        PickerLog.Info("Quick menu layout not recognised (" + (content?.GetType().Name ?? "empty") + "); Presets button unavailable");
        return null;
    }

    private sealed class Tracked
    {
        public Tracked(object screen)
        {
            Screen = new WeakReference<object>(screen);
        }

        public WeakReference<object> Screen { get; }

        public bool CentreTried { get; set; }

        public object? Centre { get; set; }
    }
}
