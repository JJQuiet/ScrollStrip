# ScrollStrip

Paint a map of your Windows precision touchpad. The finger's starting cell selects pointer motion, vertical scrolling, horizontal scrolling, or sideways motion controlling vertical scrolling.

> **Why?** Windows only supports edge scrolling for legacy (non-precision) touchpads via a driver shim. Modern precision touchpads expose a raw HID interface with no built-in edge-scroll support. ScrollStrip fills that gap without touching driver settings.


---

## Features

- **Editable start areas** — click a cell or drag a rectangle in the 40 × 24 map. Paint more rectangles to extend, split, or erase a region. Undo reverts the last edit.
- **Momentum / inertia** — flick and the page keeps coasting; adjustable strength (1–10)
- **Per-axis speed multiplier** — independent speed control for vertical and horizontal
- **Invert scroll direction** — per axis
- **Pointer-only areas**: the taskbar, desktop, non-client window frame, and adjustable strips at the top and bottom of each window client area (defaults: 88 and 24 DPI-scaled units). The rest accepts the configured scroll gesture, including nested chat and PDF panes. Content is selected by window geometry at touchdown without querying accessibility providers.
- **Cursor lock** — optionally locks the pointer in place while scrolling so it doesn't drift
- **Run at startup** — registers itself in `HKCU\...\Run` on request
- **Lives in the system tray** — no taskbar entry, double-click or right-click → Settings to configure

---

## Requirements

| Requirement | Details |
|---|---|
| OS | Windows 10 (1903+) or Windows 11 |
| Touchpad | Any **precision touchpad** (HID Digitizer, Usage Page 0x0D / Usage 0x05) |
| Runtime | [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0)  (shared with other applications) |

> **Check if your touchpad is a precision touchpad:** Settings → Bluetooth & devices → Touchpad. If you see "Your PC has a precision touchpad" it's supported.

---

## Installation

### Pre-built release

1. Download `ScrollStrip.exe` from the [Releases](../../releases) page.
2. Run it — a small icon appears in the system tray.
3. Right-click the tray icon → **Settings** to configure.

ScrollStrip needs no installation and writes no registry keys except the optional run-at-startup entry.

### Build from source

```
git clone https://github.com/JJQuiet/ScrollStrip.git
cd ScrollStrip
dotnet run
```

To publish the x64 application files (requires the .NET 10 SDK):

```
dotnet publish -c Release -o publish
```

Run `publish\ScrollStrip.exe` and keep the whole publish folder together. The installer and portable build both use the shared .NET 10 Windows Desktop Runtime. `--settings` opens Settings. A second launch opens Settings in the
existing process, so only one instance scrolls at a time.

---

## Usage

Open Settings from the tray and select a color in the touchpad map. The gray tool restores pointer movement to any painted area. Existing layouts are converted on first use. Changes take effect on the next gesture and are saved to `%AppData%\ScrollStrip\settings.json`. Scroll angle, speed, inversion, cursor lock and inertia are configurable. ScrollStrip is active whenever it is running. Quit from the tray to stop it.

## How it works

ScrollStrip creates a hidden message-only window and registers for **Raw Input** (`WM_INPUT`) on the precision touchpad HID device (Usage Page `0x0D`, Usage `0x05`). It never intercepts normal input — two-finger gestures, taps, and clicks all reach Windows as usual.

Each raw report is parsed using the Windows HID preparsed-data API (`HidP_GetValueCaps`, `HidP_GetUsageValue`, `HidP_GetUsages`) to extract per-finger contact IDs, normalised X/Y coordinates, and tip-switch state — without ever opening the device file.

When a single finger lands inside a painted scroll area, ScrollStrip tracks its movement and synthesises scroll events via `SendInput` (`MOUSEEVENTF_WHEEL` / `MOUSEEVENTF_HWHEEL`). Scroll amounts are sent as proportional integers each HID event, giving smooth sub-notch scrolling that works in every modern app.

On finger lift, a **100 ms velocity buffer** produces a launch velocity. A 16 ms timer then applies exponential decay to coast the page to a stop, mimicking the feel of native two-finger inertia.
