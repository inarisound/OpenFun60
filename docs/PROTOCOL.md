# FUN60 Ultra protocol notes

Worked out for interoperability, on a FUN60 Ultra with device ID 2307 and firmware v306. "Tested" means it was written and read back on that keyboard. Everything else is marked.

## Connection

| | USB ID | Interface |
|---|---|---|
| Cable | 3151:5030 | HID usage page 0xFFFF, usage 2, 65-byte feature reports (report ID 0 + 64 bytes) |
| 2.4 GHz dongle | 3151:502B | the same |

Events arrive as input reports on usage page 0xFFFF, usage 1. All endpoints ask for a 125 microsecond interval (8000 Hz).

A command is written as a feature report and answered by reading one. Byte 0 is the command. Read commands are the write command + 0x80.

**Checksum:** byte 7 = 255 - (sum of bytes 0-6, low 8 bits); data starts at byte 8. For the lighting effect (0x07) it is byte 8 over bytes 0-7.

**Waiting:** by cable, answers were correct from 0.5 ms after the request. While the keyboard stores something (about 0.25 s) it echoes the request instead of answering. For simple settings, put a marker such as 0xEE in byte 1 of the request: a real answer overwrites it.

## Commands

`G`/`S` are the read and write commands. Multi-byte values are little-endian.

| Setting | G | S | Format |
|---|---|---|---|
| Info | 8F | | bytes 1-2 device ID, 7-8 firmware |
| Active profile | 84 | 04 | byte 1: 0-3 |
| Battery | 82 | 02 | read: byte 1 percent, 2 charging (1) or full (2), 3 warning level. Write: byte 1 warning level. FUN60 Ultra v306 always answers 100 and 0 in bytes 1 and 2, use `F7` over the dongle |
| Lights off | 85 | 05 | byte 1: 1 = off. Also puts the wireless link into power saving |
| Debounce | 86 | 06 | byte 1 |
| Polling rate | 83 | 03 | byte 2: 0 = 8000 Hz, each step halves it, 6 = 125 Hz. One rate for all profiles. Byte 1 is ignored. In firmware v306 of the FUN60 Ultra the value is saved and read back, but no code uses it, and measured over the dongle, reports came just as fast at 125 as at 8000 Hz (26% and 25% of the gaps shorter than 6.5 ms). The stock driver doesn't offer the rate for this family. So OpenFun60 doesn't use this command |
| Lighting | 87 | 07 | 1 effect, 2 = 4 - speed, 3 brightness 0-4, 4 low nibble 7 rainbow / 8 single colour (effects 20 and 22: 0 rainbow / 4 single colour), high nibble direction or style, 5-7 RGB (linear light, see "Built-in effects") |
| Options | 89 | 09 | 1 Mac mode, 2 Fn layer index, 3 mistouch, 4 Rapid Trigger stability 0-4 |
| Sleep | 91 | 11 | from byte 8, seconds, 2 bytes each: lights off Bluetooth, 2.4 GHz, deep sleep Bluetooth, 2.4 GHz |
| Key map | 8A | 0A | read `8A profile FF page layer`, pages 0-7. Write `0A profile key 0 0 commit layer`, 4 bytes |
| Fn layer | 90 | 10 | read `90 system index FF page`. Write `10 system index key`, 4 bytes. **Only write the layer in use (Options byte 2):** otherwise the firmware replaces the whole other layer with the one in use |
| Macro | 8B | 0B | read `8B slot page`, pages 0-3. Write `0B slot*2 page length last`, pages of 56 bytes |
| Key colours | 8C | 0C | read `8C 0 FF page`, pages 0-5. Write `0C 0 FF page length last`, 6 pages of 56 bytes and one of 42 |
| Magnetic switches | E5 | 65 | see below |
| Screen colour | | 0E | bytes 1-3 RGB, for effect 21. Result not seen |
| Music | | 0D | 16 levels of 0-5 for effects 20 and 22, see below |
| Calibration | | 1C, 1E | `1C 1`, 2 s hands off, `1C 0`, `1E 1`, press every key fully, `1E 0`. Not tested |

Not supported by this firmware: automatic OS switching (97), magnetism presets (9D), "fast keys" (9F).

**Don't send** 01 (factory reset) or 7F (bootloader).

### Keys

Keys are numbered by matrix position, 6 per column: Esc 1, Tab 2, Caps 3, left Shift 4, left Ctrl 5, 1 7, Q 8, A 9 and so on. The full table is in [LayoutData.cs](../src/Core/LayoutData.cs).

A key's action is 4 bytes:

| Bytes | Action |
|---|---|
| `0 mod key key2` | HID key codes, up to three together. `0 0 0 0` = disabled |
| `1 0 240-244 0` | mouse left, right, middle, back, forward |
| `2 129/130/131 0 0` | PC power, sleep, wake |
| `3 0 lo hi` | consumer code (media, apps) |
| `8 0 4 n` | profile n |
| `9 type slot 0` | macro: 0 once, 1 on/off, 2 while held |
| `10 1 0 0` | Fn. `10 3` Win lock, `10 8` battery check, `10 12` lights on/off |
| `13 ...` | lighting controls |
| `14 0 n 0` | 0-2 Bluetooth 1-3, 5 dongle, 6 cable |

**Macro data:** 2 bytes repeat count, then per step the key code and `0x80 if pressed + delay (1-127 ms)`. A delay of 0 means the next 2 bytes hold it.

### Magnetic switches

Read a table with `E5 sub 1 page`. Write it with `65 sub 1 page commit`, in pages of 56 bytes, or one key with `65 sub 0 key commit`. Distances are in 0.01 mm.

| Sub | Meaning | Size | Factory |
|---|---|---|---|
| 0 | actuation point | 2 | 200 |
| 1 | release value, exact meaning unknown | 2 | 280 |
| 2, 3 | Rapid Trigger press, release | 2 | 50 |
| 4 | DKS start depth | 2 | 50 |
| 5 | tap-hold time, in 10 ms | 1 | 0 |
| 6 | dead zone | 2 | 30 |
| 7 | mode: 0 normal, 2 DKS, 3 tap-hold, 4 toggle (held), 5 toggle (repeat), 7 snap; + 0x80 Rapid Trigger | 1 | 0 |
| 8 | DKS trigger points, 4 bytes per key, single-key read only | 4 | 0 |
| 9 | snap partner | 1 | 255 |
| 0xFC | switch type | 1 | 0 |
| 0xFE | live depth of every key | 2 | |

Tap-hold keeps "held" in layer 0 and "tapped" in layer 1. DKS keeps its four actions in layers 0-3. Each DKS byte has 2 bits per point (start, bottom, rising, top): 1 tap, 2 hold to the next point, 3 hold past it.

Per profile: key maps and switch settings. Shared: Fn layer, macros, lighting, switch types and options.

## Dongle

The dongle relays the same commands and keeps the answer until it is fetched.

1. `F6 05`: talk to the keyboard. No checksum on dongle commands.
2. Send the normal command.
3. Poll `F7` until byte 0 of the answer is 1. Byte 1 is the battery level, byte 5 "delivered" (not always set). The dongle answers this itself, so it doesn't wake the keyboard. The level is the last one the keyboard sent, so it may be old while the keyboard sleeps.
4. Send `FC`, then read the answer.

An answer takes roughly 9-14 ms, up to about 200 ms if the keyboard was dozing. `FE n` before a command shortens it, for live lighting. Packets can get lost: repeat reads, and check writes by reading back. Two programs using the dongle at once take each other's answers, so use a lock.

## Events

`05 01 n` profile n is now active. `05 0F 1` / `05 0F 0` storing started / finished.

## Related models

From reading the original driver, not tested. These use the same protocol class as 2307, with the same travel units and limits (0.01 mm, up to 3.4 mm, dead zone 0-1 mm):

| Device ID | Model | USB ID by cable | Bottom-right keys |
|---|---|---|---|
| 2352 | FUN60 Ultra | 3151:5029 | as on 2307 |
| 2387 | FUN60 Ultra | 3151:5030 | shifted |
| 2306 | FUN60 MAX | 3151:5030 | shifted |
| 2305 | FUN60 PRO | 3151:502F | shifted |
| 2463 | FUN60 PRO | 3151:5030 | shifted |

"Shifted" means these keys sit one column (6) further on, and position 59 is empty:

| Key | 2307 | Shifted |
|---|---|---|
| Right Alt | 59 | 65 |
| Fn | 65 | 71 |
| Menu | 71 | 77 |
| Right Ctrl | 77 | 83 |

Also in that class, but with other layouts: 2505 (FUN60 PRO UK), 2542 (FUN75), 2247 (M1 V5 HE). 2299 (FUN60 without lights) uses a different class.

Firmware quirks may differ, above all the halved macro slots. Start with reads only.

## Traps

- **Writing keys to an inactive profile** first copies the active profile over it. Switch, wait until the keyboard confirms, then write.
- **Macro slots are halved on write.** Data sent to slot 2n lands in n, and odd numbers are ignored. Whether playback halves the number too is unknown, so OpenFun60 stores each macro in both places.
- **Single-key writes in quick succession are dropped** for colours. Send the whole table.
- **DKS start depth** always reads 0.50 mm when asked for one key. Read the table.
- **The last 4 bytes** of the 256-byte switch tables belong to the firmware. Don't compare or change them.
- Switching profiles needs about 0.2 s before the next write.

## Built-in effects

Read from firmware v306 and played in a simulator.

- Effects 5, 8, 14 and 19 react to key presses. The others run by themselves.
- Directions (high nibble of byte 4): 4 right, left, down, up; 7 zigzag, spiral; 11 outward, inward; 12 right, left; 15 anticlockwise, clockwise.
- The firmware multiplies the colour by brightness and passes it to the lights without gamma correction, so half the value is half the light. On a screen `#80` is about a fifth. `LedColor` converts between the two; without it, mixed colours look paler on the keys.
- Brightness 1 to 4 is 27, 53, 80 and 100% of the strongest setting.
- `src/App/effects.gz` holds what the simulator drew, for the previews: `FX1`, number of recordings, then for each one effect, option, 1 (brightness) or 3 (rainbow RGB), picture count (2 bytes), and the pictures at 20 a second, 61 lights in reading order, values 0-63, stored as the difference to the previous picture.

## Drawing live

Effects 20, 21 and 22 show what the computer sends. Nothing is saved by 0D and 0E, only by the 07 that selects the effect. Read from firmware v306 of the FUN60 Ultra and compared with its own drawing routine in a simulator; other versions may differ.

- **0E r g b** with effect 21: one colour for the whole keyboard.
- **0D** with effect 20 or 22: 16 levels from 0 to 5. By cable one byte each from byte 8, checksum in byte 7. Through the dongle two levels share a byte from byte 1 (first level in the low nibble), without a checksum. The dongle route ignores levels above 5; the cable route doesn't check them, so never send more.
- The high nibble of byte 4 in command 07 selects the style. **0:** 16 columns filled from the bottom row. **1:** a length per row, from the middle outwards. **2:** a length per row, from the left. In styles 1 and 2, row r (0 is the top) uses the sum of levels 2r+2 and 2r+3.
- The low nibble is 4 for one colour. Any other value gives a rainbow that goes round about every 1.5 seconds. Speed has no effect.
- A light is either on or off: there are no shades, and columns can't float. Which key belongs to which column is in `LightGrid` in `src/Core/LiveEffect.cs`.
- Colours for single keys (0C) appear only after they were saved: the last page makes the keyboard erase and rewrite a block of its flash memory. Command 07 saves too. So neither may be used to play frames, it would wear the memory out. No command is meant for showing single-key colours without saving, but see below.

### Single keys without saving (v306 of the FUN60 Ultra only)

Command 0C doesn't check its page number (byte 3). Pages 33 to 40 land in the tables from which effect 8 draws: brightness, state (1 = pressed) and colour of each light. With effect 8 selected, filling them shows any picture. `src/Core/FreeLight.cs` has the offsets.

- Checked by running the firmware's own command handler in a simulator: only these tables change, nothing is written to flash, and choosing another effect clears them.
- The place of the tables depends on the firmware version. **On any other version this overwrites something else, so don't.**
- Pressed keys change their own entry, so the picture has to be sent again now and then.
