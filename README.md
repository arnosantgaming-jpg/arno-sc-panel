# Arno's SC Panel

A touch control panel for **Star Citizen** on your phone, for Linux and Windows. The PC app
serves a page to phones on your Wi-Fi; each button on it presses one of your Star Citizen
keybinds on the PC, as if typed on the keyboard. Built the same way as Arno's A2 Toolkit's phone
map: the same pairing, the same phone app shell.

- **Pages:** Custom, Flight, Power, Combat, Systems, Mining & Salvage, Crew. Switch a page off
  on the PC's Buttons page to hide it on the phone.
- **Custom page:** tap **EDIT** on the phone and pick the buttons you want, from any page, in the
  order you tap them. Hold one and drag it onto another to swap them.
- **Grid:** **GRID** on the phone sets the columns and rows, for landscape and portrait apart.
  Auto fits them to the page.
- **Your binds:** defaults come from the game's own `defaultProfile.xml`. Binds you changed in
  the game are read from its `actionmaps.xml` (found in Wine, Lutris and Proton prefixes, or under
  Program Files on Windows). A key typed in the PC window wins over both.
- **Changing binds:** the game ignores edits to `actionmaps.xml`, so **Make a game profile** on
  the Buttons page writes your changes as a control profile, `sc_panel`. Load it in the game under
  Options → Keybindings → Control Profiles. **Spare keys** binds unbound actions to free
  Right Ctrl keys.
- **Buttons:** taps; holds, which keep the key down while your finger is on it (NAV/SCM,
  Radar Ping); toggles with a lamp; and covered buttons (Eject, Emergency Exit,
  Self Destruct, Jettison) that need one tap to open the cover and a second within four seconds.
- **Lamps:** with the game's telemetry on (see [Game telemetry](#game-telemetry)), the lamps show
  what the ship's switches really are. Without it, the panel lights a toggle each time it's pressed.
  Bind a toggle's own on and off actions (the Buttons page's **On / Off** tab) and the phone
  sends on or off to match its lamp, so a lamp never gets out of step with the ship.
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
screen with the screen kept on. Its rotate button turns the panel by hand, even with the
phone's rotation locked.

The link is private but not encrypted, so use it on your home network. If a firewall blocks the
phone, **Allow phones through the firewall** opens port 8767 to your home network only.

## Game telemetry

Star Citizen can report the ship's state to programs on the same PC. With it on, the phone's
lamps for Power, Engines, Shields, Weapons, Landing Gear (blinking while it moves), Decoupled,
Gimbal Lock, Lights, Night Vision and Door Locks follow the game, even after a key pressed on
the keyboard or a switch flipped in the cockpit. The other lamps work as before.

The phone also follows the game in other ways:

- **Status strip** over the buttons: NAV/SCM, any lit warnings (flashing as in the cockpit),
  quantum drive state, speed, hydrogen and quantum fuel, shields and hull, amber or red when low.
- **Ship name** straight from the game, as soon as you sit down.
- **Pages by seat mode:** switching the seat to flight, combat, scanning, mining or salvage opens
  the matching page once; you can leave it. Turn it off under **Game telemetry** on the PC.

1. In the game: **Options → Comms, FOIP, VR & Head Tracking**, turn on **Game Telemetry** and
   make a passphrase.
2. The PC app reads the passphrase from the game's player profile by itself. Its Phone page
   shows **Connected** under **Game telemetry**. If it can't find the profile, paste the
   passphrase there.

**HUD on another monitor:** **Open HUD** under **Game telemetry** opens a window of the
game's readouts on the monitor you choose, laid out as a ship info screen: tabs along the top
light up with your seat's mode, and the ship you're in is drawn in the middle as a hologram, from
above, north up: it turns with your heading, raises or dips its nose as you climb or dive,
and banks into turns (the game sends no attitude, so the climb comes from your vertical speed
and the bank from how fast you're turning), with its hull and shield arcs at its sides and an arc per shield face in the Shields panel.
The hologram is the ship's own model from the RSI website's Holoviewer: the panel downloads it
once per ship (a few MB) and keeps only its outline in its folder, under `holograms`. Turn
**HUD hologram from the ship's RSI Holoviewer model** off to use one fighter shape for every
ship. The models are Cloud Imperium's; they're fetched from their site and drawn on your PC,
never shared. The readouts: speed, heading, altitude, G and boost; hull, shields
(per side), hydrogen and quantum fuel; quantum travel with its destination and time left; the
warning panel and power; your health, oxygen and temperature; location, armistice and
CrimeStat; countermeasures, aUEC and the tracked contract. It opens without taking focus from
the game. Move the mouse over it for buttons to minimise it, switch full screen or close it;
**Minimise** in the PC app does the same. Double-click it or press F11 for full screen, Escape to
leave it. It reopens where it
was when the panel starts.

The panel only reads the telemetry; presses still go through the keyboard. It stays on your
PC and is used for nothing but the lamps. The switch under **Game telemetry** turns it off.

## Updates

At start the PC app asks GitHub for the newest version number and shows **Update to v…** in
its top bar when one is out. Nothing about you is sent; the switch under the side menu turns it
off.

## Account risk

The panel presses keys, like a macro keyboard or a stream deck, and reads the game's own
telemetry when you turn that on in the game; it doesn't change the game. Arno's SC Panel is an
independent, unofficial project, not made or endorsed by Cloud Imperium Games, so use it at your
own risk.

## Build

Needs the .NET 10 SDK.

```bash
bash tools/build.sh
bash tools/install.sh
```

`bash tools/build.sh win-x64-portable` builds the Windows app as one exe.

`SC_PANEL_DRY=1` starts it in practice mode: presses are printed instead of typed.
`SC_PANEL_GAMELOG=<file>` reads that file instead of the game's log, to replay a saved one.

The Android app builds with Gradle and a JDK 17 or newer: `cd android && ./gradlew assembleDebug`.

## Licence

GPL-3.0-only, see [LICENSE](LICENSE). Star Citizen is a trademark of Cloud Imperium Rights LLC;
this project isn't affiliated with it.
