#!/bin/sh
# Adds MouseTrail (with its icon) to the app menu and to the desktop.
# Run it once from the MouseTrail folder:  sh install.sh

DIR="$(cd "$(dirname "$0")" && pwd)"
APPS="$HOME/.local/share/applications"
APP="$APPS/mouse-trail.desktop"

mkdir -p "$APPS"
cat > "$APP" <<EOF
[Desktop Entry]
Type=Application
Name=MouseTrail
Comment=Colorful mouse trail on the desktop
Exec=python3 "$DIR/mouse_trail.py"
Path=$DIR
Icon=$DIR/mouse_trail.png
Terminal=false
Categories=Utility;
EOF
chmod +x "$APP"
chmod +x "$DIR/mouse_trail.py"

# Desktop folder (has a different name in other languages, e.g. "Schreibtisch")
DESK="$(xdg-user-dir DESKTOP 2>/dev/null)"
[ -z "$DESK" ] && DESK="$HOME/Desktop"
if [ -d "$DESK" ]; then
    cp "$APP" "$DESK/MouseTrail.desktop"
    chmod +x "$DESK/MouseTrail.desktop"
    # GNOME/Ubuntu: mark the icon as trusted so it can be started with a double-click
    gio set "$DESK/MouseTrail.desktop" metadata::trusted true 2>/dev/null
fi

echo "Done! MouseTrail is now in your app menu and on your desktop."
echo "Tip (Ubuntu): if the desktop icon does not start, right-click it -> 'Allow Launching'."
echo "To stop MouseTrail: pkill -f mouse_trail.py"
