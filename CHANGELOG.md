# Changelog

Tags: `plugin-vX.Y.Z` for the Pulsar plugin (earlier plugin releases were tagged `vX.Y.Z`; their notes are in
`artifacts/` and the GitHub releases) and `mod-vX.Y.Z` for the scripted vanilla mod.

## mod-v1.1.0 (first build uploaded and withdrawn 2026-12-15; reworked since, not uploaded yet)

- Palette screen: presets show their colours; SE2 Default can be applied from there ("Apply to all slots"), as in the
  plugin. A settings file problem is shown there too.
- Settings shows the checked game build when the running one differs.
- The mod now has every function of the plugin.
- Windows reworked after a usability review: all 14 slots show at once in two columns; buttons that cannot act are off;
  typed codes are cleared once they are used, so they cannot undo a preset applied later; saving over a preset and
  deleting one ask first; settings use check boxes; the hotkey is set by pressing it; plainer messages.
- The code in the slot editor is readable when the editor opens (it was dark text on a blue selection).
- Stock colours keep the game's exact value when their code is typed, loaded or saved in a preset (#B20808 became
  #B20707 before), and saving a slot unchanged no longer shifts it. The plugin still rounds them.
- Mod UI kit 0.3.0: round menu, white typed text.
- Tested in vanilla SE2 4.1.1.97 without Pulsar (2026-12-15, simulated keys and clicks). Multiplayer not validated.

## mod-v1.0.0 (Workshop item 3856020270, uploaded Private for testing 2026-12-13)

First version of **FNS Paint Gun Color Picker**, the scripted vanilla mod (needs `-loadScripts`, script-only).

- FNS radial on Ctrl+Alt+Home: Edit, Palette, Apply, Presets, Wheel, Settings.
- Stock paint wheel: middle-click a colour to type its hex code; Presets button in the centre.
- Hex entry with "Exact" / "Stored as" previews, presets (save, apply, delete, fill the inputs), built-in SE2 Default.
- Hotkey changeable or off; colour wheel extension on/off; debug logging with 2 s confirmation of sent slots.
- Settings file `%AppData%\SpaceEngineers2\FNS\PaintGunColorPicker\settings.json` (plugin-compatible presets).
- No Harmony: per-player palette data and polling of open screens replace the plugin's two patches.
- Tested in vanilla SE2 4.1.1.97 with `-loadScripts` (owner, 2026-12-13). Multiplayer not validated.
