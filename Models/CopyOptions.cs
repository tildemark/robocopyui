using System.Text.Json.Serialization;

namespace RoboCopyUI.Models;

/// <summary>
/// Controls whether robocopy runs single-threaded (safe for mechanical HDDs / USB drives)
/// or multi-threaded with presets tuned for SATA SSDs vs NVMe SSDs.
/// </summary>
public enum DriveTypeMode
{
    HddOrUsb = 0,
    SataSsd = 1,
    NvmeSsd = 2
}

/// <summary>
/// Holds all user-configurable options for a RoboCopyUI transfer job.
/// Persisted as JSON in %AppData%\RoboCopyUI\settings.json.
/// </summary>
public sealed class CopyOptions
{
    public const int MinThreads = 1;
    public const int MaxThreads = 128;
    public const int DefaultSataThreads = 8;
    public const int DefaultNvmeThreads = 32;
    public const int DefaultThreads = DefaultSataThreads;
    public const int DefaultRetries = 2;
    public const int DefaultWaitSeconds = 2;

    public string SourcePath { get; set; } = string.Empty;
    public string DestinationPath { get; set; } = string.Empty;

    public DriveTypeMode DriveType { get; set; } = DriveTypeMode.HddOrUsb;
    public int ThreadCount { get; set; } = DefaultThreads;
    public bool QuietLogging { get; set; } = true;

    public bool DryRun { get; set; } = false;

    /// <summary>
    /// When enabled, passes /MOVE to robocopy so copied files and folders are permanently deleted
    /// from Source after copying (bypassing the Recycle Bin). Intentionally not persisted across
    /// restarts to prevent accidental data loss.
    /// </summary>
    [JsonIgnore]
    public bool MoveAndDeleteSource { get; set; } = false;

    /// <summary>
    /// When enabled, mirrors an empty temporary directory onto SourcePath (/MIR) to permanently
    /// fast-delete the folder without copying or moving anything (bypassing the Recycle Bin).
    /// Intentionally not persisted across restarts.
    /// </summary>
    [JsonIgnore]
    public bool FastDeleteOnly { get; set; } = false;

    public int Retries { get; set; } = DefaultRetries;
    public int WaitSeconds { get; set; } = DefaultWaitSeconds;
    public bool ShowOverallProgress { get; set; } = true;

    // Quick-toggle developer folder exclusions (/XD)
    public bool ExcludeNodeModules { get; set; } = true;
    public bool ExcludeGit { get; set; } = false;
    public bool ExcludeDist { get; set; } = false;
    public bool ExcludeBuild { get; set; } = false;
    public bool ExcludeBin { get; set; } = false;
    public bool ExcludeObj { get; set; } = false;
    public bool ExcludeNext { get; set; } = false;

    public string CustomExclusions { get; set; } = string.Empty;

    /// <summary>
    /// Returns the deduplicated list of directory exclusions combining checked quick-toggles
    /// and comma-separated custom exclusions.
    /// </summary>
    public IReadOnlyList<string> GetAllExclusions()
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddIfNew(string value)
        {
            string trimmed = value.Trim();
            if (trimmed.Length > 0 && seen.Add(trimmed))
            {
                result.Add(trimmed);
            }
        }

        if (ExcludeNodeModules) AddIfNew("node_modules");
        if (ExcludeGit) AddIfNew(".git");
        if (ExcludeDist) AddIfNew("dist");
        if (ExcludeBuild) AddIfNew("build");
        if (ExcludeBin) AddIfNew("bin");
        if (ExcludeObj) AddIfNew("obj");
        if (ExcludeNext) AddIfNew(".next");

        if (!string.IsNullOrWhiteSpace(CustomExclusions))
        {
            foreach (string rawPart in CustomExclusions.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                AddIfNew(rawPart);
            }
        }

        return result;
    }

    /// <summary>
    /// Ensures numeric values stay within valid robocopy bounds (e.g., after loading settings from disk).
    /// </summary>
    public void Normalize()
    {
        SourcePath ??= string.Empty;
        DestinationPath ??= string.Empty;
        CustomExclusions ??= string.Empty;

        if (!Enum.IsDefined(DriveType))
        {
            DriveType = DriveTypeMode.HddOrUsb;
        }

        ThreadCount = Math.Clamp(ThreadCount, MinThreads, MaxThreads);
        Retries = Math.Clamp(Retries, 0, 1000000);
        WaitSeconds = Math.Clamp(WaitSeconds, 0, 3600);
    }

    public CopyOptions Clone() => new()
    {
        SourcePath = SourcePath,
        DestinationPath = DestinationPath,
        DriveType = DriveType,
        ThreadCount = ThreadCount,
        QuietLogging = QuietLogging,
        DryRun = DryRun,
        MoveAndDeleteSource = MoveAndDeleteSource,
        FastDeleteOnly = FastDeleteOnly,
        Retries = Retries,
        WaitSeconds = WaitSeconds,
        ShowOverallProgress = ShowOverallProgress,
        ExcludeNodeModules = ExcludeNodeModules,
        ExcludeGit = ExcludeGit,
        ExcludeDist = ExcludeDist,
        ExcludeBuild = ExcludeBuild,
        ExcludeBin = ExcludeBin,
        ExcludeObj = ExcludeObj,
        ExcludeNext = ExcludeNext,
        CustomExclusions = CustomExclusions
    };
}
