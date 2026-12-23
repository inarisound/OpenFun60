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
| Battery | 82 | 02 | read: byte 1 percent, 2 charging (1) or full (2), 3 warning level. Write: byte 1 warning level |
| Lights off | 85 | 05 | byte 1: 1 = off. Also puts the wireless link into power saving |
| Debounce | 86 | 06 | byte 1 |
| Lighting | 87 | 07 | 1 effect, 2 = 4 - speed, 3 brightness 0-4, 4 low nibble 7 rainbow / 8 single colour, high nibble direction, 5-7 RGB |
| Options | 89 | 09 | 1 Mac mode, 2 Fn layer index, 3 mistouch, 4 Rapid Trigger stability 0-4 |
| Sleep | 91 | 11 | from byte 8, seconds, 2 bytes each: lights off Bluetooth, 2.4 GHz, deep sleep Bluetooth, 2.4 GHz |
| Key map | 8A | 0A | read `8A profile FF page layer`, pages 0-7. Write `0A profile key 0 0 commit layer`, 4 bytes |
| Fn layer | 90 | 10 | read `90 system index FF page`. Write `10 system index key`, 4 bytes |
| Macro | 8B | 0B | read `8B slot page`, pages 0-3. Write `0B slot*2 page length last`, pages of 56 bytes |
| Key colours | 8C | 0C | read `8C 0 FF page`, pages 0-5. Write `0C 0 FF page length last`, 6 pages of 56 bytes and one of 42 |
| Magnetic switches | E5 | 65 | see below |
| Screen colour | | 0E | bytes 1-3 RGB, for effect 21. Result not seen |
| Music | | 0D | 32 bands of 0-15 from byte 8, for effects 20 and 22. Result not seen |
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
3. Poll `F7` until byte 0 of the answer is 1. Byte 1 is the battery level, byte 5 "delivered" (not always set). The dongle answers this itself, so it doesn't wake the keyboard.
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
