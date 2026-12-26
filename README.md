# OpenFun60: open-source MonsGeek FUN60 Ultra keyboard software

**Provided to you with love from inarisound ❤️**

A small, offline alternative to the MonsGeek driver for the **MonsGeek FUN60 Ultra** magnetic keyboard on Windows: remap keys, record macros, set RGB lighting, actuation and Rapid Trigger. You can do everything in the app. If you use an AI agent, the included MCP server lets it set up the keyboard for you.

No account, no installer, no background service, no network access. Two small exe files.

![The Keys page](docs/keys.png)

*All pictures show the demo mode with a simulated keyboard.*

> **Unofficial.** Not made or endorsed by MonsGeek. Tested on one keyboard: the FUN60 Ultra with device ID 2307 and firmware v306. Support for other FUN60 versions is experimental, see [Other models](#other-models). Use it at your own risk.

## Why

**To debloat it.** The original driver ran five processes with about 325 MB of memory in total, and wants a login for some features. OpenFun60 is one process: about 90 MB with its window open, about 11 MB in the tray, and nothing at all if you close it, because the settings live in the keyboard. (Measured on one PC, with driver version 500.1.101.)

**To stop losing settings.** Shortcuts and profiles on this keyboard sometimes seemed to vanish. Working out how it talks to the PC turned up several reasons:

- **Fn+G/H/J/K switches between the four profiles.** One slip, and all your shortcuts appear to be gone.
- **Writing to a profile that isn't active overwrites it** with the active one. That is a firmware bug.
- **Macros sent to odd slot numbers are silently dropped.**
- **Settings sent too quickly are dropped** while the keyboard is still storing the previous ones.

OpenFun60 works around all of these, reads every change back from the keyboard to check it, and keeps backups.

## A working starting point

It works as it is, and it is also meant as a base to build on. The keyboard's protocol is written down in [docs/PROTOCOL.md](docs/PROTOCOL.md), so nobody has to work it out again. Take the code, change what you like, and add your own keyboard or features.

If you use an AI agent for that, whichever one, start it in this folder: [AGENTS.md](AGENTS.md) tells it how the project is built, how to test without a keyboard, and which commands it must never send.

## See which key is which

Press a key and it lights up on screen, with what it does. This includes Fn, remapped and disabled keys, because the app reads how deep each key is pressed. You can enter your own keycap labels too.

![Pressed keys lighting up in the app](docs/keypress.gif)

## What it does

- Remap keys on any number of profiles and the Fn layer: shortcuts, media, mouse, macros. The keyboard holds four profiles, the app swaps in the others
- A light, sleep timers and a Fn shortcut of your choice for every profile, with a warning when a key is already used
- **Battery saver** preset for new profiles, see [Longer battery life](#longer-battery-life)
- Actuation point, Rapid Trigger, DKS, tap-hold, toggle, snap and switch calibration
- Lighting effects, per-key colours, lights that follow music or the screen
- FX library with previews of all 20 built-in effects, taken from what the firmware really draws. Search, preview on hover, use with one click. Every effect keeps its own colour
- Studio for your own effects: draw animations frame by frame on the on-screen keyboard, any key in any colour (timeline, undo, blend, show previous frame), or still pictures. Choose when they play: always, while typing, on a key press, around the key, or walking to it
- **Switches profile with your games and apps**, if you want: choose a profile for each program, or one for everything that fills the screen. It switches back when you close it. See [Profiles for games and apps](#profiles-for-games-and-apps)
- Works by USB cable and through the 2.4 GHz dongle
- Automatic backups, and optional restore when settings go missing
- Shows the keys you press, including Fn, and what they do
- Your own keycap labels and profile names
- Battery level in the window and the tray
- **Battery log** (off by default): compare how long the battery lasts with different profiles and lights, see [Longer battery life](#longer-battery-life)
- Hidden in the tray it used about 11 MB of RAM on the test PC, and next to no CPU time while none of its own effects was running

| | |
|---|---|
| **Performance:** how deep each key registers | **Lighting:** effects and per-key colours |
| ![Performance page](docs/performance.png) | ![Lighting page](docs/lighting.png) |
| **FX:** previews of every effect | **Studio:** draw your own, frame by frame |
| ![FX page](docs/fx.png) | ![The studio](docs/studio.png) |
| **Macros:** record or type them | **Backups:** made after every save |
| ![Macros page](docs/macros.png) | ![Backups page](docs/backups.png) |
| **Settings:** protection against lost settings, sleep timers | **Profiles:** as many as you like |
| ![Settings page](docs/settings.png) | ![Profile list](docs/profiles.png) |

**Battery:** how long the battery lasts with different settings. The numbers in this picture are made up to show the page, they are not measurements.

![Battery page](docs/battery.png)

## Get started

1. Download the zip from [Releases](../../releases/latest) and unpack it into a folder you can write to.
2. Close the MonsGeek driver, also from the tray. Two programs writing at once can corrupt settings.
3. Connect the keyboard by cable or dongle and start `OpenFun60.exe`. It makes a full backup first.
4. Change something and click **Save to keyboard**.

The exe isn't code-signed, so Windows SmartScreen may warn about it. You can also build it yourself, see below. It needs Windows 10 or 11 with .NET Framework 4.8 (included in current versions).

Keys, travel settings and one light live in the keyboard and work without the app. It has to run (the tray is enough) for animations, for profiles kept on the PC, and to switch light and sleep timers with the profile.

`OpenFun60.exe --fake` starts a demo with a simulated keyboard.

## Let an AI agent do it (optional)

**You don't need an AI subscription.** The app does everything on its own. This part is only for people who already use an AI agent.

`OpenFun60.Mcp.exe` is a standard local [MCP](https://modelcontextprotocol.io) server (stdio). It isn't tied to Claude: any agent that supports local MCP servers should work, including ones that run local models. It has been tested with Claude Code and with the official MCP Python SDK.

Many programs (for example Cursor, Claude Desktop, Gemini CLI and LM Studio) use this format in their MCP settings:

    {
      "mcpServers": {
        "openfun60": { "command": "C:\\path\\to\\OpenFun60.Mcp.exe" }
      }
    }

Claude Code:

    claude mcp add openfun60 -- "C:\path\to\OpenFun60.Mcp.exe"

Codex, in `config.toml`:

    [mcp_servers.openfun60]
    command = 'C:\path\to\OpenFun60.Mcp.exe'

For other programs, check their documentation for adding a local (stdio) MCP server.

Then ask for things like:

- "Make Caps Lock act as Fn when held, and Fn+WASD the arrow keys."
- "Copy profile 1 to profile 3 and make it a gaming profile with Rapid Trigger."
- "Show me what's on profile 2."
- "Make me a battery saver from my typing profile."
- "How do my battery runs compare?"

For the first one, this is what the server reports back to the agent (from the simulated keyboard):

    Saved to the keyboard and checked:
    - Profile 2, Caps: tap-hold: tap = Caps Lock, hold = Fn after 200 ms (was normal)
    - Fn+W (Windows): Disabled -> Up
    - Fn+A (Windows): Disabled -> Left
    - Fn+S (Windows): Disabled -> Down
    - Fn+D (Windows): Disabled -> Right

It can preview changes, checks and backs up every write, and shares backups with the app. It can't reset, calibrate or flash the keyboard. Macros can be read by any program, so never put passwords in them.

## Profiles for games and apps

Under **Settings**, or with the dots next to a profile in the list:

1. Start the game, click **Add a game or app**, choose it and the profile it should get.
2. That profile is on while the game is open. About three seconds after it closes, you are back on the one you had before, or on a fixed one if you choose it under **When it closes, go back to**.

- The list starts empty, and nothing switches until you add something. Only file names of programs are saved, on your PC.
- **Any other program that fills the screen** can get a profile too. Fullscreen videos count as well. To leave a program out, add it to the list and choose **Don't switch**.
- If you switch by hand while a game is open, that stays.
- A profile that is on the PC works too. It then takes the place of the lowest of the four on the keyboard, which moves to the PC, so the first switch takes a few seconds.
- OpenFun60 has to keep running (the tray is enough). It waits while you have unsaved changes, and while the keyboard is asleep until you press a key.

## Good to know

- **Fn+L (lights off) slows the wireless link.** A round trip through the dongle took 20.5 ms with the lights off and 11.1 ms with them on. For dark keys at full speed, use brightness 0 instead.
- **Fn+Space shows the battery level** on Esc: below 30% red, 30-50% blue, 50-70% purple, 70-90% yellow, above 90% green. It stays dark while the lights are off (Fn+L or Battery saver), so press Fn+L first, and again afterwards.
- **Fn+L is only for the moment.** When you switch to another profile and back, or restart the app, every profile has its lights on or off as you saved it. To change that for good, use **Lights on** on the Lighting page.
- **Left Win + Menu is the factory reset shortcut**, according to the manual.
- Bluetooth can't carry settings, and calibration needs the cable.
- There is room for 11 macros of about 60 taps each.
- **Effects drawn by the app** need it to keep running (the tray is enough) and use more battery over the dongle. The built-in ones run in the keyboard and don't.
- **Light and sleep timers** exist only once in the keyboard, for all profiles. The app switches them with the profile, so it has to keep running for that.
- **Animations with single keys** use an unofficial way to reach the lights, because MonsGeek offers none. It writes only to the working memory of the light effect, nothing is saved, and it works only with firmware v306 of the FUN60 Ultra. The app asks for permission first.
- Effects marked "Flashing" can trigger seizures in people with photosensitive epilepsy, and stay off until you confirm a warning.

## Longer battery life

Over 2.4 GHz this keyboard always reports at full speed, and that costs battery. [Notebookcheck](https://www.notebookcheck.net/MonsGeek-Fun60-Ultra-TMR-hands-on-review-Rapid-trigger-keyboard-with-8-kHz-wireless-polling-made-affordable.989224.0.html) got about 3 hours with the lights on, and 4 to 5 hours over Bluetooth.

**The polling rate can't be lowered.** Firmware v306 saves the setting but doesn't use it: measured over the dongle, reports came just as fast at 125 Hz as at 8000 Hz. The original driver doesn't offer it for this keyboard either. That's why OpenFun60 doesn't show it.

What you can do: click the profile name, **New profile**, **Battery saver**. It keeps the keys of the profile you are using and changes the rest:

- Lights off, with the same switch as Fn+L. That also makes the wireless link save power, so the keyboard answers a little slower. Good for typing, not for games.
- Deep sleep after 2 minutes without typing instead of 28. The first key press wakes the keyboard.
- No effects drawn by the app, because they keep the wireless link busy.

### Measure it yourself

How much longer the battery lasts hasn't been measured yet. The **Battery** page has a log for that. It is off until you switch it on.

1. Charge the keyboard fully, then unplug it. A new run starts by itself.
2. Stay on one profile until at least 20% is used.
3. Charge again and do the same with another profile.
4. Compare the runs on the Battery page, or ask your AI agent.

- Runs are compared by hours in use, estimated from your key presses and the sleep timer. That way a night of sleep doesn't make a profile look better than it is.
- The log uses the level the app reads from the dongle anyway, so the keyboard has no extra work.
- It saves how many keys were pressed, never which ones. Everything stays on your PC.
- It works over the dongle only. By cable, firmware v306 always answers 100%, whatever the real level is.
- The dongle may repeat an old level while the keyboard sleeps, so don't trust a single reading.

If you try it, please open an issue with your numbers.

## Not verified

The settings below are stored and read back correctly, but nobody has confirmed the result by hand yet: macro playback, DKS, toggle and snap keys, calibration, and the music and screen lighting. Reports are welcome.

## FAQ

**My MonsGeek FUN60 forgets its settings or profiles. Why?**
Most likely the profile was switched by accident with Fn+G, H, J or K. Press Fn+G to go back to profile 1. Other causes are described under [Why](#why).

**Can I change the polling rate?**
Not on the FUN60 Ultra with firmware v306, with any software. See [Longer battery life](#longer-battery-life).

**Can I use it instead of the MonsGeek driver?**
On the FUN60 Ultra, yes, for everything listed above. It needs no login. Firmware updates still need the original driver.

**Does it work with other MonsGeek or Akko keyboards?**
Other versions of the FUN60 Ultra, the FUN60 MAX and the FUN60 PRO have experimental support. See [Other models](#other-models).

**Do I need Claude or another AI for this?**
No. The app works completely by itself. The MCP server is an optional extra and works with other agents too.

**Does it work on Linux or macOS?**
No, Windows only.

**How do I check the battery level?**
Press Fn+Space and look at the colour of Esc (the lights have to be on, see Fn+L), or see it in the app while the keyboard is connected through the dongle. By cable the FUN60 Ultra (v306) doesn't tell the real level.

**How do I get arrow keys on a 60% keyboard?**
Put them on the Fn layer, for example Fn+WASD. You can also make Caps Lock work as Fn while it's held.

## Related projects

Not part of this project and not tested by it. Their notes on the light commands helped with the FX page, thank you:

- [monsgeek-akko-linux](https://github.com/echtzeit-solutions/monsgeek-akko-linux): Linux driver for MonsGeek and Akko magnetic keyboards
- [sharkfin](https://github.com/dniminenn/sharkfin): Linux configurator for Attack Shark and other keyboards from the same manufacturer

## Other models

| Model | Device ID | Status |
|---|---|---|
| FUN60 Ultra | 2307 | Tested |
| FUN60 Ultra, other versions | 2352, 2387 | Experimental, **untested** |
| FUN60 MAX | 2306 | Experimental, **untested** |
| FUN60 PRO | 2305, 2463 | Experimental, **untested** |

According to the original driver, the experimental ones use the same commands, units and limits. On some of them the bottom-right keys have other numbers, which OpenFun60 takes into account. No one has tried it on a real one yet.

To be careful with them, OpenFun60

- only reads at first. The owner has to click **Allow changes** in the app; an AI agent can't do that.
- makes a full backup before the first change, and checks every change as usual.
- keeps macros and calibration switched off.

If you have one, please open an issue and tell us how it went, with the model and firmware version shown at the bottom of the window. Every other keyboard is refused.

The FUN75 and M1 V5 HE also use this protocol, but have different key layouts. [docs/PROTOCOL.md](docs/PROTOCOL.md) has the details for adding them.

Firmware flashing is deliberately left out: a failed flash could leave the keyboard unusable.

## Build

Needs the .NET SDK (8 or later) on Windows.

    dotnet build OpenFun60.csproj -c Release -o dist
    dotnet build mcp -c Release -o dist

| Folder | Content |
|---|---|
| `src/Core` | USB and dongle access, protocol, checked writes, backups, simulated keyboard |
| `src/App` | The window and tray icon |
| `mcp` | The MCP server |

## License

[MIT](LICENSE). Contains no code from the original driver. Written with Claude Code.
MonsGeek and FUN60 are trademarks of their owner.
