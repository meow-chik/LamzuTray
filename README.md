![LamzuTray](docs/banner.png)

[![Build](https://github.com/meow-chik/LamzuTray/actions/workflows/windows.yml/badge.svg)](https://github.com/meow-chik/LamzuTray/actions/workflows/windows.yml) [![Release](https://img.shields.io/github/v/release/meow-chik/LamzuTray?color=60dabc)](https://github.com/meow-chik/LamzuTray/releases/latest) ![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-3479bd) [![MIT](https://img.shields.io/badge/license-MIT-60dabc)](https://github.com/meow-chik/LamzuTray/blob/main/LICENSE)

**[Download LamzuTray.exe](https://github.com/meow-chik/LamzuTray/releases/latest/download/LamzuTray.exe)**


[Русская версия](docs/README.ru.md) · Windows 10/11 x64 · C# · 1.0.0

Check the battery of a **LAMZU MAYA X** at a glance. The Windows tray icon shows the percentage, turns blue while charging and can warn you when the battery runs low. The app reads USB HID reports locally. It needs no browser, account or background service.

![Settings in English with a simulated 100% reading](docs/settings.png)

## Run

1. Download **LamzuTray.exe** above. Exit any running beta from its tray menu. The executable is unsigned.
2. Keep the executable in a stable folder and start it. Look in the tray overflow if the icon is hidden.
3. Left-click to refresh. Right-click for settings, diagnostics, optional startup with Windows and exit. Switch between English and Russian in Settings and save your choice.

The default refresh interval is 30 seconds (5–300). The low battery alert defaults to 15% (1–50). A grey number is the last reading from this session when the receiver reports no connection. A question mark means no usable reading is available.

## Updates

Use **Check for updates** in the tray menu, or opt in to a daily check in Settings. The app asks GitHub for the latest stable release while running. Mouse data stays on your PC. You choose whether to open the release page and download the unsigned executable.

## Build and test

On 64-bit Windows with .NET Framework 4.8 and PowerShell, run from the repository root.

```powershell
.\build.ps1 -Test
```

The output is `build\LamzuTray.exe`. Omit `-Test` to compile only. Tests use sample reports and exercise the settings UI, including repeated switch redraws. They do not require a mouse. A live test still requires hardware.

## Compatibility

| MAYA X connection | USB VID:PID | Status |
| --- | --- | --- |
| 8K receiver | 373E:001E | Battery reading verified |
| USB cable | 373E:001C | Battery reading verified |

Only interface 2 is queried. Other models are not supported. Automatic sleep and wake still need hardware verification. If the icon shows **?**, move the mouse, refresh and check **Диагностика**. Include the connection type and diagnostic output in bug reports.

Preferences are stored under `HKCU\Software\LamzuTray`. Startup is opt-in and uses the `MayaTray` value under the current user's Run key. Disable it before moving or deleting the executable.

Independent community project. No affiliation with LAMZU.
