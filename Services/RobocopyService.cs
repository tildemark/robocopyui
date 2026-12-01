using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using RoboCopyUI.Models;

namespace RoboCopyUI.Services;

public sealed record ValidationResult(bool IsValid, string? ErrorMessage = null)
{
    public static ValidationResult Valid() => new(true);
    public static ValidationResult Invalid(string message) => new(false, message);
}

/// <summary>
/// Builds safe robocopy argument lists, performs pre-flight validation, executes Phase 1 pre-scan
/// and Phase 2 transfers asynchronously, streams output, parses real-time progress, and supports clean cancellation.
/// </summary>
public sealed partial class RobocopyService
{
    // Matches summary lines in /BYTES mode:
    //    Files :         1         1         0         0         0         0
    //    Bytes :      8211      8211         0         0         0         0
    [GeneratedRegex(@"^\s*Files\s*:\s*(?<total>\d+)\s+(?<copied>\d+)\s+(?<skipped>\d+)\s+(?<mismatch>\d+)\s+(?<failed>\d+)\s+(?<extras>\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SummaryFilesRegex();

    [GeneratedRegex(@"^\s*Bytes\s*:\s*(?<total>\d+)\s+(?<copied>\d+)\s+(?<skipped>\d+)\s+(?<mismatch>\d+)\s+(?<failed>\d+)\s+(?<extras>\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SummaryBytesRegex();

    // Matches file lines in /BYTES /NP /NDL mode:
    //     New File  		    8211	d:\code\robocopyui\docs\agents.md
    [GeneratedRegex(@"^\s*(?<tag>[^0-9\t\r\n][^\t\r\n]*?)[\t ]+(?<bytes>\d+)\t(?<path>.+?)\s*$", RegexOptions.Compiled)]
    private static partial Regex FileLineRegex();

    // Matches directory lines in /NFL /NP mode:
    //       New Dir          1	d:\code\robocopyui\docs\
    //                        1	d:\code\robocopyui\docs\
    [GeneratedRegex(@"^\s*(?:(?<tag>[^0-9\t\r\n][^\t\r\n]*?)[\t ]+)?(?<count>-?\d+)\t(?<path>.+\\)\s*$", RegexOptions.Compiled)]
    private static partial Regex DirectoryLineRegex();

    private readonly object _processLock = new();
    private readonly object _stateLock = new();

    private Process? _activeProcess;
    private volatile bool _isRunning;
    private volatile bool _cancelRequested;

    private CopyPhase _phase = CopyPhase.Idle;
    private long _totalFiles;
    private long _totalBytes;
    private long _skippedFiles;
    private long _skippedBytes;
    private long _sessionCopiedFiles;
    private long _sessionCopiedBytes;
    private long _sessionTargetBytes;
    private string _currentItem = string.Empty;
    private readonly Stopwatch _overallStopwatch = new();
    private readonly Stopwatch _copyPhaseStopwatch = new();

    public bool IsRunning => _isRunning;

    /// <summary>
    /// Validates paths and numeric options before running robocopy.
    /// Prevents empty paths, missing sources, identical paths, and recursive destination-inside-source loops.
    /// </summary>
    public static ValidationResult ValidateOptions(CopyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        string rawSource = options.SourcePath?.Trim() ?? string.Empty;
        string rawDest = options.DestinationPath?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(rawSource))
        {
            return ValidationResult.Invalid(options.FastDeleteOnly
                ? "Please select a folder to delete."
                : "Please select a Source folder.");
        }

        string fullSource;
        try
        {
            fullSource = Path.GetFullPath(rawSource.Trim('"'));
        }
        catch (Exception ex)
        {
            return ValidationResult.Invalid($"Source folder path is invalid: {ex.Message}");
        }

        if (!Directory.Exists(fullSource))
        {
            return ValidationResult.Invalid($"Folder does not exist on disk:\n{fullSource}");
        }

        string comparableSource = NormalizeForComparison(fullSource);

        if (options.FastDeleteOnly)
        {
            if (IsProtectedSystemOrRootPath(fullSource, comparableSource))
            {
                return ValidationResult.Invalid(
                    "Fast Delete Only cannot be used on a drive root or critical Windows system/user-profile folder.");
            }

            if (options.ThreadCount < CopyOptions.MinThreads || options.ThreadCount > CopyOptions.MaxThreads)
            {
                return ValidationResult.Invalid(
                    $"Thread count must be between {CopyOptions.MinThreads} and {CopyOptions.MaxThreads}.");
            }

            if (options.Retries < 0 || options.WaitSeconds < 0)
            {
                return ValidationResult.Invalid("Retries and Wait seconds cannot be negative.");
            }

            return ValidationResult.Valid();
        }

        if (string.IsNullOrWhiteSpace(rawDest))
        {
            return ValidationResult.Invalid("Destination folder cannot be empty.");
        }

        string fullDest;
        try
        {
            fullDest = Path.GetFullPath(rawDest.Trim('"'));
        }
        catch (Exception ex)
        {
            return ValidationResult.Invalid($"Destination folder path is invalid: {ex.Message}");
        }

        string comparableDest = NormalizeForComparison(fullDest);

        if (string.Equals(comparableSource, comparableDest, StringComparison.OrdinalIgnoreCase))
        {
            return ValidationResult.Invalid("Source and Destination folders cannot be the same path.");
        }

        string sourcePrefix = comparableSource.EndsWith('\\')
            ? comparableSource
            : comparableSource + "\\";

        if (comparableDest.StartsWith(sourcePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return ValidationResult.Invalid(
                "Destination folder cannot be a subdirectory of the Source folder (this would cause infinite recursion).");
        }

        if (options.MoveAndDeleteSource)
        {
            string? sourceRoot = Path.GetPathRoot(fullSource);
            if (!string.IsNullOrEmpty(sourceRoot) &&
                string.Equals(comparableSource.TrimEnd('\\') + "\\", sourceRoot.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
            {
                return ValidationResult.Invalid(
                    "Fast Delete (/MOVE) cannot be used on an entire drive root. Please select a specific subfolder.");
            }
        }

        if (options.ThreadCount < CopyOptions.MinThreads || options.ThreadCount > CopyOptions.MaxThreads)
        {
            return ValidationResult.Invalid(
                $"Thread count must be between {CopyOptions.MinThreads} and {CopyOptions.MaxThreads}.");
        }

        if (options.Retries < 0)
        {
            return ValidationResult.Invalid("Retries cannot be negative.");
        }

        if (options.WaitSeconds < 0)
        {
            return ValidationResult.Invalid("Wait seconds cannot be negative.");
        }

        return ValidationResult.Valid();
    }

    /// <summary>
    /// Normalizes a folder path for safe passing to robocopy via ArgumentList.
    /// Keeps drive roots (e.g., C:\) with their trailing backslash and trims trailing slashes on non-root paths.
    /// </summary>
    public static string NormalizePathForRobocopy(string rawPath)
    {
        string trimmed = rawPath.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return string.Empty;
        }

        try
        {
            string? root = Path.GetPathRoot(trimmed);
            if (!string.IsNullOrEmpty(root))
            {
                string trimmedWithSlash = trimmed.EndsWith('\\') || trimmed.EndsWith('/')
                    ? trimmed.Replace('/', '\\')
                    : trimmed.Replace('/', '\\') + "\\";
                string normalizedRoot = root.EndsWith('\\') ? root : root + "\\";

                if (string.Equals(trimmedWithSlash, normalizedRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return normalizedRoot;
                }
            }
        }
        catch
        {
            // Keep best-effort trimmed value for live preview while the user is typing.
        }

        return trimmed.TrimEnd('\\', '/');
    }

    /// <summary>
    /// Builds the argument list for Phase 1 silent dry-run pre-scan.
    /// </summary>
    public static IReadOnlyList<string> BuildPreScanArguments(CopyOptions options)
    {
        var args = new List<string>
        {
            NormalizePathForRobocopy(options.SourcePath),
            NormalizePathForRobocopy(options.DestinationPath),
            "/E",
            "/L",
            "/NFL",
            "/NDL",
            "/NP",
            "/NJH",
            "/BYTES",
            "/R:0",
            "/W:0"
        };

        AppendExclusions(args, options);
        return args;
    }

    /// <summary>
    /// Builds the argument list for the primary robocopy execution.
    /// </summary>
    public static IReadOnlyList<string> BuildCopyArguments(CopyOptions options)
    {
        string source = NormalizePathForRobocopy(options.SourcePath);
        string dest = NormalizePathForRobocopy(options.DestinationPath);

        var args = new List<string>
        {
            source,
            dest,
            "/E"
        };

        if (options.MoveAndDeleteSource)
        {
            // /MOVE copies files & directories and permanently deletes them from Source after copying.
            args.Add("/MOVE");
        }

        if (options.DriveType is DriveTypeMode.SataSsd or DriveTypeMode.NvmeSsd)
        {
            int threads = Math.Clamp(options.ThreadCount, CopyOptions.MinThreads, CopyOptions.MaxThreads);
            args.Add($"/MT:{threads}");
        }

        if (options.DryRun)
        {
            args.Add("/L");
        }

        args.Add($"/R:{Math.Max(0, options.Retries)}");
        args.Add($"/W:{Math.Max(0, options.WaitSeconds)}");

        if (options.ShowOverallProgress)
        {
            // True Progress Mode: emit per-file byte sizes without directory headers or per-file % spam.
            args.Add("/BYTES");
            args.Add("/NP");
            args.Add("/NDL");
        }
        else if (options.QuietLogging)
        {
            // Max Speed / No Pre-Scan Mode: omit /NDL so Current Folder updates live while avoiding per-file I/O.
            args.Add("/NFL");
            args.Add("/NP");
        }

        AppendExclusions(args, options);
        return args;
    }

    /// <summary>
    /// Builds the argument list for Fast Delete Only mode (mirrors an empty temp folder onto target).
    /// </summary>
    public static IReadOnlyList<string> BuildFastDeleteArguments(CopyOptions options, string emptyTempDir)
    {
        string target = NormalizePathForRobocopy(options.SourcePath);

        var args = new List<string>
        {
            NormalizePathForRobocopy(emptyTempDir),
            target,
            "/MIR"
        };

        if (options.DriveType is DriveTypeMode.SataSsd or DriveTypeMode.NvmeSsd)
        {
            int threads = Math.Clamp(options.ThreadCount, CopyOptions.MinThreads, CopyOptions.MaxThreads);
            args.Add($"/MT:{threads}");
        }

        if (options.DryRun)
        {
            args.Add("/L");
        }

        args.Add($"/R:{Math.Max(0, options.Retries)}");
        args.Add($"/W:{Math.Max(0, options.WaitSeconds)}");

        if (options.QuietLogging)
        {
            args.Add("/NFL");
            args.Add("/NDL");
            args.Add("/NP");
        }
        else
        {
            args.Add("/NP");
        }

        return args;
    }

    /// <summary>
    /// Renders an accurate copy-pasteable command line preview of the robocopy invocation.
    /// </summary>
    public static string BuildCommandPreview(CopyOptions options)
    {
        if (options.FastDeleteOnly)
        {
            const string tempPlaceholder = "%TEMP%\\RoboCopyUI_Empty";
            IReadOnlyList<string> delArgs = BuildFastDeleteArguments(options, tempPlaceholder);
            string robocopyCmd = FormatRobocopyCommand(delArgs, "<empty_dir>", "<folder_to_delete>");
            string targetPreview = string.IsNullOrEmpty(delArgs[1])
                ? "<folder_to_delete>"
                : FormatArgumentForPreview(delArgs[1]);

            return options.DryRun
                ? $"mkdir \"{tempPlaceholder}\" & {robocopyCmd} & rmdir \"{tempPlaceholder}\""
                : $"mkdir \"{tempPlaceholder}\" & {robocopyCmd} & rmdir {targetPreview} & rmdir \"{tempPlaceholder}\"";
        }

        IReadOnlyList<string> args = BuildCopyArguments(options);
        return FormatRobocopyCommand(args, "<source>", "<destination>");
    }

    private static string FormatRobocopyCommand(IReadOnlyList<string> args, string emptyFirstPlaceholder, string emptySecondPlaceholder)
    {
        var sb = new StringBuilder("robocopy");

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            if (i == 0 && string.IsNullOrEmpty(arg))
            {
                arg = emptyFirstPlaceholder;
            }
            else if (i == 1 && string.IsNullOrEmpty(arg))
            {
                arg = emptySecondPlaceholder;
            }

            sb.Append(' ');
            sb.Append(FormatArgumentForPreview(arg));
        }

        return sb.ToString();
    }

    /// <summary>
    /// Returns a thread-safe snapshot of current progress for throttled UI rendering.
    /// </summary>
    public CopyProgressSnapshot GetProgressSnapshot()
    {
        lock (_stateLock)
        {
            long completedFiles = _skippedFiles + _sessionCopiedFiles;
            long completedBytes = _skippedBytes + _sessionCopiedBytes;

            if (_totalFiles > 0 && completedFiles > _totalFiles)
            {
                completedFiles = _totalFiles;
            }

            if (_totalBytes > 0 && completedBytes > _totalBytes)
            {
                completedBytes = _totalBytes;
            }

            double bytesPerSecond = 0;
            TimeSpan? eta = null;

            double copySeconds = _copyPhaseStopwatch.Elapsed.TotalSeconds;
            if (_phase == CopyPhase.CopyingWithProgress && copySeconds >= 0.25 && _sessionCopiedBytes > 0)
            {
                bytesPerSecond = _sessionCopiedBytes / copySeconds;
                long remainingBytes = Math.Max(0, _sessionTargetBytes - _sessionCopiedBytes);

                if (bytesPerSecond > 1.0 && remainingBytes > 0)
                {
                    double remainingSeconds = remainingBytes / bytesPerSecond;
                    if (remainingSeconds < TimeSpan.MaxValue.TotalSeconds - 1)
                    {
                        eta = TimeSpan.FromSeconds(remainingSeconds);
                    }
                }
                else if (remainingBytes == 0)
                {
                    eta = TimeSpan.Zero;
                }
            }

            return new CopyProgressSnapshot(
                Phase: _phase,
                CompletedFiles: completedFiles,
                TotalFiles: _totalFiles,
                CompletedBytes: completedBytes,
                TotalBytes: _totalBytes,
                SessionCopiedBytes: _sessionCopiedBytes,
                SessionTargetBytes: _sessionTargetBytes,
                BytesPerSecond: bytesPerSecond,
                EstimatedRemaining: eta,
                Elapsed: _overallStopwatch.Elapsed,
                CurrentItem: _currentItem);
        }
    }

    /// <summary>
    /// Executes the robocopy job asynchronously (including Phase 1 pre-scan if enabled).
    /// </summary>
    public async Task<RobocopyResult> RunAsync(
        CopyOptions options,
        Action<string, bool> onLogLine,
        Action<CopyPhase>? onPhaseChanged = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(onLogLine);

        if (_isRunning)
        {
            throw new InvalidOperationException("A robocopy job is already in progress.");
        }

        CopyOptions snapshot = options.Clone();
        snapshot.Normalize();

        _isRunning = true;
        _cancelRequested = false;

        ResetProgressState();
        _overallStopwatch.Restart();

        try
        {
            if (snapshot.FastDeleteOnly)
            {
                return await RunFastDeleteAsync(snapshot, onLogLine, onPhaseChanged).ConfigureAwait(false);
            }

            if (snapshot.ShowOverallProgress)
            {
                SetPhase(CopyPhase.PreScanning, onPhaseChanged);
                onLogLine("[RoboCopyUI] Phase 1/2: Pre-scanning source and destination totals...", false);

                PreScanResult preScan = await RunPreScanAsync(snapshot, onLogLine).ConfigureAwait(false);

                if (_cancelRequested)
                {
                    return RobocopyResult.Cancelled(_overallStopwatch.Elapsed);
                }

                if (!preScan.Succeeded)
                {
                    onLogLine($"[RoboCopyUI] Pre-scan failed with exit code {preScan.ExitCode}.", true);
                    return RobocopyResult.FromExitCode(preScan.ExitCode, _overallStopwatch.Elapsed, snapshot.DryRun);
                }

                lock (_stateLock)
                {
                    _totalFiles = preScan.TotalFiles;
                    _totalBytes = preScan.TotalBytes;
                    _skippedFiles = preScan.SkippedFiles;
                    _skippedBytes = preScan.SkippedBytes;
                    _sessionTargetBytes = preScan.ToCopyBytes;
                    _sessionCopiedFiles = 0;
                    _sessionCopiedBytes = 0;
                }

                onLogLine(
                    $"[RoboCopyUI] Pre-scan complete: {preScan.TotalFiles:N0} total files ({FormatBytes(preScan.TotalBytes)}) | " +
                    $"{preScan.ToCopyFiles:N0} to copy ({FormatBytes(preScan.ToCopyBytes)}) | " +
                    $"{preScan.SkippedFiles:N0} already up to date ({FormatBytes(preScan.SkippedBytes)}).",
                    false);

                if (snapshot.DryRun)
                {
                    onLogLine("[RoboCopyUI] Phase 2/2: Running Dry Run preview...", false);
                }
                else
                {
                    onLogLine("[RoboCopyUI] Phase 2/2: Copying files...", false);
                }

                SetPhase(CopyPhase.CopyingWithProgress, onPhaseChanged);
            }
            else
            {
                onLogLine(
                    snapshot.DryRun
                        ? "[RoboCopyUI] Starting Dry Run (Max Speed / No Pre-Scan mode)..."
                        : "[RoboCopyUI] Starting copy (Max Speed / No Pre-Scan mode)...",
                    false);
                SetPhase(CopyPhase.CopyingIndeterminate, onPhaseChanged);
            }

            _copyPhaseStopwatch.Restart();
            IReadOnlyList<string> copyArgs = BuildCopyArguments(snapshot);
            onLogLine($"[RoboCopyUI] > {BuildCommandPreview(snapshot)}", false);

            int exitCode = await RunProcessAsync(
                copyArgs,
                onStdout: line => HandleCopyOutputLine(line, snapshot, onLogLine),
                onStderr: line => onLogLine(line, true)).ConfigureAwait(false);

            _copyPhaseStopwatch.Stop();
            _overallStopwatch.Stop();

            if (_cancelRequested)
            {
                CopyProgressSnapshot finalSnap = GetProgressSnapshot();
                return RobocopyResult.Cancelled(
                    _overallStopwatch.Elapsed,
                    finalSnap.CompletedFiles,
                    finalSnap.CompletedBytes);
            }

            // On clean completion in progress mode, snap completed totals to 100% if no files failed.
            if (snapshot.ShowOverallProgress && exitCode >= 0 && exitCode <= 7)
            {
                lock (_stateLock)
                {
                    if (_totalFiles > 0)
                    {
                        _sessionCopiedFiles = Math.Max(_sessionCopiedFiles, _totalFiles - _skippedFiles);
                    }

                    if (_totalBytes > 0)
                    {
                        _sessionCopiedBytes = Math.Max(_sessionCopiedBytes, _totalBytes - _skippedBytes);
                    }
                }
            }

            CopyProgressSnapshot endSnap = GetProgressSnapshot();
            return RobocopyResult.FromExitCode(
                exitCode,
                _overallStopwatch.Elapsed,
                snapshot.DryRun,
                endSnap.CompletedFiles,
                endSnap.CompletedBytes);
        }
        catch (Exception ex) when (!_cancelRequested)
        {
            _copyPhaseStopwatch.Stop();
            _overallStopwatch.Stop();
            onLogLine($"[RoboCopyUI] Error: {ex.Message}", true);
            return RobocopyResult.FailedToStart(ex.Message, _overallStopwatch.Elapsed);
        }
        finally
        {
            _isRunning = false;
            SetPhase(CopyPhase.Idle, onPhaseChanged);
        }
    }

    /// <summary>
    /// Immediately terminates the active robocopy process tree if one is running.
    /// Safe to call from any thread (including the UI thread on Cancel or FormClosing).
    /// </summary>
    public void Cancel()
    {
        _cancelRequested = true;

        Process? proc;
        lock (_processLock)
        {
            proc = _activeProcess;
        }

        if (proc is null)
        {
            return;
        }

        try
        {
            if (!proc.HasExited)
            {
                proc.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Process may have already exited between check and Kill.
        }
    }

    private async Task<RobocopyResult> RunFastDeleteAsync(
        CopyOptions snapshot,
        Action<string, bool> onLogLine,
        Action<CopyPhase>? onPhaseChanged)
    {
        string emptyDir = Path.Combine(Path.GetTempPath(), "RoboCopyUI_Empty_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(emptyDir);

        try
        {
            SetPhase(CopyPhase.CopyingIndeterminate, onPhaseChanged);
            string targetDir = NormalizePathForRobocopy(snapshot.SourcePath);

            onLogLine(
                snapshot.DryRun
                    ? $"[RoboCopyUI] Starting Fast Delete Dry Run on: {targetDir}"
                    : $"[RoboCopyUI] Starting Fast Delete (/MIR) on: {targetDir}",
                false);

            IReadOnlyList<string> deleteArgs = BuildFastDeleteArguments(snapshot, emptyDir);
            onLogLine($"[RoboCopyUI] > {FormatRobocopyCommand(deleteArgs, emptyDir, targetDir)}", false);

            _copyPhaseStopwatch.Restart();
            int exitCode = await RunProcessAsync(
                deleteArgs,
                onStdout: line => onLogLine(line, false),
                onStderr: line => onLogLine(line, true)).ConfigureAwait(false);

            _copyPhaseStopwatch.Stop();
            _overallStopwatch.Stop();

            if (_cancelRequested)
            {
                return RobocopyResult.Cancelled(_overallStopwatch.Elapsed);
            }

            // Remove the now-empty root target directory itself after /MIR succeeds (unless Dry Run).
            if (!snapshot.DryRun && exitCode >= 0 && exitCode <= 7 && Directory.Exists(targetDir))
            {
                try
                {
                    Directory.Delete(targetDir, recursive: false);
                    onLogLine($"[RoboCopyUI] Removed empty folder: {targetDir}", false);
                }
                catch (Exception ex)
                {
                    onLogLine($"[RoboCopyUI] Note: Contents purged, but could not remove root folder ({ex.Message}).", true);
                }
            }

            return RobocopyResult.FromExitCode(exitCode, _overallStopwatch.Elapsed, snapshot.DryRun);
        }
        finally
        {
            try
            {
                if (Directory.Exists(emptyDir))
                {
                    Directory.Delete(emptyDir, recursive: true);
                }
            }
            catch
            {
                // Ignore temp cleanup errors.
            }
        }
    }

    private static bool IsProtectedSystemOrRootPath(string fullPath, string comparablePath)
    {
        string? root = Path.GetPathRoot(fullPath);
        if (!string.IsNullOrEmpty(root) &&
            string.Equals(comparablePath.TrimEnd('\\') + "\\", root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string[] protectedFolders =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.System)
        ];

        foreach (string folder in protectedFolders)
        {
            if (string.IsNullOrWhiteSpace(folder)) continue;
            string normProtected = NormalizeForComparison(folder);
            if (string.Equals(comparablePath, normProtected, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private async Task<PreScanResult> RunPreScanAsync(CopyOptions options, Action<string, bool> onLogLine)
    {
        long totalFiles = 0;
        long toCopyFiles = 0;
        long skippedFiles = 0;
        long totalBytes = 0;
        long toCopyBytes = 0;
        long skippedBytes = 0;

        IReadOnlyList<string> args = BuildPreScanArguments(options);

        int exitCode = await RunProcessAsync(
            args,
            onStdout: line =>
            {
                Match filesMatch = SummaryFilesRegex().Match(line);
                if (filesMatch.Success)
                {
                    long.TryParse(filesMatch.Groups["total"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out totalFiles);
                    long.TryParse(filesMatch.Groups["copied"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out toCopyFiles);
                    long.TryParse(filesMatch.Groups["skipped"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out skippedFiles);
                    return;
                }

                Match bytesMatch = SummaryBytesRegex().Match(line);
                if (bytesMatch.Success)
                {
                    long.TryParse(bytesMatch.Groups["total"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out totalBytes);
                    long.TryParse(bytesMatch.Groups["copied"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out toCopyBytes);
                    long.TryParse(bytesMatch.Groups["skipped"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out skippedBytes);
                }
            },
            onStderr: line => onLogLine($"[Pre-Scan] {line}", true)).ConfigureAwait(false);

        return new PreScanResult
        {
            TotalFiles = totalFiles,
            ToCopyFiles = toCopyFiles,
            SkippedFiles = skippedFiles,
            TotalBytes = totalBytes,
            ToCopyBytes = toCopyBytes,
            SkippedBytes = skippedBytes,
            ExitCode = exitCode,
            Succeeded = exitCode >= 0 && exitCode <= 7
        };
    }

    private async Task<int> RunProcessAsync(
        IReadOnlyList<string> arguments,
        Action<string> onStdout,
        Action<string> onStderr)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "robocopy",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        foreach (string arg in arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }

        using var process = new Process
        {
            StartInfo = startInfo,
            EnableRaisingEvents = true
        };

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                onStdout(e.Data);
            }
        };

        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                onStderr(e.Data);
            }
        };

        lock (_processLock)
        {
            if (_cancelRequested)
            {
                return -1;
            }

            if (!process.Start())
            {
                throw new InvalidOperationException("Failed to start the Windows robocopy process.");
            }

            _activeProcess = process;
        }

        try
        {
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            await process.WaitForExitAsync().ConfigureAwait(false);

            // Parameterless WaitForExit ensures asynchronous stdout/stderr event buffers finish flushing.
            await Task.Run(() =>
            {
                try
                {
                    process.WaitForExit();
                }
                catch
                {
                    // Ignore if process handle was closed during cancellation.
                }
            }).ConfigureAwait(false);

            return process.ExitCode;
        }
        finally
        {
            lock (_processLock)
            {
                if (ReferenceEquals(_activeProcess, process))
                {
                    _activeProcess = null;
                }
            }
        }
    }

    private void HandleCopyOutputLine(string line, CopyOptions options, Action<string, bool> onLogLine)
    {
        if (options.ShowOverallProgress)
        {
            if (TryParseFileLine(line, out string tag, out long fileBytes, out string filePath))
            {
                if (!tag.StartsWith("*EXTRA", StringComparison.OrdinalIgnoreCase))
                {
                    lock (_stateLock)
                    {
                        _sessionCopiedFiles++;
                        _sessionCopiedBytes += fileBytes;
                        _currentItem = filePath;
                    }
                }

                // If Quiet Logging is checked, avoid flooding the log TextBox with every single file line
                // while still keeping headers, errors, and final summary visible.
                if (!options.QuietLogging)
                {
                    onLogLine(line, false);
                }

                return;
            }

            onLogLine(line, false);
        }
        else
        {
            if (TryParseDirectoryLine(line, out string dirPath))
            {
                lock (_stateLock)
                {
                    _currentItem = dirPath;
                }
            }

            onLogLine(line, false);
        }
    }

    private static bool TryParseFileLine(string line, out string tag, out long bytes, out string path)
    {
        tag = string.Empty;
        bytes = 0;
        path = string.Empty;

        if (string.IsNullOrWhiteSpace(line) || !line.Contains('\t'))
        {
            return false;
        }

        Match match = FileLineRegex().Match(line);
        if (!match.Success)
        {
            return false;
        }

        string candidateTag = match.Groups["tag"].Value.Trim();
        string candidatePath = match.Groups["path"].Value.Trim();

        // Ignore directory rows and summary table rows.
        if (candidatePath.EndsWith('\\') ||
            candidateTag.Contains("Dir", StringComparison.OrdinalIgnoreCase) ||
            candidateTag.EndsWith(':'))
        {
            return false;
        }

        if (!long.TryParse(match.Groups["bytes"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsedBytes))
        {
            return false;
        }

        tag = candidateTag;
        bytes = parsedBytes;
        path = candidatePath;
        return true;
    }

    private static bool TryParseDirectoryLine(string line, out string dirPath)
    {
        dirPath = string.Empty;

        if (string.IsNullOrWhiteSpace(line) || !line.Contains('\t'))
        {
            return false;
        }

        Match match = DirectoryLineRegex().Match(line);
        if (!match.Success)
        {
            return false;
        }

        string tag = match.Groups["tag"].Value.Trim();
        if (tag.StartsWith("*EXTRA", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        dirPath = match.Groups["path"].Value.Trim();
        return dirPath.Length > 0;
    }

    private void ResetProgressState()
    {
        lock (_stateLock)
        {
            _phase = CopyPhase.Idle;
            _totalFiles = 0;
            _totalBytes = 0;
            _skippedFiles = 0;
            _skippedBytes = 0;
            _sessionCopiedFiles = 0;
            _sessionCopiedBytes = 0;
            _sessionTargetBytes = 0;
            _currentItem = string.Empty;
            _overallStopwatch.Reset();
            _copyPhaseStopwatch.Reset();
        }
    }

    private void SetPhase(CopyPhase phase, Action<CopyPhase>? onPhaseChanged)
    {
        lock (_stateLock)
        {
            _phase = phase;
        }

        onPhaseChanged?.Invoke(phase);
    }

    private static void AppendExclusions(List<string> args, CopyOptions options)
    {
        IReadOnlyList<string> exclusions = options.GetAllExclusions();
        if (exclusions.Count == 0)
        {
            return;
        }

        args.Add("/XD");
        args.AddRange(exclusions);
    }

    private static string NormalizeForComparison(string fullPath)
    {
        string normalized = fullPath.Replace('/', '\\');
        string? root = Path.GetPathRoot(normalized);

        if (!string.IsNullOrEmpty(root) &&
            string.Equals(normalized.TrimEnd('\\') + "\\", root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
        {
            return root.TrimEnd('\\') + "\\";
        }

        return normalized.TrimEnd('\\');
    }

    private static string FormatArgumentForPreview(string arg)
    {
        if (string.IsNullOrEmpty(arg))
        {
            return "\"\"";
        }

        bool needsQuotes = arg.Any(c => char.IsWhiteSpace(c) || c == '"');
        if (!needsQuotes)
        {
            return arg;
        }

        // Escape internal quotes and trailing backslashes cleanly for Windows command line preview.
        var sb = new StringBuilder();
        sb.Append('"');
        int trailingBackslashes = 0;

        foreach (char c in arg)
        {
            if (c == '\\')
            {
                trailingBackslashes++;
                sb.Append('\\');
            }
            else if (c == '"')
            {
                sb.Append('\\', trailingBackslashes);
                trailingBackslashes = 0;
                sb.Append("\\\"");
            }
            else
            {
                trailingBackslashes = 0;
                sb.Append(c);
            }
        }

        if (trailingBackslashes > 0)
        {
            sb.Append('\\', trailingBackslashes);
        }

        sb.Append('"');
        return sb.ToString();
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 0) bytes = 0;
        string[] suffixes = ["B", "KB", "MB", "GB", "TB", "PB"];
        double value = bytes;
        int unitIndex = 0;

        while (value >= 1024.0 && unitIndex < suffixes.Length - 1)
        {
            value /= 1024.0;
            unitIndex++;
        }

        return unitIndex == 0
            ? $"{bytes:N0} B"
            : $"{value:0.#} {suffixes[unitIndex]}";
    }

    public static string FormatSpeed(double bytesPerSecond)
    {
        if (bytesPerSecond <= 0)
        {
            return "Calculating...";
        }

        string[] suffixes = ["B/s", "KB/s", "MB/s", "GB/s", "TB/s"];
        double value = bytesPerSecond;
        int unitIndex = 0;

        while (value >= 1024.0 && unitIndex < suffixes.Length - 1)
        {
            value /= 1024.0;
            unitIndex++;
        }

        return $"{value:0.0} {suffixes[unitIndex]}";
    }

    public static string FormatDuration(TimeSpan duration)
    {
        if (duration < TimeSpan.Zero)
        {
            duration = TimeSpan.Zero;
        }

        int totalHours = (int)duration.TotalHours;
        return $"{totalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}";
    }
}
