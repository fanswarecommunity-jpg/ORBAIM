# ORBAIM

**Train smarter. Aim better.**

ORBAIM is a native Windows desktop aim training and crosshair overlay application built with C# / .NET 10, OpenTK (OpenGL 3.3 Core), Dear ImGui (`ImGui.NET`), Windows Raw Input (`WM_INPUT`), `Microsoft.Data.Sqlite`, and Win32 native platform APIs.

---

## Key Features

- **3D Aim Training Engine**: OpenGL 3.3 Core arena with Raw Input mouse capture, configurable FOV, hit sparks, and low-latency procedural Win32 PCM audio feedback.
- **10 Training Scenarios**: `Gridshot`, `Microshot`, `Sixshot`, `Flicking`, `Tracking`, `Reactive Tracking`, `Target Switching`, `Precision`, `Speed Training`, and `Custom Scenario`.
- **Right-Click ADS Aiming**: Dedicated ADS sensitivity multiplier, smooth zoom FOV transition, and hold or toggle ADS behavior.
- **External Crosshair Overlay**: Transparent, click-through overlay over running games with automatic Windows foreground process detection, per-game crosshair profiles, and custom executable paths.
- **Crosshair Studio & Configuration Lab**: Interactive reticle designer plus a read-only Configuration Lab for inspecting, decoding (`Reverse + ASCII -1`), diffing, and exporting game configuration files.
- **Offline SQLite Persistence & System Tray**: Stores training history, leaderboards, crosshair presets, overlay bindings, and settings in `%LOCALAPPDATA%\ORBAIM\orbaim.db` with native Windows System Tray controls.

---

## System Requirements

- **OS**: Windows 10 (64-bit) or Windows 11 (64-bit)
- **Architecture**: `x64` (`AMD64`)
- **Graphics**: OpenGL 3.3-capable GPU and up-to-date graphics drivers
- **Runtime**: Self-contained .NET 10 runtime bundled in the Windows installer

---

## Installing ORBAIM (End Users)

### Option 1: Windows Installer (`ORBAIM-Setup-vX.Y.Z.exe`)

1. Download the latest `ORBAIM-Setup-vX.Y.Z.exe` from the **GitHub Releases** page (or the official GitHub Pages download website once deployed).
2. *(Optional)* Verify the SHA-256 digest against the attached `SHA256SUMS.txt`:
   ```powershell
   Get-FileHash .\ORBAIM-Setup-v1.0.0.exe -Algorithm SHA256
   ```
3. Run `ORBAIM-Setup-vX.Y.Z.exe`, choose your install folder (defaults to `%LOCALAPPDATA%\Programs\ORBAIM` or Program Files), and optionally enable the desktop shortcut.

### Option 2: PowerShell One-Line Install

> **Repository Setup Note:** Because this workspace copy was packaged without a `.git` directory, run `.\Configure-Repo.ps1` once inside your synchronized GitHub repository so `install.ps1` and this README contain your exact `<OWNER>`, `<REPOSITORY>`, and `<BRANCH>`.

Once configured and pushed, users can install ORBAIM in a single Windows PowerShell command:

```powershell
irm https://raw.githubusercontent.com/<OWNER>/<REPOSITORY>/<BRANCH>/install.ps1 | iex
```

`install.ps1` runs entirely over HTTPS, validates Windows 10/11 x64, downloads `ORBAIM-Setup-v*.exe` and `SHA256SUMS.txt`, strictly verifies the SHA-256 checksum (aborting if mismatched), launches the interactive setup wizard, and cleans up temporary files automatically.

---

## Upgrading & Uninstalling (Data Preservation)

- **Upgrades**: The Inno Setup installer uses a consistent `AppId` (`{8F4B9A2C-3E14-4C91-9A72-6D4E5F8A1201}`) to detect prior versions and upgrade cleanly in place without creating duplicate entries.
- **Uninstalling**: Standard uninstall via Windows **Apps & Features** or the Start Menu removes the installed program binaries and shortcuts.
- **User Data Safety**: `%LOCALAPPDATA%\ORBAIM\orbaim.db` (training scores, accuracy history, leaderboards, crosshair designs, game overlay profiles, and settings) is **always preserved** across upgrades and uninstallation.

---

## Building & Publishing (Maintainers)

### 1. Bind Repository Coordinates (One-Time Setup)

Inside your cloned GitHub repository on Windows:

```powershell
powershell -ExecutionPolicy Bypass -File .\Configure-Repo.ps1
```

This reads `git remote get-url origin` and stamps your real repository coordinates into `install.ps1`, `website/repo-config.json`, `README.md`, and `ORBAIM/README.md`.

### 2. Build Standalone `ORBAIM.exe`

```powershell
cd ORBAIM
powershell -ExecutionPolicy Bypass -File .\Build.ps1
```

### 3. Build Windows Installer (`ORBAIM-Setup-vX.Y.Z.exe`) & `SHA256SUMS.txt`

Requires **.NET 10 SDK (x64)** and **Inno Setup 6** (`ISCC.exe`):

```powershell
powershell -ExecutionPolicy Bypass -File .\Build-Installer.ps1
```

Outputs:
- `Releases\ORBAIM-Setup-vX.Y.Z.exe`
- `Releases\SHA256SUMS.txt`

### 4. Publish an Automated GitHub Release

Push a semantic version tag matching `v*.*.*`:

```powershell
git tag v1.0.0
git push origin v1.0.0
```

The `.github/workflows/release.yml` workflow builds on `windows-latest`, runs the `ORBAIM.Tests` xUnit suite, compiles `Installer\ORBAIM.iss`, computes `SHA256SUMS.txt`, and publishes both assets to GitHub Releases.

### 5. Enable the GitHub Pages Download Website

1. Push your repository (including `.github/workflows/pages.yml` and `website/`) to your default branch (`main`).
2. On GitHub, open **Settings → Pages** and set **Build and deployment → Source** to **GitHub Actions**.
3. The `Deploy ORBAIM Download Website to GitHub Pages` workflow automatically injects `${{ github.repository }}` into the deployed `website/` artifact and publishes the static download site.
