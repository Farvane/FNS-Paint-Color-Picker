# Workshop: FNS Paint Gun Color Picker (vanilla mod)

Upload with FNS Dev MCP `workshop_publish` only (never Mod Hub: its uploads leave `Scripts/` out). The Mod Hub
project has no Mod Hub metadata, so pass these every time:

- project: `FNS Paint Gun Color Picker`
- title: `FNS Paint Gun Color Picker`
- summary: the text of `description.txt` (about 1.5 kB; the metadata record is about 3 kB of SE2's 5,000)
- tags: `["ModTagOther"]` (Mod Hub has no script tag)
- preview: `workshop/thumbnail.jpg` (1920 x 1080, A2 layout, function thumbnail like Studio Lighting and Build Tools:
  an industrial colour-standard chart of FNS palette colours in tint, base and shade, the OPC Orange chip framed
  and a Command Bay seat painted OPC Orange; badge "REQUIRES -LOADSCRIPTS"). `make_thumbnail_recipe.py` writes
  `thumbnail-recipe.json`; `workshop_thumbnail` renders it (FNS-Dev-MCP f3d0985 or later)
- version: `1.1.0`; change note: "The Palette window shows all slots at once, presets show their colours, and any preset can be applied from there. The typed code is readable, stock colours keep their exact value, saving over or deleting a preset asks first, and the hotkey is set by pressing it."
- v1.0.0 (2026-12-13): first release. A first v1.1.0 build was uploaded and withdrawn 2026-12-15; the final v1.1.0, tested without Pulsar, was uploaded later that day (item is Public).
- v1.1.1 (2026-12-17): mod UI kit 0.4.0, switching to a world with a different mod list no longer needs a game restart. Uploaded with workshop_publish; the item stays Public.
- v1.2.0 (2026-12-20): FNS screen look (card beside the menu, framed windows), toolbar buttons, mod UI kit 0.5.1. Owner playtest passed and code review done before the upload. Uploaded with workshop_publish; the item stays Public.
- v1.2.1 (2026-12-20): mod UI kit 0.5.2 (the kit FNS PiP uses; only the windows' footer tag is wider). Smoke-tested in vanilla SE2 with all three FNS scripted mods. Uploaded with workshop_publish; the item stays Public.
- v1.2.2: mod UI kit 0.5.4 (FNS-Dev-MCP d8c3c0e): large menu drawings are split so they cannot crash the game's UI drawing (found in FNS PiP; never seen in this mod). Tested in vanilla SE2 4.1.1.97 with all five menu mods loaded. Committed, not uploaded yet (2026-12-25: the upload dialog closed without a Yes).

State: uploaded 2026-12-13 for testing as Workshop item 3856020270 (Private then, Public by 2026-12-15; 25 files with the 16 scripts),
https://steamcommunity.com/sharedfiles/filedetails/?id=3856020270. Later uploads update this item and keep the visibility
set on Steam.
Preview: badge wording chosen by the owner (2026-12-13); colour-standard chart with OPC Orange selected chosen
2026-12-14 (the colour-wheel version was rejected as childish).
