#!/usr/bin/env python3
# BlackScreen for Linux - fills all monitors with black and hides the mouse cursor.
# Press Esc to close it.
# Needs Python 3 + GTK 3 (PyGObject).
import os
import sys

if os.environ.get("XDG_SESSION_TYPE") == "wayland" and "GDK_BACKEND" not in os.environ:
    os.environ["GDK_BACKEND"] = "x11"

try:
    import gi
    gi.require_version("Gtk", "3.0")
    gi.require_version("Gdk", "3.0")
    from gi.repository import Gtk, Gdk
except (ImportError, ValueError):
    sys.exit("BlackScreen needs GTK 3 for Python. See README: install python3-gi / python3-gobject.")

HERE = os.path.dirname(os.path.abspath(__file__))
ICON_PATH = os.path.join(HERE, "black_screen.png")


def main():
    if os.path.exists(ICON_PATH):
        Gtk.Window.set_default_icon_from_file(ICON_PATH)

    css = Gtk.CssProvider()
    css.load_from_data(b"window { background-color: #000000; }")
    Gtk.StyleContext.add_provider_for_screen(
        Gdk.Screen.get_default(), css, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION)

    display = Gdk.Display.get_default()
    blank = Gdk.Cursor.new_for_display(display, Gdk.CursorType.BLANK_CURSOR)

    def on_key(win, event):
        if event.keyval == Gdk.KEY_Escape:
            Gtk.main_quit()
        return True

    def hide_cursor(win):
        win.get_window().set_cursor(blank)

    # One black fullscreen window per monitor
    for i in range(display.get_n_monitors()):
        win = Gtk.Window(title="BlackScreen")
        win.set_decorated(False)
        win.set_keep_above(True)
        win.connect("key-press-event", on_key)
        win.connect("realize", hide_cursor)
        win.connect("destroy", Gtk.main_quit)
        geo = display.get_monitor(i).get_geometry()
        win.move(geo.x, geo.y)
        win.resize(geo.width, geo.height)
        win.show_all()
        win.fullscreen_on_monitor(Gdk.Screen.get_default(), i)
        win.present()

    Gtk.main()


if __name__ == "__main__":
    main()
