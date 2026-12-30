# AudioRoute

> An open-source Windows 11 audio control panel: per-app playback routing, system default output and microphone switching, master output volume and microphone input volume — all in one main window and a compact tray flyout.

[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%2011%20x64-0078D4)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)

[简体中文](README.md) | **English**

- **Website**: <https://liuxcfreddy.github.io/AudioRoute/>
- **Downloads**: [GitHub Releases](https://github.com/liuxcfreddy/AudioRoute/releases) (mirror: [Gitee Releases](https://gitee.com/liuxcfreddy/AudioRoute/releases))
- **Source**: [GitHub (primary)](https://github.com/liuxcfreddy/AudioRoute) · [Gitee (mirror)](https://gitee.com/liuxcfreddy/AudioRoute)
- **Version**: v0.4.4 · [Release notes](docs/releases/v0.4.4.md) · [CHANGELOG](CHANGELOG.md)
- **License**: MIT · Local-first, no account, no telemetry, no ads

> **Note**: The app UI is currently **Simplified Chinese**. This document describes the features and usage in English.

---

## Features

- **Per-app playback routing**: assign a playback output to each app with one click (same mechanism as the Windows volume mixer), with synced per-app volume, mute and live peak meters. Switch any app back to **System default** anytime, or let it fall back automatically when its target device disconnects.
- **Global default output switching**: sets and verifies all three default roles — default output, multimedia output and communications output — in one action. Available from the playback page bar, the tray flyout, device management and the tray context menu.
- **Default microphone & input volume**: switches Windows default input and default communications input together, with input volume and mute controls for the active microphone.
- **Master output volume**: controls the master volume and mute of the current default output device, syncing automatically with external changes from keyboard volume keys or system settings.
- **Tray & compact flyout**: left-click the tray icon for the bottom-right quick control panel; right-click for the context menu. Supports auto-hide on focus loss, close-to-tray, optional start-at-login and single-instance operation.
- **Light & dark themes**: switch instantly in Settings → Appearance between the original dark navy theme and a light blue-white theme using Windows accent blue `#0078D4`. The choice is saved in `ui.json` and applies to both the main window and the flyout.
- **Manual updates & diagnostics**: check for updates manually from Settings (tries GitHub first when download speed is at least 1 MB/s, falls back to the Gitee mirror when at least 500 KB/s, and reports an explicit failure when both are too slow) (no background auto-update). The Diagnostics page exports sanitized diagnostic archives, reapplies routes or restores per-app output overrides.

---

## Screenshots

| Playback routing | Tray flyout · Playback |
| --- | --- |
| ![Playback routing](docs/screenshots/main-playback.png) | ![Tray flyout playback](docs/screenshots/flyout-playback.png) |

| Microphone | Device management |
| --- | --- |
| ![Microphone](docs/screenshots/main-microphone.png) | ![Device management](docs/screenshots/main-devices.png) |

| Settings & updates | Diagnostics & restore |
| --- | --- |
| ![Settings and updates](docs/screenshots/main-settings.png) | ![Diagnostics](docs/screenshots/main-diagnostics.png) |

More screenshots are available in [`docs/screenshots/`](docs/screenshots/).

---

## Downloads & installation

**Requirements**: Windows 11 24H2 (build 26100) or later, x64. Ships with the .NET 10 runtime included; no drivers, virtual audio cables or VB-CABLE needed.

| Edition | Download | Details |
| --- | --- | --- |
| **Installer (MSI)** | [`AudioRoute-0.4.4-x64.msi`](https://github.com/liuxcfreddy/AudioRoute/releases/download/v0.4.4/AudioRoute-0.4.4-x64.msi) | Windows Installer wizard. Installs to `C:\Program Files\AudioRoute\` by default with a Start Menu shortcut and uninstall entry. Requires UAC elevation to install/upgrade. |
| **Portable (ZIP)** | [`AudioRoute-0.4.4-win-x64-portable.zip`](https://github.com/liuxcfreddy/AudioRoute/releases/download/v0.4.4/AudioRoute-0.4.4-win-x64-portable.zip) | Extract anywhere and run `AudioRoute\AudioRoute.exe`. No admin rights required; no Start Menu or uninstall registry entries. |

- **Upgrades**: running a newer MSI upgrades the installed edition while preserving settings. Installed 0.4.1 – 0.4.3 builds get a Windows notification at startup when a new version is available, or can update via **Settings → Check for updates** (GitHub first with Gitee mirror fallback) once v0.4.4 is published; for v0.4.0 or earlier, download the v0.4.4 MSI manually. For the portable edition, close the app and extract the new ZIP over the old folder.
- **Unsigned binaries**: releases are not code-signed yet, so Windows may show an "Unknown publisher" or SmartScreen prompt. Verify downloads against `SHA256SUMS.txt` on the release page (`Get-FileHash <file> -Algorithm SHA256`).
- **Download source**: primary downloads are hosted on GitHub Releases. If direct GitHub downloads are slow on your network, the [Gitee mirror release](https://gitee.com/liuxcfreddy/AudioRoute/releases/tag/v0.4.4) hosts identical files with the same SHA-256 hashes.
- **Data & uninstalling**: settings, rules and logs live in `%LOCALAPPDATA%\AudioRoute` and are kept when uninstalling. Both editions share this folder — do not run both at the same time.
- **Start at login**: controlled in Settings (writes the per-user `Run` registry value). When switching from portable to installed, toggle start-at-login once more so it points to the new executable path.

---

## Usage basics

1. **Route an app**: open **Playback Routing** and click **Set as primary output** in a device's column. Use the **System default** column to follow the Windows default output again.
2. **Switch default devices**: use the default output bar, tray flyout or tray menu for output; use the Microphone page or flyout tab for the default input device.
3. **Tray behavior**: left-click the tray icon to toggle the quick panel; right-click for output switching, auto-start and quit. Closing the main window hides it to the tray; only **Quit AudioRoute** terminates the app.
4. **What happens on exit**: exiting **does not revert** per-app routing, default devices or volume settings (they behave like native Windows settings). Clear rules per app with **System default**, or use **Diagnostics → Restore all system changes** to remove per-app endpoint overrides.
5. **Change skin**: open **Settings → Appearance** to switch instantly between the default dark theme and the light blue-white theme with Windows accent blue `#0078D4`; the choice is saved automatically.

---

## Scope & limitations

- The UI is currently **Simplified Chinese** only; Windows 11 x64 (24H2+) only.
- **No per-app microphone assignment**: microphone switching is global (system default input). Apps that lock their own input device must be configured inside those apps.
- Per-app routing targets whole processes (by executable), not individual windows. Some apps do not migrate already-open audio streams; the UI marks these as **restart required**. Exclusive mode (WASAPI Exclusive / ASIO) may bypass system routing.
- Per-app endpoint and default-device switching rely partly on undocumented Windows interfaces. If a major Windows update changes them, AudioRoute degrades gracefully and offers shortcuts to the system settings.
- Some Bluetooth hands-free or special devices do not expose endpoint volume control; volume sliders are disabled for those devices.

---

## How it works

AudioRoute is a single-process WPF application (C# / .NET 10) that uses [NAudio](https://github.com/naudio/NAudio) for Core Audio sessions and peak meters. It does not inject into processes or touch audio streams:

- **Per-app playback**: `AudioPolicyConfig` per-application endpoint policy.
- **Default devices**: `IPolicyConfig` writes defaults with read-back verification.
- **Volume & mute**: the public `IAudioEndpointVolume` endpoint volume interface.

Architecture details (in Chinese) are in [docs/architecture.md](docs/architecture.md).

---

## Build from source

Prerequisite: **.NET 10 SDK** (x64). WiX Toolset v6 for the MSI is restored automatically via NuGet.

```powershell
# Build & test
dotnet build AudioRoute.sln -c Debug
dotnet test AudioRoute.sln -c Debug

# Self-contained publish (to dist\AudioRoute)
powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\publish.ps1

# Build portable ZIP + MSI + checksums (to dist\release)
powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\package.ps1
```

See [docs/development.md](docs/development.md) (in Chinese) for packaging scripts and probe tools.

---

## Testing, docs & contributing

- **Tests**: 57 xUnit unit tests covering the flyout state machine, atomic config storage/recovery, routing helpers, diagnostics sanitization and update checks. Full verification notes (in Chinese): [docs/testing.md](docs/testing.md).
- **Documentation** (primarily in Chinese):
  - [Product & UX](docs/product.md)
  - [Architecture](docs/architecture.md)
  - [Development guide](docs/development.md)
  - [Roadmap & risks](docs/roadmap.md)
  - [Documentation index](docs/README.md)
- **Contributing**: read [CONTRIBUTING.md](CONTRIBUTING.md) or open an issue in [GitHub Issues](https://github.com/liuxcfreddy/AudioRoute/issues). Run the unit tests before submitting a pull request.

---

## License

Licensed under the [MIT License](LICENSE). Third-party licenses are listed in [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt).

> Note: some Windows interfaces used by this project are undocumented. Please use the software in compliance with applicable laws and regulations.
