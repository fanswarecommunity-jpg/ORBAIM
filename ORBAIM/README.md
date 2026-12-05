# ORBAIM (.NET 10 / Windows x64)

Complete native Windows x64 C#/.NET 10 FPS Aim Trainer & Configuration Intelligence System built with OpenTK (OpenGL 3.3 Core), Dear ImGui (`ImGui.NET`), Windows Raw Input API (`WM_INPUT`), `Microsoft.Data.Sqlite`, Win32 native file dialogs/audio, and `System.Text.Json`.

## Included Modules
- **Dashboard & Navigation**: Unified native OpenGL/ImGui desktop shell covering Home, Play, Training, Ranked, Crosshair Overlay, Configuration Lab, Statistics, Leaderboards, and Settings.
- **3D Aim Training Engine & 5 Arena Maps**: 12 scenarios (`Gridshot`, `Microshot`, `Sixshot`, `Flicking`, `Tracking`, `Reactive Tracking`, `Target Switching`, `Precision`, `Speed Training`, `Dummy Practice` bots, `Sniper Practice` bots, `Custom Scenario`) across 5 selectable 3D arena maps (`Obsidian Grid`, `Cobalt Bunker`, `Helios Overpass`, `Cyber Range`, `Monolith Courtyard`), toggleable first-person `Assault Rifle` and `Sniper Rifle` weapon viewmodels, Right-Click ADS aiming, head/torso hitboxes, floating HP bars, hit sparks, crosshair + hitmarker, and procedural Win32 PCM audio feedback.
- **Anti-Cheat Shield, Ranked ELO & Online Archnemesis Top 100**: Hardware `WM_INPUT` authenticity verification, clock drift detection, cadence inspection, and SHA-256 SQLite seals protecting offline Ranked ELO (`No Rank` emblem through `Archnemesis`), plus the exclusive **Online Rank** leaderboard for verified `Archnemesis` (`#100 – #1`) players and SHA-256 AutoUpdater.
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

