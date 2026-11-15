#!/usr/bin/env bash
# Installs the Linux build into ~/.local/opt and adds it to the app menu. If this user can't
# write to /dev/uinput yet, adds a udev rule giving the person at the desktop access to it,
# which takes your password once.
set -euo pipefail
root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
from="$root/build/linux-x64"
[[ -x "$from/arno-sc-panel" ]] || { echo "Build it first: bash tools/build.sh"; exit 1; }
to="$HOME/.local/opt/arno-sc-panel"
rm -rf -- "$to"
mkdir -p -- "$to" "$HOME/.local/share/applications"
cp -R -- "$from/." "$to/"
cat > "$HOME/.local/share/applications/arno-sc-panel.desktop" <<DESKTOP
[Desktop Entry]
Type=Application
Name=Arno's SC Panel
Comment=Star Citizen keybinds as a touch panel on your phone
Exec=$to/arno-sc-panel
Icon=$to/icon.png
Categories=Game;Utility;
DESKTOP
if [[ ! -w /dev/uinput ]]; then
    echo "Allowing SC Panel to make its virtual keyboard (asks for your password)…"
    pkexec /bin/sh -c 'printf "%s\n" "KERNEL==\"uinput\", SUBSYSTEM==\"misc\", TAG+=\"uaccess\", OPTIONS+=\"static_node=uinput\"" > /etc/udev/rules.d/60-arno-sc-panel.rules && modprobe uinput && udevadm control --reload-rules && udevadm trigger --name-match=uinput'
fi
echo "Installed to $to. Start it from the app menu: Arno's SC Panel."
