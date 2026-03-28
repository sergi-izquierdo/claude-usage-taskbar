# Claude Usage Taskbar Widget

A native Windows taskbar widget that displays your Claude.ai usage in real-time — session limits, daily limits, reset timers — directly on the taskbar.

## Install

1. Download the latest `.zip` from [Releases](../../releases)
2. Extract anywhere (e.g., `C:\Tools\ClaudeUsageTaskbar\`)
3. Run `ClaudeUsageTaskbar.exe`
4. Sign in to your Claude account in the login window
5. The widget docks onto your taskbar and starts showing usage

**Requirements:** Windows 10 (1809+) or Windows 11. WebView2 Runtime is required (pre-installed on Windows 11; [download for Windows 10](https://developer.microsoft.com/en-us/microsoft-edge/webview2/)).

## Features

- **Three display modes:** Minimal (text), Compact Bars, Rich (bars + timer + tier)
- **Taskbar-docked:** Uses the Windows AppBar API — reserves space on the taskbar like a native element
- **Click-to-expand flyout:** Detailed gauges, reset timers, 7-day usage history
- **Auto-refresh:** Polls every 60s (configurable 30s–5min)
- **Dark/Light theme:** Follows your Windows system theme
- **Start on login:** Optional auto-start with Windows
- **Privacy-first:** No telemetry. Session stored locally with Windows DPAPI encryption. Only communicates with claude.ai.

## Build from Source

```bash
# Prerequisites: .NET 8 SDK
dotnet build
dotnet run --project ClaudeUsageTaskbar
```

### Publish a self-contained .exe

```bash
dotnet publish ClaudeUsageTaskbar -c Release
```

Output: `ClaudeUsageTaskbar/bin/Release/net8.0-windows/win-x64/publish/ClaudeUsageTaskbar.exe`

## How Authentication Works

The app opens a standard browser window (WebView2) where you sign into claude.ai with your normal credentials. After login, the app reads the session cookie from the browser and uses it to poll the Claude usage API. The cookie is stored locally, encrypted with Windows DPAPI (tied to your Windows user account). No credentials are ever sent anywhere except directly to claude.ai.

## Troubleshooting

- **"WebView2 Runtime is required"** — Install from https://developer.microsoft.com/en-us/microsoft-edge/webview2/
- **Widget doesn't appear on taskbar** — Try right-clicking the taskbar and ensuring no other AppBar is conflicting. Restart the app.
- **"Login" shown in red** — Your claude.ai session expired. Click the widget and press "Re-login" in the flyout.
- **Stale data** — Check your internet connection. The widget shows cached data with a warning dot when offline.

## Data Storage

All data is stored in `%APPDATA%\claude-usage-taskbar\`:
- `settings.json` — your preferences
- `session.dat` — encrypted session cookie (DPAPI)
- `usage-history.json` — 7-day usage cache

Delete this folder for a clean uninstall.

## License

MIT
