# Third-Party Notices (`THIRD_PARTY_NOTICES.md`)

RightPort uses minimal, maintained, permissively licensed dependencies. Zero Chromium, Electron, WebView2, or telemetry packages are bundled.

| Package | License | Purpose |
| :--- | :--- | :--- |
| .NET 10 Runtime & WPF (`Microsoft.NETCore.App`, `Microsoft.WindowsDesktop.App`) | MIT | Native Windows runtime, desktop UI framework, and inbox `NotifyIcon` |
| `CommunityToolkit.Mvvm` (8.4.2) | MIT | Lightweight source-generated MVVM (`ObservableObject`, `RelayCommand`) |
| `Microsoft.Data.Sqlite` (10.0.10) | MIT | Local offline SQLite database access |
| `SQLitePCLRaw.bundle_e_sqlite3` (transitive via `Microsoft.Data.Sqlite`) | Apache-2.0 / Public Domain (SQLite) | Embedded native SQLite 3 engine |
| `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk` (test-only) | Apache-2.0 / MIT | Automated unit & layout verification tests |

USB vendor ID lookup entries bundled inside `WindowsUsbIdsDatabase.cs` are standard publicly known USB-IF assigned Vendor IDs (e.g., Seagate `0x0BC2`, Intel `0x8086`, Samsung `0x04E8`, Western Digital `0x1058`, Logitech `0x046D`, SanDisk `0x0781`, Apple `0x05AC`).
