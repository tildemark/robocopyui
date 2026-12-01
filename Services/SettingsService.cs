using System.Text.Json;
using System.Text.Json.Serialization;
using RoboCopyUI.Models;

namespace RoboCopyUI.Services;

/// <summary>
/// Persists and reloads user settings in %AppData%\RoboCopyUI\settings.json.
/// Fails gracefully if the settings file is missing, unreadable, or corrupted.
/// </summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string SettingsDirectory { get; }
    public string SettingsFilePath { get; }

    public SettingsService()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        SettingsDirectory = Path.Combine(appData, "RoboCopyUI");
        SettingsFilePath = Path.Combine(SettingsDirectory, "settings.json");
    }

    public CopyOptions Load()
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                return new CopyOptions();
            }

            string json = File.ReadAllText(SettingsFilePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return new CopyOptions();
            }

            CopyOptions? loaded = JsonSerializer.Deserialize<CopyOptions>(json, JsonOptions);
            if (loaded is null)
            {
                return new CopyOptions();
            }

            loaded.Normalize();
            return loaded;
        }
        catch
        {
            // Gracefully fall back to defaults if settings file is corrupted or inaccessible.
            return new CopyOptions();
        }
    }

    public void Save(CopyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        try
        {
            Directory.CreateDirectory(SettingsDirectory);

            CopyOptions snapshot = options.Clone();
            snapshot.Normalize();

            string json = JsonSerializer.Serialize(snapshot, JsonOptions);
            string tempFile = SettingsFilePath + ".tmp";

            File.WriteAllText(tempFile, json);
            File.Move(tempFile, SettingsFilePath, overwrite: true);
        }
        catch
        {
            // Never interrupt user workflow if settings persistence fails (e.g., restricted permissions).
        }
    }
}
