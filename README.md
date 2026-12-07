# ORBAIM

**Train smarter. Aim better.**

ORBAIM is a native Windows desktop aim training and crosshair overlay application built with C# / .NET 10, OpenTK (OpenGL 3.3 Core), Dear ImGui (`ImGui.NET`), Windows Raw Input (`WM_INPUT`), `Microsoft.Data.Sqlite`, and Win32 native platform APIs — paired with **ORBAIMobile**, a full native Android (`net10.0-android` + OpenGL ES 3.0) companion app.

- **Official Download Website (GitHub Pages)**: https://fanswarecommunity-jpg.github.io/ORBAIM/
- **GitHub Repository**: https://github.com/fanswarecommunity-jpg/ORBAIM

---

## Key Features

- **3D Aim Training Engine & 9 Lit Arena Maps**: OpenGL 3.3 Core (Desktop) & OpenGL ES 3.0 (Android) arena with sky-dome gradients, directional/ambient lighting, distance fog, hardware input capture, configurable FOV, 9 selectable 3D environments (`Obsidian Grid`, `Cobalt Bunker`, `Helios Overpass`, `Cyber Range`, `Monolith Courtyard`, `Crimson Foundry`, `Arctic Observatory`, `Verdant Atrium`, `Nocturne District`), 5 auto-matched or manually selectable weapons (`Assault Rifle`, `Sniper Rifle`, `Tactical Pistol`, `Tactical SMG`, `Combat Shotgun`), pre-game Weapon + Ranked/Normal match selector, hit sparks, and procedural audio feedback.
- **13 Training Scenarios (Including 360° Move & Slide Combat Bots with Full Map Collisions)**: `Gridshot`, `Microshot`, `Sixshot`, `Flicking`, `Tracking`, `Reactive Tracking`, `Target Switching`, `Precision`, `Speed Training`, `Dummy Practice`, `Sniper Practice`, `Tactical Slide & Combat` (first-person WASD/slide/touch movement colliding accurately against cover blocks, map pillars/vents, and all 4 perimeter curbs with 360° flanking bots), and `Custom Scenario`.
- **Anti-Cheat Fair-Play Shield & Competitive Ranked / Normal Modes**: Switch between **Ranked (ELO Active)** and **Normal (Unranked)** right before launching any drill. Includes hardware input validation, SQLite SHA-256 tamper seals, offline ELO (`Bronze 1` through `Archnemesis`), and live **Online Archnemesis Top 100** sync via cached snapshot + automatic GitHub Issue verification (with rate-limit-free HTML/CDN fallbacks).
- **ORBAIMobile (Android APK)**: Full mobile implementation inside `ORBAIMobile/` with multi-touch FPS controls, 3D GL ES 3.0 rendering, floating system Crosshair Overlay (`SYSTEM_ALERT_WINDOW`), Config Lab decoder, SQLite stats, Ranked + Online Top 100, and automated APK build & release workflow (`ORBAIMobile-1.0.0` / `ORBAIMobile-1.0.0-beta`).
- **Beta Pre-Release Channel & Opt-In Downgrades**: Desktop (`v1.0.5-beta`) and Mobile (`ORBAIMobile-1.0.0-beta`) query rate-limit-free release feeds cleanly, honor opt-in `-beta` updates inside **Settings**, and allow explicit manual release downgrades.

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
