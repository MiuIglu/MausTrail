#!/usr/bin/env python3
# MouseTrail for Linux - a colorful mouse trail on the desktop.
# Needs: Python 3, GTK 3 (PyGObject), a compositor (normal on modern desktops) and X11 or XWayland.
import os
import re
import shutil
import signal
import subprocess
import sys
import time

# On Wayland, run through XWayland - Wayland does not let programs read the global mouse position.
if os.environ.get("XDG_SESSION_TYPE") == "wayland":
    os.environ.setdefault("GDK_BACKEND", "x11")

try:
    import gi
    gi.require_version("Gtk", "3.0")
    gi.require_version("Gdk", "3.0")
    from gi.repository import Gtk, Gdk, GLib
    import cairo
except (ImportError, ValueError):
    print("MouseTrail needs GTK 3 for Python. Install it with:\n"
          "  Ubuntu/Debian/Mint: sudo apt install python3-gi python3-gi-cairo gir1.2-gtk-3.0 x11-utils\n"
          "  Fedora:             sudo dnf install python3-gobject gtk3 xprop\n"
          "  Arch/Manjaro:       sudo pacman -S python-gobject gtk3 xorg-xprop")
    sys.exit(1)

HERE = os.path.dirname(os.path.abspath(__file__))
SETTINGS_PATH = os.path.join(HERE, "settings.txt")
ICON_PATH = os.path.join(HERE, "mouse_trail.png")

TEMPLATE = """# ===== MouseTrail settings =====
# Change a value and save - the program applies it immediately.
# Lines starting with # are just comments.
#
# Colors can be written as:
#   - a name: Red, Orange, Yellow, Green, LightGreen, DarkGreen, Turquoise, LightBlue, Blue,
#     DarkBlue, Purple, Pink, Rose, Magenta, Brown, Gold, Silver, Gray, White, Black
#   - or a color code: #FF8800

# How thick the trail is (in pixels, e.g. 5 to 40)
Width = 14

# How long the trail stays visible (in seconds, e.g. 0.3 to 2)
Duration = 0.6

# Ready-made color theme from themes.txt: Rainbow, Dark, Ocean, Forest, Fire, Purple
# (you can add your own themes there). Custom = use the Colors line below.
Theme = Rainbow

# Your own trail colors (only used when Theme = Custom) - in exactly this order,
# separated by commas. Only one color = single-colored trail.
Colors = Red, Orange, Yellow, Green, Blue, Purple

# How fast the colors change along the trail (0.2 = slow, 1 = normal, 3 = fast)
Speed = 1

# Length of the small pieces the trail is drawn from (in pixels).
# Smaller = smoother trail (e.g. 2), bigger = more 'edgy' (e.g. 15)
SegmentLength = 3

# How often the mouse position is read (in milliseconds).
# Smaller = rounder curves when you move fast (e.g. 1), bigger = more 'edgy' (e.g. 15)
SampleInterval = 2

# Should the trail glow? (yes / no)
Glow = yes

# Draw lines that stay: hold the left mouse button and move = the line stays,
# double-click = all lines disappear. (yes / no)
HoldToDraw = yes

# Show the trail only on the desktop (yes) or everywhere (no)
OnlyOnDesktop = yes
"""

THEMES_PATH = os.path.join(HERE, "themes.txt")

THEMES_TEMPLATE = """# ===== MouseTrail color themes =====
# Pick a theme in settings.txt, e.g.:  Theme = Ocean
# Each line: Name = colors in order (names like Red or codes like #FF8800).
# You can change these themes or add your own lines.

Rainbow = Red, Orange, Yellow, Green, Blue, Purple
Dark    = #101010, #2A2A2A, #464646, #6E6E6E, #A0A0A0, #6E6E6E, #2A2A2A
Ocean   = DarkBlue, Blue, LightBlue, White, LightBlue, Blue
Forest  = DarkGreen, #1E8C3C, Green, #64DC64, LightGreen, #C8FF8C, #64DC64
Fire    = #C81E00, Red, #FF6420, Orange, #FFB400, Yellow, #FFB400
Purple  = #3C1478, #6428B4, Purple, #B464FF, #D2A0FF, #F0D2FF, #B464FF
"""

COLOR_NAMES = {}
for rgb, names in [
    ((255, 59, 48), "red rot"), ((255, 149, 0), "orange"), ((255, 214, 0), "yellow gelb"),
    ((52, 199, 89), "green grün gruen"), ((150, 240, 80), "lightgreen hellgrün hellgruen"),
    ((0, 120, 40), "darkgreen dunkelgrün dunkelgruen"), ((0, 210, 200), "turquoise türkis tuerkis"),
    ((90, 200, 250), "lightblue hellblau"), ((0, 122, 255), "blue blau"), ((20, 40, 160), "darkblue dunkelblau"),
    ((175, 82, 222), "purple violet lila violett"), ((255, 45, 140), "pink"), ((255, 160, 200), "rose rosa"),
    ((255, 0, 255), "magenta"), ((140, 90, 40), "brown braun"), ((255, 200, 40), "gold"),
    ((200, 200, 210), "silver silber"), ((140, 140, 140), "gray grey grau"),
    ((255, 255, 255), "white weiß weiss"), ((0, 0, 0), "black schwarz"),
]:
    for n in names.split():
        COLOR_NAMES[n] = tuple(c / 255 for c in rgb)

DEFAULT_COLORS = ["red", "orange", "yellow", "green", "blue", "purple"]


def parse_color(s):
    s = s.strip()
    if s.lower() in COLOR_NAMES:
        return COLOR_NAMES[s.lower()]
    if re.fullmatch(r"#[0-9a-fA-F]{6}", s):
        v = int(s[1:], 16)
        return ((v >> 16 & 255) / 255, (v >> 8 & 255) / 255, (v & 255) / 255)
    return None


def ensure_themes_file():
    if not os.path.exists(THEMES_PATH):
        with open(THEMES_PATH, "w", encoding="utf-8") as f:
            f.write(THEMES_TEMPLATE)


def themes_mtime():
    try:
        return os.path.getmtime(THEMES_PATH)
    except OSError:
        return 0


class Settings:
    def __init__(self):
        self.width = 14.0
        self.duration = 0.6
        self.speed = 1.0
        self.glow = True
        self.hold_to_draw = True
        self.segment_length = 3.0
        self.sample_interval = 2
        self.only_desktop = True
        self.colors = []
        self.errors = []

    @staticmethod
    def load(path):
        st = Settings()
        if not os.path.exists(path):
            with open(path, "w", encoding="utf-8") as f:
                f.write(TEMPLATE)
        with open(path, encoding="utf-8-sig") as f:
            lines = f.readlines()
        theme = None
        for raw in lines:
            line = raw.strip()
            if not line or line.startswith("#") or "=" not in line:
                continue
            key, val = (p.strip() for p in line.split("=", 1))
            k, low = key.lower(), val.lower()
            if k == "width":
                st.width = st._number(val, st.width, 1, 200, key)
            elif k == "duration":
                st.duration = st._number(val, st.duration, 0.05, 10, key)
            elif k == "speed":
                st.speed = st._number(val, st.speed, 0, 20, key)
            elif k == "sampleinterval":
                st.sample_interval = int(round(st._number(val, st.sample_interval, 1, 50, key)))
            elif k == "segmentlength":
                st.segment_length = st._number(val, st.segment_length, 1, 100, key)
            elif k == "glow":
                st.glow = low not in ("no", "off", "false", "0")
            elif k == "holdtodraw":
                st.hold_to_draw = low not in ("no", "off", "false", "0")
            elif k == "onlyondesktop":
                st.only_desktop = low not in ("no", "off", "false", "0")
            elif k == "theme":
                theme = val
            elif k == "colors":
                st._colors(val, st.colors)
            elif k in ("cursorcolor", "cursoroutline"):
                pass  # only available in the Windows version
            else:
                st.errors.append("Unknown setting: " + key)
        if theme and theme.lower() not in ("custom", "none"):
            ensure_themes_file()
            with open(THEMES_PATH, encoding="utf-8-sig") as f:
                for raw in f:
                    line = raw.strip()
                    if line and not line.startswith("#") and "=" in line:
                        name, cols = line.split("=", 1)
                        if name.strip().lower() == theme.lower():
                            st.colors = []
                            st._colors(cols, st.colors)
                            break
                else:
                    st.errors.append("Unknown theme: " + theme + " (see themes.txt)")
        if not st.colors:
            st.colors = [COLOR_NAMES[n] for n in DEFAULT_COLORS]
        return st

    def _colors(self, val, out):
        for part in val.split(","):
            if not part.strip():
                continue
            c = parse_color(part)
            if c:
                out.append(c)
            else:
                self.errors.append("Unknown color: " + part.strip())

    def _number(self, val, old, lo, hi, key):
        try:
            return max(lo, min(hi, float(val.replace(",", "."))))
        except ValueError:
            self.errors.append("Not a number for %s: %s" % (key, val))
            return old


def spline(p0, p1, p2, p3, u):
    """Catmull-Rom spline: a smooth curve through p1 and p2."""
    return 0.5 * (2 * p1 + (p2 - p0) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u * u
                  + (3 * p1 - p0 - 3 * p2 + p3) * u * u * u)


def notify(title, text):
    print("%s: %s" % (title, text))
    if shutil.which("notify-send"):
        icon = ["-i", ICON_PATH] if os.path.exists(ICON_PATH) else []
        subprocess.Popen(["notify-send", "-t", "3000"] + icon + [title, text])


class DesktopChecker:
    """Finds out (with the tool xprop) whether the desktop is the active window."""

    def __init__(self):
        self.has_xprop = shutil.which("xprop") is not None
        if not self.has_xprop:
            print("Note: 'xprop' is not installed - the trail is shown everywhere.")

    def desktop_active(self):
        if not self.has_xprop:
            return True
        try:
            out = subprocess.run(["xprop", "-root", "_NET_ACTIVE_WINDOW"],
                                 capture_output=True, text=True, timeout=1).stdout
            m = re.search(r"window id # (0x[0-9a-fA-F]+)", out)
            if not m or int(m.group(1), 16) == 0:
                return True  # no active window = desktop
            out = subprocess.run(["xprop", "-id", m.group(1), "_NET_WM_WINDOW_TYPE", "_NET_WM_NAME"],
                                 capture_output=True, text=True, timeout=1).stdout
            # "MouseTrail BlackScreen" = BlackScreen + MouseTrail, counts as desktop
            return "_NET_WM_WINDOW_TYPE_DESKTOP" in out or "MouseTrail BlackScreen" in out
        except Exception:
            return True


class TrailWindow(Gtk.Window):
    def __init__(self):
        super().__init__(type=Gtk.WindowType.POPUP)
        screen = self.get_screen()
        visual = screen.get_rgba_visual()
        if visual is None or not screen.is_composited():
            print("Your desktop has no compositor, so transparent windows are not possible.\n"
                  "Turn on desktop effects / compositing and start MouseTrail again.")
            sys.exit(1)
        self.set_visual(visual)
        self.set_app_paintable(True)
        self.set_keep_above(True)
        self.set_accept_focus(False)
        self.move(0, 0)
        self.resize(screen.get_width(), screen.get_height())
        self.connect("draw", self.on_draw)
        self.connect("realize", lambda w: w.input_shape_combine_region(cairo.Region()))  # click-through

        self.pointer = Gdk.Display.get_default().get_default_seat().get_pointer()
        self.root = Gdk.get_default_root_window()
        self.points = []  # (x, y, time, distance along the trail, left button held)
        self.strokes = []  # kept lines (drawn while holding the left button)
        self.cur_stroke = None
        self.layer = None
        self.left_down = self.left_was_down = False
        self.last_press, self.last_press_pos = -10, (0, 0)
        self.double_click_time = Gtk.Settings.get_default().get_property("gtk-double-click-time") / 1000.0
        self.now = 0
        self.active = True
        self.start = time.monotonic()
        self.checker = DesktopChecker()
        self.desktop = True
        self.last_desktop_check = 0
        self.last_settings_check = 0
        self.settings_mtime = 0
        self.themes_mtime = 0
        self.settings = None
        self.load_settings(False)

        self.show_all()
        GLib.timeout_add(16, self.tick)
        # Read the mouse much more often than the screen is redrawn,
        # so fast circles stay round instead of turning into polygons.
        self.sample_ms = self.settings.sample_interval
        self.sample_id = GLib.timeout_add(self.sample_ms, self.sample)

    def sample(self):
        # SampleInterval changed in the settings? -> restart the timer with the new speed
        if self.settings.sample_interval != self.sample_ms:
            self.sample_ms = self.settings.sample_interval
            self.sample_id = GLib.timeout_add(self.sample_ms, self.sample)
            return False  # stops the old timer
        if self.active:
            _, x, y, mask = self.root.get_device_position(self.pointer)
            self.left_down = bool(mask & Gdk.ModifierType.BUTTON1_MASK)
            hold = self.left_down and self.settings.hold_to_draw
            t = time.monotonic() - self.start
            if not self.points:
                p = (x, y, t, 0.0, hold)
            else:
                lx, ly, _, ld, _ = self.points[-1]
                # a new point when the mouse moved - or when the button was just pressed (start of a line)
                if abs(lx - x) + abs(ly - y) > 0.5 or (hold and self.cur_stroke is None):
                    p = (x, y, t, ld + ((x - lx) ** 2 + (y - ly) ** 2) ** 0.5, hold)
                else:
                    p = None
            if p:
                self.points.append(p)
                self.add_to_stroke(p)
        return True

    def load_settings(self, show_message):
        try:
            ensure_themes_file()
            self.settings = Settings.load(SETTINGS_PATH)
            self.settings_mtime = os.path.getmtime(SETTINGS_PATH)
            self.themes_mtime = themes_mtime()
        except OSError:
            if self.settings is None:
                self.settings = Settings()
                self.settings.colors = [COLOR_NAMES[n] for n in DEFAULT_COLORS]
            return
        if hasattr(self, "strokes"):
            if not self.settings.hold_to_draw:
                self.clear_strokes()
            self.redraw_strokes()  # kept lines in the new colors/width
        if self.settings.errors:
            notify("MouseTrail - problem in settings", "\n".join(self.settings.errors))
        elif show_message:
            notify("MouseTrail", "Settings applied")

    def tick(self):
        now = time.monotonic() - self.start
        st = self.settings

        if now - self.last_settings_check > 0.5:
            self.last_settings_check = now
            try:
                if (os.path.getmtime(SETTINGS_PATH) != self.settings_mtime
                        or themes_mtime() != self.themes_mtime):
                    self.load_settings(True)
                    st = self.settings
            except OSError:
                self.load_settings(True)
                st = self.settings

        if st.only_desktop and now - self.last_desktop_check > 0.3:
            self.last_desktop_check = now
            self.desktop = self.checker.desktop_active()
        active = self.desktop or not st.only_desktop

        self.active = active
        if active:
            if not self.get_visible():
                self.show_all()
        else:
            self.points.clear()
            self.end_stroke()
            if self.get_visible():
                self.hide()

        # Left button released -> the line is finished (but stays)
        if self.cur_stroke is not None and not self.left_down:
            self.end_stroke()
        # Double-click with the left button removes all kept lines
        if active and self.left_down and not self.left_was_down:
            _, x, y, _ = self.root.get_device_position(self.pointer)
            lx, ly = self.last_press_pos
            if now - self.last_press < self.double_click_time and abs(x - lx) <= 8 and abs(y - ly) <= 8:
                self.clear_strokes()
                self.last_press = -10
            else:
                self.last_press, self.last_press_pos = now, (x, y)
        self.left_was_down = self.left_down

        self.points = [p for p in self.points if now - p[2] <= st.duration]
        self.now = now
        self.queue_draw()
        return True

    def color_at(self, t):
        cols = self.settings.colors
        if len(cols) == 1:
            return cols[0]
        n = len(cols)
        pos = t % n
        i = int(pos)
        f = pos - i
        a, b = cols[i % n], cols[(i + 1) % n]
        return tuple(a[k] + (b[k] - a[k]) * f for k in range(3))

    # ----- Lines drawn while holding the left mouse button - they stay until double-click -----

    def stroke_context(self):
        w, h = self.get_screen().get_width(), self.get_screen().get_height()
        if self.layer is None or self.layer.get_width() != w or self.layer.get_height() != h:
            self.layer = cairo.ImageSurface(cairo.FORMAT_ARGB32, w, h)
            self.redraw_strokes()
        cr = cairo.Context(self.layer)
        cr.set_line_cap(cairo.LINE_CAP_ROUND)
        return cr

    def redraw_strokes(self):
        if self.layer is None:
            return
        cr = cairo.Context(self.layer)
        cr.set_operator(cairo.OPERATOR_CLEAR)
        cr.paint()
        cr.set_operator(cairo.OPERATOR_OVER)
        cr.set_line_cap(cairo.LINE_CAP_ROUND)
        for s in self.strokes:
            last = len(s) - 1 if s is self.cur_stroke else len(s)
            for i in range(1, last):
                self.draw_segment(cr, s, i, True)

    def add_to_stroke(self, p):
        if not p[4]:
            self.end_stroke()
            return
        if self.cur_stroke is None:
            self.cur_stroke = []
            self.strokes.append(self.cur_stroke)
        self.cur_stroke.append(p)
        # a piece can be drawn once the point after it is known (for the smooth curve)
        if len(self.cur_stroke) >= 3:
            self.draw_segment(self.stroke_context(), self.cur_stroke, len(self.cur_stroke) - 2, True)

    def end_stroke(self):
        s = self.cur_stroke
        if s is not None:
            if len(s) >= 2:
                self.draw_segment(self.stroke_context(), s, len(s) - 1, True)
            else:
                self.strokes.remove(s)  # just a click, no line
        self.cur_stroke = None

    def clear_strokes(self):
        self.strokes = []
        self.cur_stroke = None
        if self.layer is not None:
            self.redraw_strokes()

    def on_draw(self, widget, cr):
        cr.set_operator(cairo.OPERATOR_SOURCE)
        if self.strokes and self.layer is not None:
            cr.set_source_surface(self.layer, 0, 0)
        else:
            cr.set_source_rgba(0, 0, 0, 0)
        cr.paint()
        cr.set_operator(cairo.OPERATOR_OVER)
        cr.set_line_cap(cairo.LINE_CAP_ROUND)
        for i in range(1, len(self.points)):
            self.draw_segment(cr, self.points, i, False)
        return False

    def draw_segment(self, cr, pts, i, keep):
        """Draws pts[i-1] -> pts[i] as a smooth curve (Catmull-Rom spline) in small pieces.
        keep = a kept line (full color, no fading)"""
        st = self.settings
        n = len(pts)
        if True:
            p0, p1, p2, p3 = pts[max(i - 2, 0)], pts[i - 1], pts[i], pts[min(i + 1, n - 1)]
            dist = p2[3] - p1[3]
            steps = max(1, min(300, int(-(-dist // st.segment_length))))
            piece_len = dist / steps
            x0, y0 = p1[0], p1[1]
            for s in range(1, steps + 1):
                u = s / steps
                x1 = spline(p0[0], p1[0], p2[0], p3[0], u)
                y1 = spline(p0[1], p1[1], p2[1], p3[1], u)
                t = p1[2] + (p2[2] - p1[2]) * u
                d = p1[3] + (p2[3] - p1[3]) * u
                f = 1.0 if keep else 1 - (self.now - t) / st.duration  # 1 = new, 0 = old
                if f <= 0:
                    x0, y0 = x1, y1
                    continue
                r, g, b = self.color_at(d / 50.0 * st.speed)
                width = max(1.0, st.width * (0.15 + 0.85 * f))
                if st.glow:
                    # less glow per piece when pieces are short, so overlapping caps don't get too bright
                    glow_alpha = 0.27 * f * min(1.0, 0.25 + piece_len / (width * 2.2))
                    cr.set_source_rgba(r, g, b, glow_alpha)
                    cr.set_line_width(width * 2.2)
                    cr.move_to(x0, y0)
                    cr.line_to(x1, y1)
                    cr.stroke()
                cr.set_source_rgba(r, g, b, 0.9 * f)
                cr.set_line_width(width)
                cr.move_to(x0, y0)
                cr.line_to(x1, y1)
                cr.stroke()
                x0, y0 = x1, y1
        return False


def main():
    signal.signal(signal.SIGINT, signal.SIG_DFL)  # Ctrl+C stops the program
    if os.path.exists(ICON_PATH):
        try:
            Gtk.Window.set_default_icon_from_file(ICON_PATH)
        except GLib.Error:
            pass
    TrailWindow()
    print("MouseTrail is running. Stop it with Ctrl+C (or: pkill -f mouse_trail.py)")
    Gtk.main()


if __name__ == "__main__":
    main()
