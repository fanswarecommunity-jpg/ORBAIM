# ORBAIM (.NET 10 / Windows x64)

Complete native Windows x64 C#/.NET 10 FPS Aim Trainer & Configuration Intelligence System built with OpenTK (OpenGL 3.3 Core), Dear ImGui (`ImGui.NET`), Windows Raw Input API (`WM_INPUT`), `Microsoft.Data.Sqlite`, Win32 native file dialogs/audio, and `System.Text.Json`.

## Included Modules
- **Dashboard & Navigation**: Unified native OpenGL/ImGui desktop shell covering Home, Play, Training, Ranked, Crosshair Overlay, Configuration Lab, Statistics, Leaderboards, and Settings.
- **3D Aim Training Engine**: 12 scenarios (`Gridshot`, `Microshot`, `Sixshot`, `Flicking`, `Tracking`, `Reactive Tracking`, `Target Switching`, `Precision`, `Speed Training`, `Dummy Practice` bots, `Sniper Practice` bots, `Custom Scenario`) with configurable target size, velocity, distance, spawn rate, duration, Right-Click ADS aiming, head/torso hitboxes, floating HP bars, hit sparks, crosshair + hitmarker, and procedural Win32 PCM audio feedback.
- **Ranked ELO Ladder & Built-in AutoUpdater**: Offline Ranked ladder with custom emblem sprites (`Bronze 1–3` through `Archnemesis Top 100 – #1`) saved in SQLite, plus built-in GitHub Releases AutoUpdater with SHA-256 verification and silent relaunch.
- **External Crosshair Overlay & System Tray**: Transparent click-through Windows overlay with automatic foreground game detection, custom game profiles, and native Windows System Tray support.
- **Configuration Lab**: Read-only drag-and-drop & Windows file picker import, format detection, reversible Roblox Rivals pipeline (`Reverse + ASCII -1`), Explorer with search/category/confidence filters, Learning Mode explanations, Side-by-Side Diff Comparison, lossless native file exports, and SQLite profile management.
- **Offline SQLite Persistence**: Stores training sessions, ranked ELO profile, personal records, leaderboards, crosshair overlay profiles, configuration profiles, and user settings in `%LOCALAPPDATA%\ORBAIM\orbaim.db`.

## Build Single-File `ORBAIM.exe` (Windows PowerShell)

```powershell
cd ORBAIM
powershell -ExecutionPolicy Bypass -File .\Build.ps1
```

This runs:
1. `.NET 10 SDK` verification
2. `dotnet restore .\ORBAIM.sln`
3. `dotnet build .\ORBAIM.sln -c Release`
4. `dotnet test .\Tests\ORBAIM.Tests.csproj -c Release`
5. `dotnet publish .\ORBAIM.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o .\Build`

Output executable: `.\Build\ORBAIM.exe`.

## Build Windows Installer & Release Checksums

From the repository root (requires .NET 10 SDK + Inno Setup 6):

```powershell
powershell -ExecutionPolicy Bypass -File .\Build-Installer.ps1
```

See the root [README.md](../README.md) for Windows Installer packaging, `install.ps1`, GitHub Releases automation, and GitHub Pages website deployment.
Note: Standard Windows GPU OpenGL drivers and OS runtime components remain external system dependencies.

