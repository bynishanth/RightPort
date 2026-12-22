# RightPort — Privacy & Local-Only Design (`PRIVACY.md`)

RightPort is built to operate **100% offline** with **zero external data transmission**.

## Guarantees
- **No accounts, no login, no ads, no analytics, no telemetry, no cloud storage, no external AI APIs.**
- **No administrator privileges required** for core USB detection, port mapping, notifications, safe eject, history, or benchmarking.
- **No automatic file modification:** read-only testing is the default. Write benchmarks require explicit opt-in confirmation, create a uniquely named temporary file only (`RightPort_Test_<guid>.tmp`), never overwrite existing files, never write raw disk sectors, and delete only files RightPort created.
- **No automatic benchmarks** on device arrival.
- **No automatic driver installation or USB configuration changes.**
- **No silent scanning of personal file contents.** Transfer Estimator inspects file sizes/counts only when the user explicitly selects files or folders.
- **Serial number protection:** Raw USB serial numbers are hashed locally with a randomly generated per-installation salt (`%LOCALAPPDATA%\RightPort\salt.bin`) via SHA-256 and never persisted in plaintext or rendered into shareable benchmark PNG cards.
- **Shareable card redaction:** Exported PNG performance cards exclude serial numbers, instance IDs, personal usernames, and file paths.

## Local Data Locations
- `%LOCALAPPDATA%\RightPort\rightport.db` — connection history, device profiles, port mappings, Connection Lab setups, benchmark records, weekly report snapshots (SQLite WAL).
- `%LOCALAPPDATA%\RightPort\settings.json` — user preferences (theme, notification duration, silent/gaming mode, hotkey, startup flag, logging toggle).
- `%LOCALAPPDATA%\RightPort\salt.bin` — 32-byte random local salt for device identity hashing.

## User Controls (in Settings)
- **Disable connection logging** (live monitoring remains active without writing history).
- **Disable notifications** / **Silent mode** / **Gaming mode**.
- **Forget individual device** (deletes device passport, connection history, and benchmarks for that device).
- **Clear history** (wipes connection events while keeping port maps/settings).
- **Export my data** (writes clean JSON export to a user-chosen path).
- **Delete all application data** (removes local database, settings, and salt).
