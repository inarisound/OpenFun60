# Changelog

## 1.3.0

### New

- **Profiles for games and apps**: the keyboard switches to a profile while a program of your choice is open, and back when it closes, to the one from before or a fixed one. The list starts empty.
- Optional: one profile for every program that fills the screen, with exceptions.
- MCP: `set_app_profile`; `keyboard_status` shows the list.

## 1.2.1

### New

- **Battery page** with a log you can switch on (off by default). It compares how long the battery lasts with different profiles, lights and sleep timers, from one charge to the next, with a chart and an estimate. No extra traffic to the keyboard; it saves how many keys were pressed, never which ones.
- MCP: `battery_statistics`.

### Fixed

- Turning the lights on or off with Fn+L no longer changes the profile for good. Before, pressing it once and then switching profiles turned a dark profile like Battery saver into one with lights.
- By cable, firmware v306 of the FUN60 Ultra always answers 100%. The app no longer shows that as the battery level.
- The Lighting page no longer says that all profiles share one light.

## 1.2.0

### New

- **FX page** with previews of all effects. Search, categories, preview on hover, and buttons to use or customize it on every card.
- **The keyboard's 20 built-in effects** with previews recorded from what the firmware really draws. Each keeps its own colour, brightness, speed and direction, and you can save several versions under your own names.
- **Studio** for making your own effects, drawn directly on the big keyboard. Click a key to light it, click it again to turn it off, drag to do several.
  - Animations with up to 60 frames in any colours: timeline, duplicate, reorder, copy and paste, blend, fade, back and forth, undo and redo, show previous frame, a time for every frame.
  - Choose when an animation plays: all the time, while you type, once with every key press, around the key you press, one frame per key, or walking to the key.
  - Built-in effects can be turned into animations, so they can wait for a key press too.
  - The editor always shows whether you make a new effect or change one you have, and whether it is saved. A name that is already used is never replaced without asking.
  - Pictures, stored in the keyboard.
  - Animating single keys uses an unofficial way to reach the lights. It only works with firmware v306 of the FUN60 Ultra and asks for permission once. Other versions get simpler animations made of columns and rows.
- **Any number of profiles**, in a list at the top right: create, copy, rename, delete, and drag to change places. The keyboard holds four; the others stay on the PC with their keys, travel settings, light, effect and sleep timers, and are swapped in when you choose them.
- **Choose the Fn shortcut of every profile yourself.** The window shows what each Fn key does now and warns before a key gets another job. Removing a shortcut brings the old function back. Shortcuts belong to the profile and follow it to the PC and back.
- **A light per profile.** The keyboard has only one for all of them, so the app switches it along.
- Battery, connection and firmware are always shown at the bottom of the window.
- **An effect per profile** for effects and animations drawn by the app.
- **Battery saver** preset for new profiles: the keys you have, lights off, deep sleep after 2 minutes, no effects.
- **Sleep timers per profile.**
- Directions for Snake, Line wave and Circle wave.
- MCP: `set_live_effect` (including frame animations), `create_profile`, `set_profile_shortcut`, switching to profiles on the PC, more directions in `set_lighting`.
- Effects that flash more than three times a second are marked and stay off until you confirm a warning in the app.

### Fixed

- A light chosen on one profile no longer shows up on the others.
- **Colours:** the lights are linear, screens are not, so mixed colours looked paler on the keys than in the app (purple turned pink). Colours are now converted both ways. Colours you set earlier stay as they are on the keyboard, but the app shows them as they really look.
- **Follow music** sent levels the keyboard ignores, and always showed rainbow. Levels, columns and colour are now correct.
- Changing the second Fn layer could overwrite it with the first one, because of a firmware quirk. OpenFun60 now works around it.
- Follow screen uses the same colour correction.
- The AI server tries again when a sleeping wireless keyboard doesn't answer at once.

### Good to know

- Animations, and the light and sleep timers per profile, need the app to keep running (the tray is enough). Without it the keyboard keeps the last light on all profiles.
- The polling rate can't be changed on the FUN60 Ultra with firmware v306: the keyboard saves the setting but ignores it (measured), and the original driver doesn't offer it either. That's why there is no such setting.
- Over the dongle, animations with many changing keys run at a lower frame rate than by cable.

## 1.1.0

Experimental support for other FUN60 versions, notes for building on the project, and the MCP server works with any MCP client.

## 1.0.0

First public version.
