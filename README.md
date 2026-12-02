# MouseTrail 🖱️🌈

A small Windows program that leaves a colorful, glowing **trail behind your mouse cursor** — but only while you are on the **desktop**. As soon as you click into another program, the trail disappears so it never gets in your way.

You can also give the mouse cursor its own color while you are on the desktop.

## Features

- 🌈 Smooth, fading mouse trail in any colors you like
- 🎨 Choose the colors and their order, the width, length and speed of the trail
- ✨ Optional glow effect
- 🖱️ Optional colored mouse cursor (only on the desktop)
- 🖥️ Works with multiple monitors
- 👆 Click-through: the trail never blocks your clicks
- ⚡ Settings are applied instantly when you save the settings file

## Download & start

1. Go to [**Releases**](../../releases) and download `MouseTrail.exe`.
2. Put it in its own folder and double-click it.
3. Click on an empty spot on your desktop and move the mouse.

> **Windows warning:** Because the program is not signed, Windows may show *"Windows protected your PC"*. Click **More info** → **Run anyway**.

The program runs in the background. You can find its icon in the system tray (bottom right of the taskbar):

| Action | What it does |
|---|---|
| Double-click the icon | Open the settings |
| Right-click → **Open settings** | Open the settings |
| Right-click → **Trail enabled** | Turn the trail on/off |
| Right-click → **Exit** | Close the program |

## Settings

On the first start, the program creates a file called `Settings.txt` next to `MouseTrail.exe`. Open it (double-click the tray icon), change a value and save with **Ctrl+S** — the change is applied immediately.

| Setting | Meaning | Example |
|---|---|---|
| `Width` | Thickness of the trail in pixels | `Width = 14` |
| `Duration` | How long the trail stays visible (seconds) | `Duration = 0.6` |
| `Colors` | Trail colors, in this order, separated by commas | `Colors = Red, Orange, Yellow, Green, Blue, Purple` |
| `Speed` | How fast the colors change along the trail | `Speed = 1` |
| `Glow` | Glow effect around the trail (`yes` / `no`) | `Glow = yes` |
| `CursorColor` | Color of the mouse cursor on the desktop (`Default` = normal cursor) | `CursorColor = Pink` |
| `CursorOutline` | Color of the outline around the cursor | `CursorOutline = Black` |

**Colors** can be written as a name — Red, Orange, Yellow, Green, LightGreen, DarkGreen, Turquoise, LightBlue, Blue, DarkBlue, Purple, Pink, Rose, Magenta, Brown, Gold, Silver, Gray, White, Black — or as a color code like `#FF8800`.

If something in the file is wrong (for example a misspelled color), a small message appears at the bottom right of the screen.

### Example: an "ocean" trail with a turquoise cursor

```
Width = 20
Duration = 1
Colors = DarkBlue, Blue, Turquoise, White
Speed = 0.5
Glow = yes
CursorColor = Turquoise
CursorOutline = White
```

## Build it yourself

No extra tools needed — the C# compiler is already part of Windows (.NET Framework 4).

```powershell
& "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize /win32icon:MouseTrail.ico /out:MouseTrail.exe MouseTrail.cs
```

To redraw the icon (`MouseTrail.ico`):

```powershell
powershell -ExecutionPolicy Bypass -File .\CreateIcon.ps1
```

## Files

| File | Content |
|---|---|
| `MouseTrail.cs` | The whole program (C#, Windows Forms) |
| `MouseTrail.ico` | The program icon |
| `CreateIcon.ps1` | Script that draws the icon |
| `Settings.txt` | Example settings (created automatically on first start) |
