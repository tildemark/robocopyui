# Role & Objective
Act as a Senior C# / .NET Windows Desktop Engineer. Build a complete, production-ready, zero-dependency C# WinForms desktop application named **RoboCopyUI** that acts as a fast, safe GUI wrapper for Windows' built-in `robocopy` utility. 

The app is specifically designed for developers copying massive directories (such as source code repositories containing `node_modules`) across mixed storage types (e.g., NVMe SSD to mechanical HDD), with safe resume support for interrupted transfers.

Write all files completely with no placeholders, no TODOs, and no omitted code. Build the WinForms layout programmatically in code (no `.Designer.cs` reliance) so the project compiles and runs immediately via `dotnet build` and `dotnet run`.

---

# Tech Stack & Project Structure
- **Framework:** .NET 10 LTS (`net10.0-windows`), C# with nullable reference types enabled (`<Nullable>enable</Nullable>`), implicit usings enabled.
- **UI:** Windows Forms (`<UseWindowsForms>true</UseWindowsForms>`), High-DPI aware (`ApplicationHighDpiMode` set to `PerMonitorV2`).
- **Dependencies:** Standard .NET BCL only (no third-party NuGet packages).
- **Architecture:** Clean separation of concerns:
  - `RoboCopyUI.csproj`
  - `Program.cs`
  - `Models/CopyOptions.cs` (configuration model + `DriveTypeMode` enum)
  - `Models/RobocopyResult.cs` (exit code, human-readable status, success/error classification)
  - `Services/RobocopyService.cs` (command building, async process execution, streaming output, cancellation)
  - `Services/SettingsService.cs` (JSON persistence of last-used settings in `%AppData%\RoboCopyUI\settings.json`)
  - `MainForm.cs` (responsive UI, validation, event wiring)

---

# Functional Requirements

## 1. Path Selection & Validation
- **Source Folder** and **Destination Folder** text boxes, each with a native `FolderBrowserDialog` "Browse..." button.
- Support drag-and-drop of folders directly onto the Source and Destination text boxes.
- **Strict Pre-Flight Validation:**
  - Source must exist on disk.
  - Destination cannot be empty.
  - Source and Destination cannot be the same path.
  - Destination cannot be a subdirectory of Source (prevent infinite recursion).

## 2. Storage-Aware Performance Options
- **Destination Drive Type Dropdown:**
  - `HDD / USB Drive (Single-Threaded - Prevents Thrashing)` -> **Do NOT** pass `/MT`. Forces sequential 1-file-at-a-time writes so mechanical drive arms do not thrash.
  - `SSD / NVMe (Multi-Threaded - Max Speed)` -> Passes `/MT:N` (default `16`).
- **Thread Count (`NumericUpDown`):** Range `1` to `128`, default `16`. Automatically disabled when `HDD / USB Drive` is selected.
- **Quiet Logging Checkbox (Checked by default):** Passes `/NFL /NDL /NP` (No File List, No Directory List, No Progress %) to prevent console I/O from bottlenecking transfers of hundreds of thousands of small files.

## 3. Resume, Safety & Retry Options
- **Default Copy Behavior:** Always pass `/E` (copy subdirectories, including empty ones). Rely on Robocopy's default behavior to automatically skip identical existing files and safely overwrite incomplete/changed files so interrupted transfers resume cleanly.
- **Dry Run / Preview Mode Checkbox (Unchecked by default):** Passes `/L` (lists what would happen without copying or modifying any files).
- **Retries (`/R:N`)** and **Wait Seconds (`/W:N`):** `NumericUpDown` controls defaulting to `2` retries and `2` seconds wait so locked files do not hang the transfer.

## 4. Developer Folder Exclusions (`/XD`)
- Quick-toggle checkboxes for common heavy dev folders:
  - `node_modules` (Checked by default)
  - `.git`
  - `dist`
  - `build`
  - `bin`
  - `obj`
  - `.next`
- **Custom Exclusions TextBox:** Accepts comma-separated folder names (e.g., `vendor, .venv, target`). Trim whitespace and ignore empty entries.
- Only append `/XD` if at least one exclusion is selected or entered.

## 5. Live Command Preview
- A read-only monospace text box that dynamically updates in real time whenever any option changes, showing the exact `robocopy` command that will be executed.
- Include a "Copy Command" button that copies the preview string to the clipboard.

---

# Critical Technical & Production Rules

1. **Safe Argument Passing:** Use `ProcessStartInfo.ArgumentList` (not a raw concatenated `Arguments` string) so Windows path quoting and trailing backslashes (e.g., `C:\`) are escaped safely by .NET.
2. **Silent Background Execution:** Configure `ProcessStartInfo` with:
   - `FileName = "robocopy"`
   - `UseShellExecute = false`
   - `CreateNoWindow = true`
   - `RedirectStandardOutput = true`
   - `RedirectStandardError = true`
3. **Non-Blocking Async Execution & Live Streaming:**
   - Run `robocopy` asynchronously using `async`/`await` so the UI never freezes.
   - Stream `OutputDataReceived` and `ErrorDataReceived` safely to a read-only, scrollable monospace log `TextBox` using `BeginInvoke`, auto-scrolling to the bottom.
4. **Clean Cancellation & Exit Handling:**
   - Provide a **Cancel** button enabled only while running. Clicking it terminates the process via `process.Kill(entireProcessTree: true)`.
   - If the user attempts to close the form while a copy is active, prompt for confirmation; if confirmed, kill the `robocopy` process tree before exiting.
5. **Robocopy Exit Code Mapping (CRITICAL):**
   - Unlike standard CLI tools, Robocopy exit codes `0` through `7` indicate **SUCCESS** (bitwise flags: `0` = no changes, `1` = files copied, `2` = extra files/dirs detected, `4` = mismatched files/dirs, etc.).
   - Exit codes `8` and above indicate **ERROR/FAILURE**.
   - Display a clear, color-coded status banner (Green for 0–7, Red for 8+, Orange for Cancelled) with a human-readable summary of the exit code.
6. **UI Polish & State Management:**
   - Use `TableLayoutPanel` and `FlowLayoutPanel` with proper `Dock`/`Anchor` settings so the window resizes cleanly (minimum size `760x640`).
   - Disable all configuration inputs and the "Start Copy" button while a job is running; display an indeterminate `ProgressBar` and a live elapsed timer (`HH:MM:SS`).
   - Auto-save user settings on successful start or form close, and reload them on startup (fail gracefully if the settings file is missing or corrupted).

---
## 6. Real-Time Progress Bar, Speed & ETA
Add a **"Show Overall Progress Bar & ETA (Pre-scans total size)"** checkbox (Checked by default):

- **When Checked (True Progress Mode):**
  1. **Phase 1 (Pre-Scan):** Update status to `"Scanning files..."` with a `Marquee` progress bar. Run a silent dry run (`robocopy <src> <dest> /E /L /NFL /NDL /NP /NJH /BYTES` + active `/XD` exclusions) and parse the `Files :` and `Bytes :` totals from the summary table.
  2. **Phase 2 (Copy & Track):** Switch the `ProgressBar` to `Continuous` (0–100%). Run the real `robocopy` command with `/BYTES /NP /NDL` (omitting `/NFL` so each copied/skipped file outputs a line).
  3. As each line streams from `OutputDataReceived`, parse the file size in bytes and filename. Increment `completedFiles` and `completedBytes`, and throttle UI updates (every ~150ms via a `System.Windows.Forms.Timer` or timestamp check so WinForms never lags) to update:
     - `ProgressBar.Value` (0–100%)
     - **Status label:** e.g., `64% — 1,420 / 2,210 files (1.2 GB / 1.9 GB)`
     - **Speed & ETA label:** e.g., `48.5 MB/s — Est. 00:00:14 remaining`
     - **Current File label:** Truncated path of the file currently being processed.

- **When Unchecked (Max Speed / No Pre-Scan Mode):**
  - Skip Phase 1. Run `robocopy` with `/NFL /NP` (keep directory names visible by omitting `/NDL`).
  - Show a `Marquee` progress bar, live elapsed timer (`HH:MM:SS`), and update the **Current Folder** label whenever a new directory line arrives so the user can see live progress without pre-scan overhead.

# Deliverables
1. Output the complete code for every file in the project structure listed above.
2. Provide the exact `dotnet` CLI commands to:
   - Build and run the app locally.
   - Publish it as a single-file, self-contained Windows `.exe` (`win-x64`).
