# ORBAIM (.NET 10 / Windows x64)

Complete native Windows x64 C#/.NET 10 FPS Aim Trainer & Configuration Intelligence System built with OpenTK (OpenGL 3.3 Core), Dear ImGui (`ImGui.NET`), Windows Raw Input API (`WM_INPUT`), `Microsoft.Data.Sqlite`, Win32 native file dialogs/audio, and `System.Text.Json`.

## Included Modules
- **Dashboard & Navigation**: Unified native OpenGL/ImGui desktop shell covering Home, Play, Training, Configuration Lab, Statistics, Leaderboards, and Settings.
- **3D Aim Training Engine**: 10 scenarios (`Gridshot`, `Microshot`, `Sixshot`, `Flicking`, `Tracking`, `Reactive Tracking`, `Target Switching`, `Precision`, `Speed Training`, `Custom Scenario`) with configurable target size, velocity, distance, spawn rate, duration, hit sparks, crosshair + hitmarker, and procedural Win32 PCM audio feedback.
- **Configuration Lab**: Read-only drag-and-drop & Windows file picker import, format detection, reversible Roblox Rivals pipeline (`Reverse + ASCII -1`), Explorer with search/category/confidence filters, Learning Mode explanations, Side-by-Side Diff Comparison, lossless native file exports, and SQLite profile management.
- **Offline SQLite Persistence**: Stores training sessions, personal records, leaderboards, configuration profiles, and user/crosshair settings in `%LOCALAPPDATA%\ORBAIM\orbaim.db`.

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
Note: Standard Windows GPU OpenGL drivers and OS runtime components remain external system dependencies.
