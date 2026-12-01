namespace RoboCopyUI.Models;

/// <summary>
/// High-level outcome classification for a robocopy execution.
/// </summary>
public enum RobocopyOutcome
{
    Success,
    Error,
    Cancelled
}

/// <summary>
/// Represents the final status of a robocopy transfer, including bitwise exit code decoding.
/// Per Windows robocopy specification, exit codes 0-7 indicate success and 8+ indicate errors.
/// </summary>
public sealed class RobocopyResult
{
    public int ExitCode { get; init; }
    public RobocopyOutcome Outcome { get; init; }
    public bool IsSuccess => Outcome == RobocopyOutcome.Success;
    public bool IsCancelled => Outcome == RobocopyOutcome.Cancelled;
    public bool IsError => Outcome == RobocopyOutcome.Error;
    public string Summary { get; init; } = string.Empty;
    public string DetailedDescription { get; init; } = string.Empty;
    public TimeSpan Elapsed { get; init; }
    public long FilesCompleted { get; init; }
    public long BytesCompleted { get; init; }

    public static RobocopyResult FromExitCode(
        int exitCode,
        TimeSpan elapsed,
        bool isDryRun,
        long filesCompleted = 0,
        long bytesCompleted = 0)
    {
        string modePrefix = isDryRun ? "Dry Run " : string.Empty;

        if (exitCode < 0)
        {
            return new RobocopyResult
            {
                ExitCode = exitCode,
                Outcome = RobocopyOutcome.Error,
                Summary = $"{modePrefix}Failed (Exit Code {exitCode})",
                DetailedDescription = "Robocopy terminated unexpectedly with a negative exit code.",
                Elapsed = elapsed,
                FilesCompleted = filesCompleted,
                BytesCompleted = bytesCompleted
            };
        }

        if (exitCode == 0)
        {
            return new RobocopyResult
            {
                ExitCode = 0,
                Outcome = RobocopyOutcome.Success,
                Summary = $"{modePrefix}Completed — No changes needed (Exit Code 0)",
                DetailedDescription = "Source and destination are already synchronized; no files were copied.",
                Elapsed = elapsed,
                FilesCompleted = filesCompleted,
                BytesCompleted = bytesCompleted
            };
        }

        var flags = new List<string>();
        if ((exitCode & 1) != 0) flags.Add(isDryRun ? "Files would be copied" : "Files copied successfully");
        if ((exitCode & 2) != 0) flags.Add("Extra files/directories detected in destination");
        if ((exitCode & 4) != 0) flags.Add("Mismatched files/directories detected");
        if ((exitCode & 8) != 0) flags.Add("Some files/directories failed to copy (retry limit exceeded)");
        if ((exitCode & 16) != 0) flags.Add("Serious error occurred (usage error, invalid path, or access denied)");

        string details = flags.Count > 0
            ? string.Join("; ", flags) + "."
            : $"Unrecognized exit code ({exitCode}).";

        bool isSuccess = exitCode <= 7;
        string summary = isSuccess
            ? $"{modePrefix}Completed Successfully (Exit Code {exitCode})"
            : $"{modePrefix}Completed with Errors (Exit Code {exitCode})";

        return new RobocopyResult
        {
            ExitCode = exitCode,
            Outcome = isSuccess ? RobocopyOutcome.Success : RobocopyOutcome.Error,
            Summary = summary,
            DetailedDescription = details,
            Elapsed = elapsed,
            FilesCompleted = filesCompleted,
            BytesCompleted = bytesCompleted
        };
    }

    public static RobocopyResult Cancelled(TimeSpan elapsed, long filesCompleted = 0, long bytesCompleted = 0) =>
        new()
        {
            ExitCode = -1,
            Outcome = RobocopyOutcome.Cancelled,
            Summary = "Transfer Cancelled by User",
            DetailedDescription = "The robocopy process was stopped. You can safely run again to resume from where it left off.",
            Elapsed = elapsed,
            FilesCompleted = filesCompleted,
            BytesCompleted = bytesCompleted
        };

    public static RobocopyResult FailedToStart(string errorMessage, TimeSpan elapsed) =>
        new()
        {
            ExitCode = 16,
            Outcome = RobocopyOutcome.Error,
            Summary = "Failed to Start Robocopy",
            DetailedDescription = errorMessage,
            Elapsed = elapsed
        };
}

/// <summary>
/// Totals parsed from Phase 1 dry-run pre-scan.
/// </summary>
public sealed class PreScanResult
{
    public long TotalFiles { get; init; }
    public long ToCopyFiles { get; init; }
    public long SkippedFiles { get; init; }

    public long TotalBytes { get; init; }
    public long ToCopyBytes { get; init; }
    public long SkippedBytes { get; init; }

    public int ExitCode { get; init; }
    public bool Succeeded { get; init; }
}

/// <summary>
/// Phases of a robocopy job reported to the UI.
/// </summary>
public enum CopyPhase
{
    Idle,
    PreScanning,
    CopyingWithProgress,
    CopyingIndeterminate
}

/// <summary>
/// Thread-safe snapshot of live transfer metrics polled by the UI timer.
/// </summary>
public sealed record CopyProgressSnapshot(
    CopyPhase Phase,
    long CompletedFiles,
    long TotalFiles,
    long CompletedBytes,
    long TotalBytes,
    long SessionCopiedBytes,
    long SessionTargetBytes,
    double BytesPerSecond,
    TimeSpan? EstimatedRemaining,
    TimeSpan Elapsed,
    string CurrentItem);
