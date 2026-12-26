# Notes for AI agents (and people)

OpenFun60 configures MonsGeek FUN60 keyboards over USB HID. C# on .NET Framework 4.8, no third-party libraries. It works; treat it as a base to build on.

## Before touching a real keyboard

- **Never send command 0x7F (bootloader) or 0x01 (factory reset).** Don't add firmware flashing.
- Don't try unknown commands on a keyboard. A wrong guess can overwrite settings or start wireless pairing.
- Develop against the simulated keyboard first (`--fake`). Ask the owner before you write to a real one, and make a backup.
- Write only to the active profile. Writing to another one overwrites it. `Keyboard.Apply` takes care of this, so don't bypass it.
- Read back everything you write. The keyboard drops commands while it is storing something.
- Keep the permission step for untested models (`Model.Allowed`). An agent must not give that permission itself.
- **No unannounced flashing lights.** More than three flashes per second (WCAG 2.3.1) can trigger seizures. Live effects go through the limits in `EffectPainter`; don't loosen them. The kind `flash` is the only exception: it is marked, and stays off until the user confirms a warning in the app. Never confirm it for them. Previews must not move by themselves.
- **Colours a person sees or picks are screen colours, colours in settings are light values.** Convert with `LedColor`.
- **`FreeLight` is only for firmware v306 of model 2307.** It writes to fixed places in the keyboard's working memory. Never loosen `Fits`, and never give the permission (`FreeLight.Allow`) for the user.
- **Shortcuts are the user's.** Never set, move or remove one as a side effect of something else. Warn before a key loses its job.
- **Light and sleep timers belong to a profile.** The keyboard has only one set, so whatever changes it must also call `ProfileLights.Set`.
- **Previews must show what the keyboard really does.** Built-in effects play recordings (`BuiltIn.cs`, `effects.gz`). Draw them with `LightGrid`, which follows the firmware's own rules (see "Drawing live" in `docs/PROTOCOL.md`).
- Backups, `labels.txt`, `profiles.txt`, `apps.txt` and macros in the `data` folder are private. Never commit them.

## Layout

| Path | Content |
|---|---|
| `docs/PROTOCOL.md` | The protocol, including known traps. Read this first. |
| `src/Core/Keyboard.cs` | Commands, reading, checked writes |
| `src/Core/Hid.cs`, `Dongle.cs` | USB cable and 2.4 GHz dongle |
| `src/Core/Models.cs` | Supported models and their key numbers |
| `src/Core/Snap.cs` | A complete configuration, and the backup format |
| `src/Core/Edit.cs` | Changes spanning several tables, descriptions, key names |
| `src/Core/Fake.cs` | Simulated keyboard with the real one's quirks |
| `src/Core/LiveEffect.cs` | Effects drawn by the app: presets, painting, flash limits |
| `src/App/FxPage.cs`, `FxStudio.cs`, `FxEditorHead.cs` | FX page; drawing animations and pictures; saving and triggers |
| `src/Core/Drawing.cs` | Full-colour still pictures |
| `src/App/BuiltIn.cs` | The keyboard's own effects and their previews |
| `src/Core/FreeLight.cs` | Any key in any colour, live |
| `src/Core/Shelf.cs`, `src/App/ProfileMenu.cs` | Profiles beyond the four on the keyboard |
| `src/Core/Shortcuts.cs`, `src/App/ShortcutWindow.cs` | Fn shortcuts of profiles |
| `src/Core/Places.cs` | Order of the profile list, nothing else |
| `src/Core/ProfileLights.cs` | Light and sleep timers per profile |
| `src/Core/BatteryLog.cs`, `src/App/BatteryWatch.cs`, `BatteryPage.cs` | Battery log: runs and estimates; recording; page with the chart. Must never cause radio traffic or save which keys were pressed |
| `src/Core/AppRules.cs`, `src/App/AppWatch.cs`, `AppsCard.cs` | Profiles for games and apps: the user's list; watching and switching; its settings. Never add programs unasked, and never override a switch made by hand |
| `src/App` | Window, tray icon, and running the effects (`EffectRunner.cs`) |
| `mcp` | MCP server: `Program.cs` protocol, `Tools.cs` tools |

## Build and check

    dotnet build OpenFun60.csproj -c Release -o dist
    dotnet build mcp -c Release -o dist

- `dist/OpenFun60.exe --fake` runs the app with a simulated keyboard. Add `--model 2306` to simulate another model.
- `dist/OpenFun60.exe --shots <folder>` opens every page in demo mode, saves pictures, and writes `result.txt`. Expect `apply=True pending=0 error= lost=1 afterRestore=0 remapBack=True`. It also goes through the studio and writes `studio.txt` and `apps.txt`; no line may start with FAIL. To save time, copy the program to two folders and run `--shots <folder> pages` and `--shots <folder> apps` side by side.
- `dist/OpenFun60.Mcp.exe --fake --data <empty folder>` runs the MCP server without a keyboard. It speaks JSON-RPC, one message per line.

The app and the MCP server share a lock, the saved state and the backups. Keep it that way, or they overwrite each other's changes.

## Adding a model

1. Find its device ID (bytes 1-2 of the answer to `8F`) and its factory key table.
2. If only key numbers differ, add it to `Model.All` with `Tested = false`.
3. If the layout differs, it also needs its own key positions in `LayoutData.cs`.
4. Teach `Fake.cs` any new quirk, test there, then read from the real keyboard, and only then write one key and read it back.
