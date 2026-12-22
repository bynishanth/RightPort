# Testing & Validation Report (`TESTING.md`)

**Test Run Date:** December 22, 2026  
**Environment:** Windows 11 Home Single Language (`10.0.26300`, x64), .NET SDK `10.0.405`  
**Primary Test Hardware:** Lenovo IdeaPad Slim 3 `15IRH8` (`83EM`), Intel Core i7-13620H, 16 GB RAM, 512 GB NVMe SSD (`WD PC SN5000S`), Seagate Expansion 2 TB external HDD (`VID_0BC2&PID_2030`, `UASPStor`, `E:` exFAT).

---

## 1. Automated Unit & Integration Tests (`RightPort.Tests`)

Command run:
```powershell
dotnet test tests/RightPort.Tests/RightPort.Tests.csproj -c Release --no-build --nologo
```

Observed result:
- **Passed:** `10 / 10`
- **Failed:** `0`
- **Skipped:** `0`
- **Duration:** `675 ms`

| Test | Verifies | Result |
| :--- | :--- | :--- |
| `SpeedClassifier_NeverInfersNegotiatedSpeedFromBcdUsbOrTypeC` | Negotiated speed comes strictly from runtime hub IOCTL flags (`EX`/`EX_V2`), never `bcdUSB` or Type-C shape; missing `EX` returns `Unknown`. | PASS |
| `DeviceIdentity_HashesSerialAndNeverMergesIdenticalSerialLessDevices` | Salted HMAC-SHA256 hashing; raw serial excluded; identical devices without unique serials receive distinct ambiguous IDs and never merge. | PASS |
| `CompanionPortCorrelator_MergesUsb2AndUsb3PortsIntoOnePhysicalPort` | Union-find merges USB 2.0 + USB 3.x logical companion ports into a single canonical physical port retaining SuperSpeed capability. | PASS |
| `BottleneckEngine_DetectsDowngrade_DoesNotBlameHddOnSuperSpeed_HandlesMissingData` | Flags USB 3.x device on USB 2.0 hub as `Red`; explains mechanical HDD ceiling on SuperSpeed as `Green` (does not blame port); returns `Grey` when hardware data is missing. | PASS |
| `NotificationPolicy_SuppressesUsb2Mouse_Deduplicates_HonorsSilentAndGamingModes` | Suppresses ordinary USB 2.0 mice; alerts once for downgraded HDD then deduplicates; suppresses in Gaming mode. | PASS |
| `FastestPortMemory_And_ConnectionLab_DistinguishNoiseFromMeaningfulGains` | Does not claim minor ~3% HDD variance proves port superiority; compares hub vs direct configurations cleanly. | PASS |
| `TransferEstimator_UsesMeasuredData_AppliesSmallFilePenalty` | Uses measured throughput when available; computes time saved; applies small-file metadata overhead and flags uncertainty. | PASS |
| `StorageBenchmarkEngine_RequiresConsentForWrite_AndCleansUpTempFile_AndCancels` | Blocks write benchmark without explicit consent; verifies written data & deletes only its temp file; handles immediate cancellation with zero leftover files. | PASS |
| `SqliteDatabase_RoundTripsProfilesEventsPortsBenchmarksAndPrivacyForget` | SQLite WAL round-trip for profiles, custom names, events, port maps, benchmarks, JSON export, and per-device forget (preserving port map). | PASS |
| `LiveEnumeration_EnumeratesRealControllersAndDevicesWithoutCrashing` | Real Windows SetupAPI + USB Hub IOCTL + `UASPStor` volume correlation against live laptop hardware. | PASS |

---

## 2. Real Hardware Validation (Lenovo IdeaPad Slim 3 `15IRH8`)

Verified directly against Windows PnP (`Get-PnpDevice`, `Get-PnpDeviceProperty`, `Get-Volume`):

| Real Hardware Device | VID:PID | Category | Negotiated Speed | Protocol / Drive | Internal? | Companions Merged |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **Seagate Expansion HDD** | `0BC2:2030` | External HDD | **SuperSpeed (5000 Mbps)** | **UAS (`UASPStor`) · `E:` exFAT (1863 GB)** | No | 1 |
| **CASUE USB KB** | `2A7A:9005` | Keyboard | Low Speed (1.5 Mbps) | — | No | 1 |
| **HID Gaming Mouse** | `1BCF:08B8` | Mouse | Full Speed (12 Mbps) | Type-C connector (`True`) | No | 1 |
| **Integrated Camera** | `30C9:00A7` | Webcam | High Speed (480 Mbps) | — | Yes | 0 |
| **Intel(R) Wireless Bluetooth(R)** | `8087:0026` | Bluetooth Adapter | Full Speed (12 Mbps) | — | Yes | 0 |

- Host controllers detected: **2** (`Intel(R) USB 3.10 eXtensible Host Controller` + `Intel(R) USB 3.20 eXtensible Host Controller`).
- Physical ports after companion merge: **15**.
- Release UI launched cleanly with `Devices=5, Storage=1`, rendering all 8 views and the PulseBar notification popup (`screenshots/01-overview.png` through `09-notification-popup.png`).

---

## 3. Physical Tests Pending (Require Hands-On Plug/Unplug)

These end-to-end physical hardware tests require physically unplugging/reconnecting cables or hubs and have **not** yet been performed automatically:

- [ ] **Acceptance test steps 6–10:** Safely eject Seagate Expansion HDD, reconnect via a physical USB 2.0 hub, verify live `CM_Register_Notification` downgrade alert and "Show Best Port" recommendation.
- [ ] **Physical USB4 / Thunderbolt dock test:** Verify USB4 controller detection on a Thunderbolt 4 / USB4 host PC.
- [ ] **Multi-monitor DPI switch test:** Verify Live Activity Widget and tray popup placement across two monitors with different scaling factors.
- [ ] **Live Explorer copy throughput test:** Confirm Live Activity Widget matches real-time `PhysicalDisk` MB/s during a large file copy.
- [ ] **Mid-benchmark surprise removal test:** Confirm graceful error & cleanup when unplugging a flash drive during an active read/write test.
- [ ] **Inno Setup installer install/uninstall smoke test:** `RightPort-Setup-v1.0.0-win-x64.exe` (51.4 MB) compiled cleanly with Inno Setup 6.7.3; interactive install/uninstall walkthrough remains to be run by the user.
- [ ] **Cross-vendor verification:** Test on desktop motherboard (AMD/Intel) and non-Lenovo laptop chassis.
