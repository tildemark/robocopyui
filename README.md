<p align="center">
  <img src="Assets/icon-master-transparent.png" alt="RoboCopyUI Icon" width="112" height="112" />
</p>

# RoboCopyUI

A fast, zero-dependency Windows Forms desktop GUI wrapper for Windows' built-in `robocopy` utility—built for **any transfer that takes hours**, from copying a friend's movie collection, PC game libraries, and photo archives to moving massive developer repositories across NVMe SSDs, SATA SSDs, and external USB HDDs.

- **Website:** [https://robocopyui.sanchez.ph](https://robocopyui.sanchez.ph)
- **Downloads:** [https://robocopyui.sanchez.ph/download.html](https://robocopyui.sanchez.ph/download.html) | [GitHub Releases](https://github.com/tildemark/robocopyui/releases/latest)
- **Privacy Policy:** [https://robocopyui.sanchez.ph/privacy.html](https://robocopyui.sanchez.ph/privacy.html) (100% offline, zero telemetry)
- **Terms of Service:** [https://robocopyui.sanchez.ph/terms.html](https://robocopyui.sanchez.ph/terms.html)

---

## Features

- **Automatic Drive Detection & 3 Storage Presets**
  - Automatically detects whether your destination is an **NVMe SSD**, **SATA SSD**, **HDD**, **USB Drive**, or **Network Share** using native Windows `DeviceIoControl` (no Administrator privileges required).
  - **HDD / USB:** Omits `/MT` to write sequentially and prevent drive-head thrashing on mechanical disks.
  - **SATA SSD:** Auto-presets `/MT:8` (customizable `1–128`) tuned for SATA/AHCI queues.
  - **NVMe SSD:** Auto-presets `/MT:32` (customizable `1–128`) for maximum parallel flash throughput.
- **Safe Resume by Default**
  - Always copies subdirectories including empty ones (`/E`) and relies on Robocopy's native skip logic—identical files are skipped and incomplete or modified files are overwritten cleanly if you resume an interrupted transfer.
- **Real-Time Progress Bar, Speed & ETA**
  - **True Progress Mode (Default):** Runs a silent pre-scan (`/L /BYTES`) to calculate total files and bytes, then streams live `%`, file/byte counts, transfer speed, ETA, and the current file.
  - **Max Speed / No Pre-Scan Mode:** Skips pre-scan overhead, runs with an indeterminate progress bar, elapsed timer, and live **Current Folder** display.
- **Copy & Delete (`/MOVE`) & Fast Delete Only (`/MIR`)**
  - **Copy & Delete Source (`/MOVE`):** Permanently deletes copied files from Source after copying (bypasses Recycle Bin).
  - **Fast Delete Only (`/MIR`):** Pure delete mode (no copy/move) that mirrors a temporary empty folder to blast through huge folders like `node_modules` in seconds, bypassing the Recycle Bin.
  - Protected by explicit permanent-deletion confirmation dialogs (defaulting to **No**), never persisted across restarts, and blocks drive roots (`C:\`) and critical Windows system/user-profile folders.
- **Developer Folder Exclusions (`/XD`)**
  - One-click toggles for `node_modules` (checked by default), `.git`, `dist`, `build`, `bin`, `obj`, and `.next`, plus a comma-separated **Custom Exclusions** field.
- **Pre-Flight Path Validation & Drag-and-Drop**
  - Drag and drop folders directly onto the Source and Destination boxes.
  - Blocks missing source folders, empty destinations, identical paths, and recursive destination-inside-source paths before execution.
- **Live Command Preview & Clipboard Copy**
  - Displays the exact copy-pasteable `robocopy` command in real time as you adjust options, with a one-click **Copy Command** button.
- **Accurate Robocopy Exit Code Handling**
  - Color-coded status banner translating Robocopy's bitwise exit codes: **Green (`0–7`)** = Success, **Red (`8+`)** = Error, **Orange** = Cancelled.
- **Settings Persistence & About Dialog**
  - Automatically saves your last-used paths and safe options to `%AppData%\RoboCopyUI\settings.json`.
  - Built-in **About** dialog (`F1`) with version, runtime/OS diagnostics, developer credits, and official links.

---

## Prerequisites

- **OS:** Windows 10 (1809+) or Windows 11, 64-bit (uses Windows' built-in `robocopy.exe`)
- **SDK (for building from source):** [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

Verify your .NET SDK installation in PowerShell:

```powershell
dotnet --version
```

---

## Getting Started (Build from Source)

### 1. Clone the repository

```powershell
git clone https://github.com/tildemark/robocopyui.git
cd robocopyui
```

### 2. Build and run

```powershell
dotnet build
dotnet run
```

---

## Publishing Releases (Standalone `.exe` + Microsoft Store `.msix`)

Use the included release script to build **both** the self-contained single-file `win-x64` executable (with SHA-256 hash) and the Microsoft Store `.msix` package:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

Generated artifacts:
- `publish\win-x64\RoboCopyUI.exe` — Standalone portable executable (no `.NET` runtime required)
- `publish\msix\RoboCopyUI_<version>_x64.msix` — Microsoft Store MSIX package

---

## Understanding Robocopy Exit Codes

Unlike most CLI tools, Robocopy uses bitwise exit codes where `0–7` mean **success**:

| Exit Code | Status | Meaning |
| :--- | :--- | :--- |
| `0` | Success (Green) | No files copied; source and destination are already in sync. |
| `1` | Success (Green) | One or more files were copied successfully. |
| `2` | Success (Green) | Extra files or directories detected in destination (normal for `/MIR` deletes). |
| `4` | Success (Green) | Mismatched files or directories detected. |
| `3, 5, 6, 7` | Success (Green) | Combinations of flags `1`, `2`, and `4`. |
| `8+` | Error (Red) | Some files failed to copy (retry limit exceeded) or a serious error (`16`) occurred. |

---

## Project Structure

```text
robocopyui/
├── RoboCopyUI.csproj            # .NET 8 WinForms project (zero third-party dependencies)
├── Program.cs                   # STA WinForms entry point
├── MainForm.cs                  # Programmatic High-DPI WinForms UI
├── AboutForm.cs                 # About dialog (version, credits, diagnostics, links)
├── Models/
│   ├── AppMetadata.cs           # Version, developer info, embedded icon helpers, URLs
│   ├── CopyOptions.cs           # Configuration model & DriveTypeMode enum (HDD/SATA/NVMe)
│   └── RobocopyResult.cs        # Exit code decoder, pre-scan & progress snapshots
├── Services/
│   ├── DriveDetectorService.cs  # Native Win32 DeviceIoControl drive type auto-detector
│   ├── RobocopyService.cs       # Validation, command builder, async runner & parser
│   └── SettingsService.cs       # JSON settings persistence (%AppData%\RoboCopyUI\settings.json)
├── Assets/                      # App icon (.ico), 300x300 Store logo, Poster & Box Art
├── Package/                     # MSIX AppxManifest.xml and Store tile assets
├── scripts/
│   └── build-release.ps1        # Builds standalone win-x64 .exe + Microsoft Store .msix
└── web/                         # Static landing, download, privacy & terms site (robocopyui.sanchez.ph)
```

---

## Author

Developed by **[Alfredo Sanchez Jr](https://sanchez.ph)** (`@tildemark`).
