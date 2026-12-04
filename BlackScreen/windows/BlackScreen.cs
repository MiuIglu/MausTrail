// BlackScreen - fills all monitors with black and hides the mouse cursor.
// Press Esc to close it.
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class BlackScreen
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main()
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        var f = new Form
        {
            Text = "BlackScreen",
            BackColor = Color.Black,
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Bounds = SystemInformation.VirtualScreen,   // all monitors
            TopMost = true,                             // also covers the taskbar
            KeyPreview = true,
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath),
        };
        f.Shown += (s, e) => { f.Activate(); Cursor.Hide(); };
        f.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) f.Close(); };
        f.FormClosed += (s, e) => Cursor.Show();
        Application.Run(f);
    }
}
