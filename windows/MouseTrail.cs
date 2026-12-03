// MouseTrail - a colorful mouse trail for the Windows desktop.
// The trail (and the optional colored cursor) only appears while the desktop is the active window.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class Program
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main()
    {
        bool isNew;
        using (var m = new Mutex(true, "MouseTrail_SingleInstance", out isNew))
        {
            if (!isNew) return;
            SetProcessDPIAware();
            // Whatever happens: always restore the normal cursor
            AppDomain.CurrentDomain.ProcessExit += (s, e) => Cursors2.Restore();
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Cursors2.Restore();
            Application.EnableVisualStyles();
            Application.Run(new TrailWindow());
            Cursors2.Restore();
        }
    }
}

// ================= Settings (Settings.txt) =================
class Settings
{
    public float Width = 14f;
    public double Duration = 0.6;
    public double Speed = 1.0;
    public bool Glow = true;
    public float SegmentLength = 3f;
    public int SampleInterval = 2;
    public List<Color> Colors = new List<Color>();
    public Color? CursorColor = null;   // null = normal Windows cursor
    public Color CursorOutline = Color.Black;
    public List<string> Errors = new List<string>();

    public const string Template =
@"# ===== MouseTrail settings =====
# Change a value and save (Ctrl+S) - the program applies it immediately.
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

# The colors of the trail - in exactly this order, separated by commas.
# Only one color = single-colored trail.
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

# Color of the mouse cursor on the desktop. ""Default"" = normal Windows cursor.
CursorColor = Default

# Color of the outline around the mouse cursor
CursorOutline = Black
";

    static readonly Dictionary<string, Color> Names = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);

    static Settings()
    {
        Add(Color.FromArgb(255, 59, 48), "red", "rot");
        Add(Color.FromArgb(255, 149, 0), "orange");
        Add(Color.FromArgb(255, 214, 0), "yellow", "gelb");
        Add(Color.FromArgb(52, 199, 89), "green", "grün", "gruen");
        Add(Color.FromArgb(150, 240, 80), "lightgreen", "hellgrün", "hellgruen");
        Add(Color.FromArgb(0, 120, 40), "darkgreen", "dunkelgrün", "dunkelgruen");
        Add(Color.FromArgb(0, 210, 200), "turquoise", "türkis", "tuerkis");
        Add(Color.FromArgb(90, 200, 250), "lightblue", "hellblau");
        Add(Color.FromArgb(0, 122, 255), "blue", "blau");
        Add(Color.FromArgb(20, 40, 160), "darkblue", "dunkelblau");
        Add(Color.FromArgb(175, 82, 222), "purple", "violet", "lila", "violett");
        Add(Color.FromArgb(255, 45, 140), "pink");
        Add(Color.FromArgb(255, 160, 200), "rose", "rosa");
        Add(Color.FromArgb(255, 0, 255), "magenta");
        Add(Color.FromArgb(140, 90, 40), "brown", "braun");
        Add(Color.FromArgb(255, 200, 40), "gold");
        Add(Color.FromArgb(200, 200, 210), "silver", "silber");
        Add(Color.FromArgb(140, 140, 140), "gray", "grey", "grau");
        Add(Color.White, "white", "weiß", "weiss");
        Add(Color.Black, "black", "schwarz");
    }

    static void Add(Color c, params string[] names) { foreach (var n in names) Names[n] = c; }

    public static Settings Load(string path)
    {
        var st = new Settings();
        if (!File.Exists(path)) File.WriteAllText(path, Template, new UTF8Encoding(true));
        foreach (var raw in File.ReadAllLines(path))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            int eq = line.IndexOf('=');
            if (eq < 0) continue;
            string key = line.Substring(0, eq).Trim().ToLowerInvariant();
            string val = line.Substring(eq + 1).Trim();
            string low = val.ToLowerInvariant();
            switch (key)
            {
                case "width": st.Width = (float)Number(val, st.Width, 1, 200, st, key); break;
                case "duration": st.Duration = Number(val, st.Duration, 0.05, 10, st, key); break;
                case "speed": st.Speed = Number(val, st.Speed, 0, 20, st, key); break;
                case "sampleinterval": st.SampleInterval = (int)Math.Round(Number(val, st.SampleInterval, 1, 50, st, key)); break;
                case "segmentlength": st.SegmentLength = (float)Number(val, st.SegmentLength, 1, 100, st, key); break;
                case "glow": st.Glow = !(low == "no" || low == "off" || low == "false" || low == "0"); break;
                case "colors":
                    foreach (var part in val.Split(','))
                    {
                        if (part.Trim().Length == 0) continue;
                        Color? c = ParseColor(part);
                        if (c.HasValue) st.Colors.Add(c.Value); else st.Errors.Add("Unknown color: " + part.Trim());
                    }
                    break;
                case "cursorcolor":
                    if (low == "default" || low == "normal" || low.Length == 0) st.CursorColor = null;
                    else { st.CursorColor = ParseColor(val); if (!st.CursorColor.HasValue) st.Errors.Add("Unknown cursor color: " + val); }
                    break;
                case "cursoroutline":
                    { var c = ParseColor(val); if (c.HasValue) st.CursorOutline = c.Value; else st.Errors.Add("Unknown outline color: " + val); }
                    break;
                default:
                    st.Errors.Add("Unknown setting: " + line.Substring(0, eq).Trim());
                    break;
            }
        }
        if (st.Colors.Count == 0)
            foreach (var n in new[] { "red", "orange", "yellow", "green", "blue", "purple" }) st.Colors.Add(Names[n]);
        return st;
    }

    static double Number(string val, double old, double min, double max, Settings st, string key)
    {
        double d;
        if (double.TryParse(val.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
            return Math.Max(min, Math.Min(max, d));
        st.Errors.Add("Not a number for " + key + ": " + val);
        return old;
    }

    static Color? ParseColor(string s)
    {
        s = s.Trim();
        Color c;
        if (Names.TryGetValue(s, out c)) return c;
        if (s.StartsWith("#") && s.Length == 7)
        {
            int v;
            if (int.TryParse(s.Substring(1), NumberStyles.HexNumber, null, out v))
                return Color.FromArgb((v >> 16) & 255, (v >> 8) & 255, v & 255);
        }
        var known = Color.FromName(s);
        if (known.IsKnownColor) return known;
        return null;
    }
}

// ================= Colored mouse cursor =================
static class Cursors2
{
    static bool changed = false;

    public static void Apply(Color fill, Color outline)
    {
        int s = GetSystemMetrics(13); // SM_CXCURSOR
        if (s < 32) s = 32;
        float k = s / 32f;
        using (var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                var p = new[] { P(1.5f,1.5f,k), P(1.5f,21,k), P(6.5f,16.5f,k), P(9.5f,23.5f,k), P(12.5f,22,k), P(9.5f,15.5f,k), P(15.5f,15.5f,k) };
                using (var b = new SolidBrush(fill)) g.FillPolygon(b, p);
                using (var pen = new Pen(outline, 1.4f * k) { LineJoin = LineJoin.Round }) g.DrawPolygon(pen, p);
            }
            IntPtr hIcon = bmp.GetHicon();
            ICONINFO ii;
            GetIconInfo(hIcon, out ii);
            ii.fIcon = false;
            ii.xHotspot = (int)(1.5f * k);
            ii.yHotspot = (int)(1.5f * k);
            IntPtr cur = CreateIconIndirect(ref ii);
            DeleteObject(ii.hbmColor); DeleteObject(ii.hbmMask); DestroyIcon(hIcon);
            if (cur != IntPtr.Zero && SetSystemCursor(cur, 32512)) changed = true; // OCR_NORMAL
        }
    }

    public static void Restore()
    {
        if (!changed) return;
        SystemParametersInfo(0x57, 0, IntPtr.Zero, 0); // SPI_SETCURSORS: reload the Windows cursors
        changed = false;
    }

    static PointF P(float x, float y, float k) { return new PointF(x * k, y * k); }

    [StructLayout(LayoutKind.Sequential)]
    struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h, out ICONINFO ii);
    [DllImport("user32.dll")] static extern IntPtr CreateIconIndirect(ref ICONINFO ii);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetSystemCursor(IntPtr h, uint id);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint a, uint b, IntPtr c, uint d);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
}

// ================= Trail window =================
class TrailWindow : Form
{
    struct TrailPoint { public float X, Y; public double T; public double D; } // D = distance along the trail

    readonly List<TrailPoint> points = new List<TrailPoint>();
    // The mouse is read on its own thread every few ms (SampleInterval) - much more often than the screen is redrawn,
    // so fast circles stay round instead of turning into polygons.
    readonly List<TrailPoint> pending = new List<TrailPoint>();
    readonly object sampleLock = new object();
    volatile bool sampling, running = true;
    volatile int vsLeft, vsTop;
    Thread sampler;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly string settingsPath = Path.Combine(Application.StartupPath, "Settings.txt");
    Settings settings;
    DateTime settingsTime;
    double lastCheck;
    bool enabled = true;
    bool wasEmpty = false;
    bool cursorColored = false;
    Rectangle vs;

    IntPtr screenDC, memDC, dib, oldBmp;
    Bitmap image;
    Graphics g;

    public TrailWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        vs = SystemInformation.VirtualScreen;
        Bounds = vs;

        LoadSettings(false);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open settings", null, (s, e) => OpenSettings());
        var on = new ToolStripMenuItem("Trail enabled") { Checked = true, CheckOnClick = true };
        on.CheckedChanged += (s, e) => enabled = on.Checked;
        menu.Items.Add(on);
        menu.Items.Add("Exit", null, (s, e) => Close());
        tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        tray.Text = "MouseTrail";
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (s, e) => OpenSettings();
        tray.Visible = true;

        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (s, e) => CreateBuffer();

        timer.Interval = 15;
        timer.Tick += (s, e) => Tick();
    }

    void OpenSettings() { Process.Start("notepad.exe", "\"" + settingsPath + "\""); }

    void LoadSettings(bool notify)
    {
        try
        {
            settings = Settings.Load(settingsPath);
            settingsTime = File.GetLastWriteTime(settingsPath);
            cursorColored = false; // redraw the cursor with the new colors
            Cursors2.Restore();
            if (notify)
            {
                if (settings.Errors.Count > 0) tray.ShowBalloonTip(4000, "MouseTrail - problem in settings", string.Join("\n", settings.Errors), ToolTipIcon.Warning);
                else tray.ShowBalloonTip(1500, "MouseTrail", "Settings applied", ToolTipIcon.Info);
            }
        }
        catch (IOException) { /* file is being saved right now - try again later */ }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // LAYERED | TRANSPARENT (click-through) | TOOLWINDOW | NOACTIVATE | TOPMOST
            cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000 | 0x8;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        CreateBuffer();
        timer.Start();
        sampler = new Thread(SampleLoop) { IsBackground = true };
        sampler.Start();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        timer.Stop();
        running = false;
        Cursors2.Restore();
        tray.Visible = false;
        tray.Dispose();
        FreeBuffer();
        base.OnFormClosed(e);
    }

    // ---------- Drawing buffer (DIB with alpha channel) ----------
    void CreateBuffer()
    {
        FreeBuffer();
        vs = SystemInformation.VirtualScreen;
        vsLeft = vs.Left; vsTop = vs.Top;
        Bounds = vs;
        screenDC = GetDC(IntPtr.Zero);
        memDC = CreateCompatibleDC(screenDC);
        var bi = new BITMAPINFO();
        bi.biSize = Marshal.SizeOf(typeof(BITMAPINFO));
        bi.biWidth = vs.Width;
        bi.biHeight = -vs.Height; // top-down
        bi.biPlanes = 1;
        bi.biBitCount = 32;
        IntPtr bits;
        dib = CreateDIBSection(screenDC, ref bi, 0, out bits, IntPtr.Zero, 0);
        oldBmp = SelectObject(memDC, dib);
        image = new Bitmap(vs.Width, vs.Height, vs.Width * 4, PixelFormat.Format32bppPArgb, bits);
        g = Graphics.FromImage(image);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        wasEmpty = false;
    }

    void FreeBuffer()
    {
        if (g != null) { g.Dispose(); g = null; }
        if (image != null) { image.Dispose(); image = null; }
        if (memDC != IntPtr.Zero) { SelectObject(memDC, oldBmp); DeleteDC(memDC); memDC = IntPtr.Zero; }
        if (dib != IntPtr.Zero) { DeleteObject(dib); dib = IntPtr.Zero; }
        if (screenDC != IntPtr.Zero) { ReleaseDC(IntPtr.Zero, screenDC); screenDC = IntPtr.Zero; }
    }

    // ---------- Main loop ----------
    void SampleLoop()
    {
        timeBeginPeriod(1); // makes Thread.Sleep(2) really ~2 ms
        float lx = float.NaN, ly = 0;
        while (running)
        {
            if (sampling)
            {
                POINT p; GetCursorPos(out p);
                float x = p.X - vsLeft, y = p.Y - vsTop;
                if (float.IsNaN(lx) || Math.Abs(lx - x) + Math.Abs(ly - y) > 0.5f)
                {
                    lock (sampleLock) pending.Add(new TrailPoint { X = x, Y = y, T = clock.Elapsed.TotalSeconds });
                    lx = x; ly = y;
                }
            }
            else lx = float.NaN;
            var st = settings;
            Thread.Sleep(st != null ? st.SampleInterval : 2);
        }
        timeEndPeriod(1);
    }

    static float Spline(float p0, float p1, float p2, float p3, float u)
    {
        return 0.5f * (2 * p1 + (p2 - p0) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u * u + (3 * p1 - p0 - 3 * p2 + p3) * u * u * u);
    }

    void Tick()
    {
        double now = clock.Elapsed.TotalSeconds;

        // Settings file changed? (checked twice per second)
        if (now - lastCheck > 0.5)
        {
            lastCheck = now;
            try
            {
                if (!File.Exists(settingsPath) || File.GetLastWriteTime(settingsPath) != settingsTime) LoadSettings(true);
            }
            catch (IOException) { }
        }

        bool desktop = enabled && DesktopIsActive();

        // Color the cursor while the desktop is active
        bool wantColor = desktop && settings.CursorColor.HasValue;
        if (wantColor && !cursorColored) { Cursors2.Apply(settings.CursorColor.Value, settings.CursorOutline); cursorColored = true; }
        else if (!wantColor && cursorColored) { Cursors2.Restore(); cursorColored = false; }

        sampling = desktop;
        lock (sampleLock)
        {
            if (desktop)
                foreach (var q in pending)
                {
                    var r = q;
                    if (points.Count > 0)
                    {
                        var last = points[points.Count - 1];
                        r.D = last.D + Math.Sqrt((r.X - last.X) * (r.X - last.X) + (r.Y - last.Y) * (r.Y - last.Y));
                    }
                    points.Add(r);
                }
            pending.Clear();
        }
        if (!desktop) points.Clear();

        points.RemoveAll(q => now - q.T > settings.Duration);

        if (points.Count < 2)
        {
            if (!wasEmpty) { g.Clear(Color.Transparent); Present(); wasEmpty = true; }
            return;
        }
        wasEmpty = false;

        g.Clear(Color.Transparent);
        using (var pen = new Pen(Color.White, 1f))
        using (var glow = new Pen(Color.White, 1f))
        {
            pen.StartCap = pen.EndCap = glow.StartCap = glow.EndCap = LineCap.Round;
            int n = points.Count;
            for (int i = 1; i < n; i++)
            {
                // Smooth curve (Catmull-Rom spline) through the mouse positions, drawn in small pieces
                var p0 = points[Math.Max(i - 2, 0)]; var p1 = points[i - 1];
                var p2 = points[i]; var p3 = points[Math.Min(i + 1, n - 1)];
                double dist = p2.D - p1.D;
                int steps = Math.Max(1, Math.Min(300, (int)Math.Ceiling(dist / settings.SegmentLength)));
                float pieceLen = (float)(dist / steps);
                float px = p1.X, py = p1.Y;
                for (int s = 1; s <= steps; s++)
                {
                    float u = (float)s / steps;
                    float x = Spline(p0.X, p1.X, p2.X, p3.X, u);
                    float y = Spline(p0.Y, p1.Y, p2.Y, p3.Y, u);
                    double t = p1.T + (p2.T - p1.T) * u;
                    double d = p1.D + (p2.D - p1.D) * u;
                    float f = (float)(1 - (now - t) / settings.Duration); // 1 = new, 0 = old
                    if (f > 0)
                    {
                        Color color = ColorAt(d / 50.0 * settings.Speed);
                        float width = Math.Max(1f, settings.Width * (0.15f + 0.85f * f));
                        if (settings.Glow)
                        {
                            // less glow per piece when pieces are short, so overlapping caps don't get too bright
                            float glowAlpha = 70 * f * Math.Min(1f, 0.25f + pieceLen / (width * 2.2f));
                            glow.Color = Color.FromArgb((int)glowAlpha, color);
                            glow.Width = width * 2.2f;
                            g.DrawLine(glow, px, py, x, y);
                        }
                        pen.Color = Color.FromArgb((int)(230 * f), color);
                        pen.Width = width;
                        g.DrawLine(pen, px, py, x, y);
                    }
                    px = x; py = y;
                }
            }
        }
        Present();
    }

    // Color from the color list - smoothly blended, in the configured order
    Color ColorAt(double t)
    {
        var l = settings.Colors;
        if (l.Count == 1) return l[0];
        int n = l.Count;
        double pos = t % n;
        int i = (int)pos;
        double f = pos - i;
        Color c1 = l[i % n], c2 = l[(i + 1) % n];
        return Color.FromArgb(
            (int)(c1.R + (c2.R - c1.R) * f),
            (int)(c1.G + (c2.G - c1.G) * f),
            (int)(c1.B + (c2.B - c1.B) * f));
    }

    void Present()
    {
        var dst = new POINT { X = vs.Left, Y = vs.Top };
        var size = new SIZE { cx = vs.Width, cy = vs.Height };
        var src = new POINT();
        var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
        UpdateLayeredWindow(Handle, screenDC, ref dst, ref size, memDC, ref src, 0, ref blend, 2);
    }

    static bool DesktopIsActive()
    {
        IntPtr h = GetForegroundWindow();
        if (h == IntPtr.Zero) return true;
        var sb = new StringBuilder(64);
        GetClassName(h, sb, sb.Capacity);
        string k = sb.ToString();
        return k == "Progman" || k == "WorkerW";
    }

    // ---------- Windows API ----------
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFO
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        public int bmiColors;
    }

    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll")]
    static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT pDst, ref SIZE sz, IntPtr src, ref POINT pSrc, int key, ref BLENDFUNCTION bf, int flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")]
    static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr sec, uint off);
}
