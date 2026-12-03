# QuickWifiTray

A tiny (**~24 KB**), ultra-low-RAM (**~12 MB**) Windows system tray widget for **1-click Wi-Fi switching** — without waiting for the sluggish Windows Wi-Fi flyout.

Built for anyone who wakes their laptop from sleep or needs to switch back to a specific Wi-Fi network immediately (for example, when a login or service requires a specific Wi-Fi IP) without waiting for Windows to scan networks in the UI.

---

## Features

- **1-Click Instant Switch**: Left-click the tray icon to immediately disconnect from your current Wi-Fi and connect straight to your **★ Primary** favourite network using `netsh wlan`.
- **Favourite Networks Manager**: Add or remove saved Windows Wi-Fi profiles (or type any SSID manually) and choose your **★ Primary** 1-click network.
- **Live IPv4 & 1-Click IP Copy**: Hover over the tray icon or right-click to view your connected SSID and IPv4 address. Click the status line in the menu to copy your IPv4 address to the clipboard.
- **Smart Auto-Switch on Wake**: Optionally reconnects to your **★ Primary** Wi-Fi when your PC wakes from sleep — **only if that network is in range**, so if you are at another location it leaves your current Wi-Fi untouched.
- **Pause / Start Control**: Right-click and choose **⏸ Pause / Stop** anytime to halt background polling, wake auto-switching, and accidental left-click switches when you don't want interruptions; click **▶ Start / Resume** whenever you're ready again.
- **Start with Windows**: Optional toggle to launch automatically on sign-in. On restart, QuickWifiTray automatically **resumes** (clearing any previous Pause) and connects to your **★ Primary** Wi-Fi if it is in range.
- **Zero Dependencies & Zero Telemetry**: Pure C# WinForms compiled against `.NET Framework 4.0` (built into Windows 10 & 11). Settings are stored locally in `%APPDATA%\QuickWifiTray\config.ini`.

---

## Icon Status Colors

| Color | Meaning |
| :--- | :--- |
| **Green** | Connected to one of your Favourite Wi-Fi networks |
| **Blue** | Connected to another (non-favourite) Wi-Fi network |
| **Amber** | Disconnecting / switching networks |
| **Gray** | Wi-Fi is disconnected |

---

## Installation

### Option 1: Download & Run (Recommended)
1. Go to the [Releases](https://github.com/NitinDeveloper8080/QuickWifiTray/releases) page and download **`QuickWifiTray.exe`**.
2. Place `QuickWifiTray.exe` anywhere you like (for example, `C:\Tools\QuickWifiTray\QuickWifiTray.exe`).
3. Double-click `QuickWifiTray.exe` — the icon will appear in your Windows system tray (check the `^` hidden icons arrow if it isn't pinned to the taskbar yet, and drag it onto the taskbar if you want it always visible).

> **Note on Windows SmartScreen:** Because the binary is unsigned, Windows may show a *"Windows protected your PC"* prompt on first run. Click **More info → Run anyway**, or build it yourself in 1 second using Option 2 below.

### Option 2: Build from Source (No Visual Studio Needed)
Every Windows 10 and Windows 11 PC already includes the `.NET Framework 4.0` C# compiler (`csc.exe`).

```bat
git clone https://github.com/NitinDeveloper8080/QuickWifiTray.git
cd QuickWifiTray
build.bat
```

This compiles `QuickWifiTray.cs` with `app.ico` into `QuickWifiTray.exe`.

---

## How to Use

### 1. Add Your Favourite Wi-Fi
1. **Right-click** the QuickWifiTray icon in the system tray → **Manage Favourites...** *(or left-click the icon if no favourites are saved yet)*.
2. Select a saved Windows Wi-Fi profile from the dropdown (or type an SSID) and click **Add** (or press **Enter**).
3. Select your main network in the list and click **Set ★ Primary** (or **double-click** it).

### 2. Daily Use
- **Left-click** the tray icon anytime to immediately disconnect and connect to your **★ Primary** Wi-Fi.
- **Right-click** the tray icon to:
  - See your current Wi-Fi and IPv4 address — **click it to copy the IP** to your clipboard.
  - Switch to any other saved favourite in 1 click.
  - Toggle **Auto-Switch on Wake (if in range)**.
  - Toggle **Show Connect Notifications**.
  - Toggle **Start with Windows**.
  - **Exit** the app.

---

## Troubleshooting

- **I don't see the icon after launching**: Click the **`^`** (Show hidden icons) arrow on the Windows taskbar near the clock, then drag the QuickWifiTray icon onto your taskbar so it stays visible.
- **It says network not found**: Make sure you have connected to that Wi-Fi at least once in Windows so a saved profile exists (`netsh wlan show profiles`).

---

## License

This project is licensed under the **[MIT License](LICENSE)** — free for anyone to use, modify, distribute, and sell for both **personal and commercial** purposes.
