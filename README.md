# Arno's SC Panel

A touch control panel for **Star Citizen** on your phone, for Linux and Windows. The PC app
serves a page to phones on your Wi-Fi; each button on it presses one of your Star Citizen
keybinds on the PC, as if typed on the keyboard. Built the same way as Arno's A2 Toolkit's phone
map: the same pairing, the same phone app shell.

- **Pages:** Flight, Power, Combat, Systems, Mining & Salvage, Crew. Untick a page on the PC to
  hide it on the phone.
- **Your binds:** defaults come from the game's own `defaultProfile.xml`. Binds you changed in
  the game are read from its `actionmaps.xml` (found in Wine, Lutris and Proton prefixes, or under
  Program Files on Windows). A key typed in the PC window wins over both.
- **Buttons:** taps; holds, which keep the key down while your finger is on it (Auto Land, NAV/SCM,
  Space Brake, Radar Ping); toggles with a lamp; and covered buttons (Eject, Emergency Exit,
  Self Destruct, Jettison) that need one tap to open the cover and a second within four seconds.
- **Lamps:** the game doesn't say what's on, so the panel lights a toggle each time it's pressed.
  **LAMPS** on the phone lets you tap them to match the ship without pressing anything;
  **RESET** puts them all out.
- **Your ship:** the panel follows the game's `Game.log` and shows the ship you're piloting on
  the phone and the PC, such as "Argo MOLE", within a minute of sitting in its pilot seat. A mining
  or salvage ship opens the Mining & Salvage page.
- **No stuck keys:** a held key is let go if the phone stops saying it's held for 1.5 seconds,
  when the phone panel is switched off, and when the app closes.

Keys go to the window in front, so keep the game focused while you use the panel; the phone
doesn't take focus away from it.

## Phone

Turn on **Open the panel to phones on this network** in the PC app, then either scan its QR
code with the phone's camera, or install the Android app from `android/`, which finds the PC by
itself and asks for **Allow** on the PC the first time. The Android app shows the panel full
screen with the screen kept on.

The link is private but not encrypted, so use it on your home network. If a firewall blocks the
phone, **Allow phones through the firewall** opens port 8767 to your home network only.

## Account risk

The panel only presses keys, like a macro keyboard or a stream deck; it doesn't read or change
the game. No publisher has approved it, so use it at your own risk.

## Build

Needs the .NET 10 SDK.

```bash
bash tools/build.sh
bash tools/install.sh
```

`SC_PANEL_DRY=1` starts it in practice mode: presses are printed instead of typed.
`SC_PANEL_GAMELOG=<file>` reads that file instead of the game's log, to replay a saved one.

The Android app builds with Gradle and a JDK 17 or newer: `cd android && ./gradlew assembleDebug`.

## Licence

GPL-3.0-only, see [LICENSE](LICENSE). Star Citizen is a trademark of Cloud Imperium Rights LLC;
this project isn't affiliated with it.
