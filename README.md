# RoboCopyUI

A fast, zero-dependency Windows Forms desktop GUI wrapper for Windows' built-in `robocopy` utility—built specifically for developers copying large directory trees (such as repositories with `node_modules` and build artifacts) across mixed storage types (NVMe SSD ↔ mechanical HDD / USB drives) with safe resume support.

---

## Features

- **Storage-Aware Performance**
  - **HDD / USB Drive (Single-Threaded):** Omits `/MT` to write sequentially and prevent drive-head thrashing on mechanical disks.
  - **SSD / NVMe (Multi-Threaded):** Enables `/MT:N` (1–128 threads, default `16`) for maximum parallel throughput.
- **Safe Resume by Default**
  - Always copies subdirectories including empty ones (`/E`) and relies on Robocopy's native skip logic—identical files are skipped and incomplete or modified files are overwritten cleanly if you resume an interrupted transfer.
- **Real-Time Progress Bar, Speed & ETA**
  - **True Progress Mode (Default):** Runs a silent pre-scan (`/L /BYTES`) to calculate total files and bytes, then streams live `%`, file/byte counts, transfer speed, ETA, and the current file.
  - **Max Speed / No Pre-Scan Mode:** Skips the pre-scan overhead, runs with an indeterminate progress bar, elapsed timer, and live **Current Folder** display.
- **Developer Folder Exclusions (`/XD`)**
  - One-click toggles for `node_modules` (checked by default), `.git`, `dist`, `build`, `bin`, `obj`, and `.next`, plus a comma-separated **Custom Exclusions** field.
- **Pre-Flight Path Validation & Drag-and-Drop**
  - Drag and drop folders directly onto the Source and Destination boxes.
  - Blocks missing source folders, empty destinations, identical paths, and recursive destination-inside-source paths before execution.
- **Live Command Preview & Clipboard Copy**
  - Displays the exact `robocopy` command in real time as you adjust options, with a one-click **Copy Command** button.
- **Accurate Robocopy Exit Code Handling**
  - Color-coded status banner translating Robocopy's bitwise exit codes: **Green (`0–7`)** = Success, **Red (`8+`)** = Error, **Orange** = Cancelled.
- **Settings Persistence**
  - Automatically saves your last-used paths and options to `%AppData%\RoboCopyUI\settings.json`.

---

## Prerequisites

- **OS:** Windows 10 or Windows 11 (uses the built-in Windows `robocopy` utility)
- **SDK:** [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (or newer; change `<TargetFramework>` in `RoboCopyUI.csproj` to `net10.0-windows` if targeting .NET 10)

Verify your .NET SDK installation in PowerShell:

```powershell
dotnet --version
```

---

## Getting Started

### 1. Clone the repository

```powershell
git clone <your-repo-url>
cd robocopyui
```

### 2. Build the project

```powershell
dotnet build
```

### 3. Run the app

```powershell
dotnet run
```

---

## How to Use

1. **Select Folders:** Click **Browse...** or drag and drop folders directly into **Source Folder** and **Destination Folder**.
2. **Choose Destination Drive Type:**
   - Select **HDD / USB Drive** when writing to a spinning hard drive or external USB drive (keeps `/MT` disabled to prevent thrashing).
   - Select **SSD / NVMe** when writing to flash storage, and adjust **Threads (`/MT`)** as needed (default `16`).
3. **Configure Safety & Progress Options:**
   - **Show Overall Progress Bar & ETA:** Leave checked for accurate `%`, speed, and ETA; uncheck for maximum throughput with zero pre-scan delay.
   - **Quiet Logging:** Keeps log overhead minimal on transfers with hundreds of thousands of small files.
   - **Dry Run / Preview Mode (`/L`):** Simulates the transfer without copying or modifying any files.
   - **Retries (`/R`) & Wait Sec (`/W`):** Default `2` retries and `2` seconds wait so locked files don't stall the job.
4. **Select Exclusions:** Toggle common build/dependency folders (`node_modules`, `.git`, `dist`, `build`, `bin`, `obj`, `.next`) or add comma-separated custom folder names (e.g., `vendor, .venv, target`).
5. **Review & Start:** Verify the generated command in **Live Command Preview** (or click **Copy Command**), then click **Start Copy** (or **Start Dry Run**).
6. **Cancel / Resume Safely:** Click **Cancel** at any time to terminate the `robocopy` process tree cleanly. Re-running with the same paths automatically skips files already copied.

---

## Publishing a Standalone Windows `.exe`

To distribute **RoboCopyUI** as a single self-contained executable (no .NET runtime installation required on the target PC):

```powershell
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o .\publish\win-x64
```

The standalone binary will be created at:

```text
.\publish\win-x64\RoboCopyUI.exe
```

---

## Understanding Robocopy Exit Codes

Unlike most CLI tools, Robocopy uses bitwise exit codes where `0–7` mean **success**:

| Exit Code | Status | Meaning |
| :--- | :--- | :--- |
| `0` | Success (Green) | No files copied; source and destination are already in sync. |
| `1` | Success (Green) | One or more files were copied successfully. |
| `2` | Success (Green) | Extra files or directories detected in destination. |
| `4` | Success (Green) | Mismatched files or directories detected. |
| `3, 5, 6, 7` | Success (Green) | Combinations of flags `1`, `2`, and `4`. |
| `8+` | Error (Red) | Some files failed to copy (retry limit exceeded) or a serious error (`16`) occurred. |

---

## Project Structure

```text
robocopyui/
├── RoboCopyUI.csproj          # .NET WinForms project (zero third-party dependencies)
├── Program.cs                 # STA WinForms entry point
├── MainForm.cs                # Programmatic High-DPI WinForms UI
├── Models/
│   ├── CopyOptions.cs         # Configuration model & DriveTypeMode enum
│   └── RobocopyResult.cs      # Exit code decoder, pre-scan & progress snapshots
└── Services/
    ├── RobocopyService.cs     # Validation, command builder, async runner & parser
    └── SettingsService.cs     # JSON settings persistence (%AppData%\RoboCopyUI\settings.json)
```
