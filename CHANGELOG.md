# Changelog

Tags: `plugin-vX.Y.Z` for the Pulsar plugin (earlier plugin releases were tagged `vX.Y.Z`; their notes are in
`artifacts/` and the GitHub releases) and `mod-vX.Y.Z` for the scripted vanilla mod.

## mod-v1.2.2 (2026-12-25): mod UI kit 0.5.4

- Mod UI kit 0.5.4 (FNS-Dev-MCP d8c3c0e): large menu drawings are split so they cannot crash the game's UI drawing (found in FNS PiP; never seen in this mod). Tested in vanilla SE2 4.1.1.97 with all five menu mods loaded.

## mod-v1.2.1 (2026-12-20): mod UI kit 0.5.2

- Mod UI kit 0.5.2 (FNS-Dev-MCP ddffa45), the kit FNS PiP moved onto. For this mod: the footer tag of its windows is at least 60 wide; nothing else changes (the new radial options and the block-screen fix are not used here).

## mod-v1.2.0 (2026-12-20): FNS screen look and toolbar buttons, mod UI kit 0.5.1

- The radial and the windows wear the FNS screen look (cut plates, a card that says what each item does, framed
  windows with the Circle F).
- Five toolbar buttons (G-screen: FNS Tools > Paint Gun Color Picker): the menu, Edit selected colour, Palette window,
  the Apply preset ring and Wheel on/off. Their ids are saved in worlds; never rename them.
- Owner playtest passed 2026-12-20 in vanilla SE2 4.1.1.97 with `-loadScripts`, all three FNS scripted mods together; checked by script before and after a code review (kit 0.5.1).

## mod-v1.1.1 (2026-12-17): mod UI kit 0.4.0

- Kit 0.4.0 (2026-12-17): SE2 4.1.1.97 never clears compiled mod scripts, so on kit 0.3.0 a second world with a different mod list in the same game session failed ("World could not be loaded"; log "same key ... Key: Client"). The kit now releases the mod's scripts when the game unloads it. Tested in vanilla SE2 4.1.1.97 with `-loadScripts`, four worlds in one session from world mod lists (Paint picker, Paint picker + another FNS mod, none, Paint picker): "scripts released for reloading" at each change, the kit started again on each load, the hotkey opened the radial from the new copy only, nothing answered in the world without the mod, no load errors. A launch without the live test tool reached the main menu with the mod mounted and logged only the usual mount warning (contentcache.vrb not in the project root); no world was loaded there, so the scripts were not run without the live tool. Version check (2026-12-17): the v1.1.1 build logs "mod v1.1.1 loaded" in a world with all three FNS scripted mods, its hotkey opens the menu, and the scripts are released and loaded again after a world without mods.

## mod-v1.1.0 (uploaded 2026-12-15; replaces a first build withdrawn the same day)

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
