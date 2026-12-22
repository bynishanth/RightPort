# Performance & Resource Benchmarks (`BENCHMARKS.md`)

All figures below were **measured directly** in `Release` mode on the primary test machine — no estimates or simulated metrics are reported.

## Test System
- **Device:** Lenovo IdeaPad Slim 3 `15IRH8` (`83EM`)
- **CPU:** 13th Gen Intel Core i7-13620H
- **RAM:** 16 GB
- **OS:** Windows 11 Home Single Language `10.0.26300` (64-bit)
- **Runtime:** .NET `10.0.405` SDK / WPF (`win-x64`)

## Idle Background Performance (`RightPort.exe --tray`)

Measured after a 4-second settle window in tray-only mode, averaged over a 4-second idle interval:

| Metric | Target Budget | Measured Value | Status |
| :--- | :--- | :--- | :--- |
| **Idle Average CPU** | `< 0.2%` | **`0.0%`** (0.000% over 4s window) | Meets budget (event-driven `CM_Register_Notification`) |
| **Idle Private Memory** | `~60 MB` | **`55.9 MB`** | Meets budget |
| **Idle Working Set (incl. shared .NET/WPF pages)** | Informational | **`114.1 MB`** | Expected for full .NET 10 WPF + DirectWrite runtime |
| **Network Activity** | `0` | **`0`** (zero HTTP/network code paths) | Meets budget |
| **Background Polling** | None | **None** (`PerformanceCounter` disabled when widget hidden) | Meets budget |

## Hardware Enumeration Speed
- Full real-hardware enumeration (2 Intel xHCI controllers, 15 physical ports post-companion-merge, 5 devices, SetupAPI + USB Hub IOCTLs + `UASPStor` volume extent mapping): **`401 ms`** (`LiveEnumeration_EnumeratesRealControllersAndDevicesWithoutCrashing`).

## Storage Benchmark Methodology
RightPort's built-in Speed Test uses:
- **Read-only by default** on an existing user-selected file.
- **Sector-aligned unbuffered I/O** (`FILE_FLAG_NO_BUFFERING` + `VirtualAlloc` 4 KB-aligned buffer; `FILE_FLAG_WRITE_THROUGH` on explicitly authorized write tests) to bypass the Windows Cache Manager.
- **Real storage benchmark numbers:** Not pre-populated; run Speed Test inside RightPort on your own drives to record actual MB/s figures without touching existing files.
