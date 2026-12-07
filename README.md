# ORBAIM

**Train smarter. Aim better.**

ORBAIM is a native Windows desktop aim training and crosshair overlay application built with C# / .NET 10, OpenTK (OpenGL 3.3 Core), Dear ImGui (`ImGui.NET`), Windows Raw Input (`WM_INPUT`), `Microsoft.Data.Sqlite`, and Win32 native platform APIs.

- **Official Download Website (GitHub Pages)**: https://fanswarecommunity-jpg.github.io/ORBAIM/
- **GitHub Repository**: https://github.com/fanswarecommunity-jpg/ORBAIM

---

## Key Features

- **3D Aim Training Engine & 9 Lit Arena Maps**: OpenGL 3.3 Core arena with sky-dome gradients, directional/ambient lighting, distance fog, Raw Input mouse capture, configurable FOV, 9 selectable 3D environments (`Obsidian Grid`, `Cobalt Bunker`, `Helios Overpass`, `Cyber Range`, `Monolith Courtyard`, `Crimson Foundry`, `Arctic Observatory`, `Verdant Atrium`, `Nocturne District`), 5 auto-matched or manually selectable weapon viewmodels (`Assault Rifle`, `Sniper Rifle`, `Tactical Pistol`, `Tactical SMG`, `Combat Shotgun`), hit sparks, and low-latency procedural Win32 PCM audio feedback.
- **13 Training Scenarios (Including 360° Move & Slide Combat Bots)**: `Gridshot`, `Microshot`, `Sixshot`, `Flicking`, `Tracking`, `Reactive Tracking`, `Target Switching`, `Precision`, `Speed Training`, `Dummy Practice` (250 HP strafing bots), `Sniper Practice` (headshot-multiplier peeking bots), `Tactical Slide & Combat` (first-person WASD/slide movement around cover with configurable keybinds and 360° flanking bots that fire back from front and behind), and `Custom Scenario`.
- **Anti-Cheat Fair-Play Shield & Competitive Ranked ELO**: Hardware `WM_INPUT` authenticity validation (tolerant of pause states, frame hitches, and OS companion drivers), monotonic vs wall clock drift checks, click/reaction cadence inspection, and SHA-256 SQLite tamper seals guarding offline ELO (`No Rank` silver emblem, `Bronze 1–3`, `Silver 1–3`, `Gold 1–3`, `Platinum 1–3`, `Diamond 1–3`, `Onyx 1–3`, `Nemesis`, and `Archnemesis`) plus an exclusive live **Online Rank** leaderboard for verified `Archnemesis` (`#100 – #1`) players synced from signed snapshot entries and verified GitHub Issue claims.
- **Right-Click ADS Aiming**: Dedicated ADS sensitivity multiplier, smooth zoom FOV transition, optical scope reticle for Sniper Rifle ADS, and hold or toggle ADS behavior.
- **External Crosshair Overlay**: Transparent, click-through overlay over running games with automatic Windows foreground process detection, per-game crosshair profiles, and custom executable paths.
- **Crosshair Studio & Configuration Lab**: Interactive reticle designer plus a read-only Configuration Lab for inspecting, decoding (`Reverse + ASCII -1`), diffing, and exporting game configuration files.
- **Offline SQLite Persistence, System Tray, Beta Channel & Opt-In Downgrades**: Stores training history, ranked ratings, leaderboards, crosshair presets, overlay bindings, and settings in `%LOCALAPPDATA%\ORBAIM\orbaim.db` with System Tray controls, SHA-256 verified stable updates (ignoring `-beta` pre-releases unless explicitly enabled in **Settings → Updates**), and an explicit opt-in release switcher/downgrade tool.

---

## System Requirements

- **OS**: Windows 10 (64-bit) or Windows 11 (64-bit)
- **Architecture**: `x64` (`AMD64`)
- **Graphics**: OpenGL 3.3-capable GPU and up-to-date graphics drivers
- **Runtime**: Self-contained .NET 10 runtime bundled in the Windows installer

---

## Installing ORBAIM (End Users)

### Option 1: Official Download Page or Windows Installer (`ORBAIM-Setup-vX.Y.Z.exe`)

1. Download the latest `ORBAIM-Setup-vX.Y.Z.exe` from the [ORBAIM Download Page](https://fanswarecommunity-jpg.github.io/ORBAIM/) or [GitHub Releases](https://github.com/fanswarecommunity-jpg/ORBAIM/releases).
2. *(Optional)* Verify the SHA-256 digest against the attached `SHA256SUMS.txt`:
   ```powershell
   Get-FileHash .\ORBAIM-Setup-v1.0.5.exe -Algorithm SHA256
   ```
3. Run `ORBAIM-Setup-vX.Y.Z.exe`, choose your install folder (defaults to `%LOCALAPPDATA%\Programs\ORBAIM` or Program Files), and optionally enable the desktop shortcut.

### Option 2: PowerShell One-Line Install

Run directly from a standard Windows PowerShell prompt:

```powershell
irm https://raw.githubusercontent.com/fanswarecommunity-jpg/ORBAIM/main/install.ps1 | iex
```

`install.ps1` runs entirely over HTTPS, validates Windows 10/11 x64, downloads `ORBAIM-Setup-v*.exe` and `SHA256SUMS.txt`, strictly verifies the SHA-256 checksum (aborting if mismatched), launches the interactive setup wizard, and cleans up temporary files automatically.

---

## Upgrading & Uninstalling (Data Preservation)

- **Upgrades**: The Inno Setup installer uses a consistent `AppId` (`{8F4B9A2C-3E14-4C91-9A72-6D4E5F8A1201}`) and automatically runs the previous version's silent uninstaller before installing the new release, removing stale binaries without duplicate entries.
- **Uninstalling**: Standard uninstall via Windows **Apps & Features** or the Start Menu removes the installed program binaries and shortcuts.
- **User Data Safety**: `%LOCALAPPDATA%\ORBAIM\orbaim.db` (training scores, accuracy history, leaderboards, crosshair designs, game overlay profiles, and settings) is **always preserved** across upgrades and uninstallation.

---

## Building & Publishing (Maintainers)

### 1. Build Standalone `ORBAIM.exe`

```powershell
cd ORBAIM
powershell -ExecutionPolicy Bypass -File .\Build.ps1
```

### 2. Build Windows Installer (`ORBAIM-Setup-vX.Y.Z.exe`) & `SHA256SUMS.txt`

Requires **.NET 10 SDK (x64)** and **Inno Setup 6** (`ISCC.exe`):

```powershell
powershell -ExecutionPolicy Bypass -File .\Build-Installer.ps1
```

Outputs:
- `Releases\ORBAIM-Setup-vX.Y.Z.exe`
- `Releases\SHA256SUMS.txt`

### 3. Publish an Automated GitHub Release

Run the helper script from your Windows repository root (or tag/push manually):

```powershell
powershell -ExecutionPolicy Bypass -File .\Publish-Release.ps1
```

Or push a semantic version tag directly:

```powershell
git add -A
git commit -m "Publish ORBAIM v1.0.5"
git push origin main
git tag v1.0.5
git push origin v1.0.5
```

The `.github/workflows/release.yml` workflow builds on `windows-latest`, runs the `ORBAIM.Tests` xUnit suite, compiles `Installer\ORBAIM.iss`, computes `SHA256SUMS.txt`, and publishes both assets to [GitHub Releases](https://github.com/fanswarecommunity-jpg/ORBAIM/releases). You can also trigger it manually via **Actions → Build & Publish ORBAIM Windows Release → Run workflow**.

### 4. GitHub Pages Website (`main` / `docs`)

The download website lives directly in `docs/` on branch `main` and publishes to https://fanswarecommunity-jpg.github.io/ORBAIM/ when GitHub Pages is set to **Deploy from a branch → `main` → `/docs`**.
