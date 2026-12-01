using System.Reflection;
using System.Runtime.InteropServices;

namespace RoboCopyUI.Models;

/// <summary>
/// Centralized application metadata, developer credits, and official URLs
/// displayed in the About dialog and used for diagnostics.
/// </summary>
public static class AppMetadata
{
    public const string AppName = "RoboCopyUI";
    public const string Tagline = "Fast, Safe, Storage-Aware GUI Wrapper for Windows Robocopy";
    public const string DeveloperName = "Alfredo Sanchez Jr";
    public const string DeveloperHandle = "@tildemark";
    public const string DeveloperWebsiteUrl = "https://sanchez.ph";
    public const string ContactEmail = "tildemark@gmail.com";
    public const string CopyrightNotice = "Copyright © 2026 Alfredo Sanchez Jr";
    public const string LicenseSummary = "Freeware / Open Source — Zero Telemetry, 100% Offline";

    public const string WebsiteUrl = "https://robocopyui.sanchez.ph";
    public const string DownloadUrl = "https://robocopyui.sanchez.ph/download.html";
    public const string PrivacyPolicyUrl = "https://robocopyui.sanchez.ph/privacy.html";
    public const string TermsOfServiceUrl = "https://robocopyui.sanchez.ph/terms.html";
    public const string RepositoryUrl = "https://github.com/tildemark/robocopyui";

    public static string Version
    {
        get
        {
            Assembly assembly = Assembly.GetExecutingAssembly();
            string? infoVersion = assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion;

            if (!string.IsNullOrWhiteSpace(infoVersion))
            {
                // Strip any SourceLink "+commitHash" suffix for clean display.
                int plusIndex = infoVersion.IndexOf('+');
                return plusIndex > 0 ? infoVersion[..plusIndex] : infoVersion;
            }

            return assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        }
    }

    public static string RuntimeDescription => RuntimeInformation.FrameworkDescription;

    public static string OsDescription =>
        $"{RuntimeInformation.OSDescription.Trim()} ({RuntimeInformation.OSArchitecture})";

    public static string BuildDiagnosticSummary(string settingsFilePath) =>
        $"""
        {AppName} v{Version}
        Developer: {DeveloperName} ({DeveloperHandle})
        Runtime: {RuntimeDescription}
        OS: {OsDescription}
        Settings: {settingsFilePath}
        Website: {WebsiteUrl}
        """;

    /// <summary>
    /// Loads the embedded multi-resolution application icon (works in single-file publish mode too).
    /// </summary>
    public static Icon? LoadAppIcon()
    {
        try
        {
            using Stream? stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("RoboCopyUI.Assets.app.ico");
            if (stream is not null)
            {
                return new Icon(stream);
            }

            if (!string.IsNullOrWhiteSpace(Environment.ProcessPath) && File.Exists(Environment.ProcessPath))
            {
                return Icon.ExtractAssociatedIcon(Environment.ProcessPath);
            }
        }
        catch
        {
            // Fall back silently to default WinForms icon if resource loading fails.
        }

        return null;
    }

    /// <summary>
    /// Loads the embedded 128x128 rounded app logo PNG for the About dialog.
    /// </summary>
    public static Image? LoadAppLogoImage() => LoadEmbeddedImage("RoboCopyUI.Assets.app-icon-128.png");

    /// <summary>
    /// Loads the embedded 64x64 Vector4 company logo PNG for the About dialog.
    /// </summary>
    public static Image? LoadCompanyLogoImage() => LoadEmbeddedImage("RoboCopyUI.Assets.vector4-logo-64.png");

    private static Image? LoadEmbeddedImage(string resourceName)
    {
        try
        {
            using Stream? stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream(resourceName);
            if (stream is not null)
            {
                // Copy into a detached Bitmap so the underlying resource stream can be disposed safely.
                using var loaded = Image.FromStream(stream);
                return new Bitmap(loaded);
            }
        }
        catch
        {
            // Ignore and let caller use fallback rendering.
        }

        return null;
    }
}
