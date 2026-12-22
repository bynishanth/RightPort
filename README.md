<p align="center">
  <img src="assets/logo-256.png" width="96" alt="RightPort Logo" />
</p>

<h1 align="center">RightPort</h1>

<p align="center">
  <strong>Right device. Right port. Maximum speed.</strong><br/>
  A lightweight, 100% offline Windows 11/10 USB speed assistant that lives quietly in your system tray.
</p>

<p align="center">
  <a href="https://github.com/bynishanth/RightPort/releases/latest"><img alt="Latest Release" src="https://img.shields.io/github/v/release/bynishanth/RightPort?color=20D6A0&style=flat-square" /></a>
  <img alt="Platform" src="https://img.shields.io/badge/Windows-11%20%7C%2010%20x64-38BDF8?style=flat-square" />
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10%20LTS%20WPF-512BD4?style=flat-square" />
  <img alt="Offline First" src="https://img.shields.io/badge/Privacy-100%25%20Offline-20D6A0?style=flat-square" />
</p>

---

Millions of users plug external SSDs, hard drives, phones, hubs, and accessories into slow USB 2.0 ports, unpowered hubs, or unsuitable cables without realizing why transfers crawl. **Windows Device Manager still says *"This device is working properly."***

**RightPort** listens quietly via native Windows APIs (`SetupAPI`, `CfgMgr32`, `DeviceIoControl` USB Hub IOCTLs) and tells you immediately — in plain English — whether your device is getting its best possible connection.

---

## Screenshots

| Overview | Device Passport & Diagnostics |
| :---: | :---: |
| ![Overview](screenshots/01-overview.png) | ![Device Passport](screenshots/02-devices-passport.png) |

| Visual Port Map | Safe Speed Test |
| :---: | :---: |
| ![Port Map](screenshots/03-port-map.png) | ![Speed Test](screenshots/05-speed-test.png) |

| Transfer Estimator | History & Weekly Report |
| :---: | :---: |
| ![Transfer Estimator](screenshots/06-transfer-estimator.png) | ![History](screenshots/07-history-report.png) |

<p align="center">
  <img src="screenshots/09-notification-popup.png" width="380" alt="PulseBar Notification Popup" /><br/>
  <sub>Real PulseBar-style tray notification captured from live Lenovo IdeaPad Slim 3 + Seagate Expansion 2 TB HDD hardware.</sub>
</p>

---

## Key Features

- **Genuine Hardware Detection (No Admin Required)** — Enumerates host controllers, root hubs, external hubs, BOS SuperSpeedPlus descriptors, USB 2.0/3.x companion ports, **both `USBSTOR` and `UASPStor` (UAS)** storage protocols, and mounted drive letters via official Windows APIs.
- **Smart PulseBar Notifications** — Color-coded tray popups (Green / Amber / Red / Blue / Grey) with deduplication, Silent Mode, Gaming Mode, and smart suppression so ordinary USB 2.0 keyboards and mice never nag you.
- **Visual Port Map & *Map My Ports* Wizard** — Interactive Laptop, Desktop Tower, Mini PC, Docking Station, and Custom chassis diagrams. Merges companion logical ports automatically and **never guesses** left/right physical positions.
- **Fastest Port Memory & Explainable Diagnostics** — Tracks per-device connection history, ranks comparable ports without exaggerating minor HDD noise, and gives evidence + confidence + step-by-step actions.
- **Connection Lab** — Label passive cables, hubs, and adapters (since Windows cannot read passive cables or USB-C e-markers) and compare measured setups side by side.
- **Safe Built-In Speed Test** — **Read-only by default** using sector-aligned unbuffered I/O (`FILE_FLAG_NO_BUFFERING`). Write tests require explicit opt-in consent, create one unique temporary file, never overwrite user data, verify data, cancel immediately, and delete only what RightPort created.
- **Smart Transfer Time Estimator** — Uses your measured benchmarks (plus small-file metadata overhead and source read caps) to estimate copy times and time saved. Inspects folder metadata only — never file contents.
- **Live USB Activity Widget** — Optional compact/expanded taskbar widget reporting real device-level MB/s (stops polling completely when hidden).
- **Device Passport, Topology Explorer, Safe Eject & Weekly Report** — Custom names, plain-English controller tree, documented `CM_Request_Device_EjectW` safe removal, 7-day stability analysis, Markdown report export, and auto-redacted PNG benchmark cards.
- **100% Offline & Lightweight** — Zero accounts, zero telemetry, zero cloud, zero Chromium. Measured at **`0.0%` idle CPU** and **`55.9 MB` private memory** in tray mode (see [BENCHMARKS.md](BENCHMARKS.md)).

---

## Download & Install

Grab the latest release from **[Releases](https://github.com/bynishanth/RightPort/releases/latest)**:

- **Windows Installer (`RightPort-Setup-v1.0.0-win-x64.exe`, 51.4 MB)** — recommended; per-user install (no administrator rights required), optional desktop icon and launch at sign-in.
- **Portable ZIP (`RightPort-v1.0.0-win-x64-portable.zip`, 72.2 MB)** — self-contained (no .NET runtime required); extract to any folder and run `RightPort.exe`.

To rebuild both artifacts locally (with Inno Setup 6 installed):
```powershell
.\scripts\build-release.ps1 -Version 1.0.0
```

---

## Build From Source

**Requirements:** Windows 10/11 x64 and [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/bynishanth/RightPort.git
cd RightPort
dotnet restore RightPort.slnx
dotnet build RightPort.slnx -c Release
dotnet test tests/RightPort.Tests/RightPort.Tests.csproj -c Release --no-build
```

Create a self-contained portable ZIP:
```powershell
.\scripts\build-release.ps1 -Version 1.0.0
```

---

## Honest Technical Limitations

Windows user-mode APIs cannot read everything — RightPort stays strictly transparent instead of guessing:

- **Physical Left/Right Port Locations** are not reliably exposed by BIOS/ACPI across laptops → RightPort asks once via *Map My Ports*.
- **Passive Cables & USB-C E-Markers** are handled inside UCSI/TCPCI kernel drivers and hidden from user-mode apps → Connection Lab lets you label them.
- **USB4 / Thunderbolt** host routers do not expose a public `GUID_DEVINTERFACE_USB4` user-mode interface → RightPort only flags USB4/TB when explicitly present in PnP hardware IDs/descriptions.
- **Unrelated File Explorer Copy Progress** is not exposed by Windows → Activity Widget displays true device-level MB/s.

Full details in [RESEARCH.md](RESEARCH.md).

---

## Documentation

- [RESEARCH.md](RESEARCH.md) — USBView API analysis, competitive gaps, and OS limitations
- [ARCHITECTURE.md](ARCHITECTURE.md) — Solution architecture diagram and module breakdown
- [TESTING.md](TESTING.md) — Automated test results, real Lenovo hardware validation, pending physical checks
- [BENCHMARKS.md](BENCHMARKS.md) — Measured Release idle CPU, RAM, and enumeration speed
- [PRIVACY.md](PRIVACY.md) — Local-only guarantees and data retention controls
- [CHANGELOG.md](CHANGELOG.md) — Version history
- [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) — Open-source dependency licenses

---

## License

Built by [bynishanth](https://github.com/bynishanth). See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for dependency licenses.
