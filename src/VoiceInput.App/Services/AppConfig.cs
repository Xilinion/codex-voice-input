using System.Text.Json;
using System.Text.Json.Serialization;

namespace VoiceInput.App.Services;

public enum TextInjectionMode
{
    /// <summary>Copy to the clipboard and send Ctrl+V.</summary>
    Paste,

    /// <summary>Replay the text character by character with SendInput.</summary>
    Type,
}

public sealed class AppConfig
{
    public const double MinCapsuleScale = 0.75;
    public const double MaxCapsuleScale = 2.5;
    public const int MinSettingsWindowWidth = 360;
    public const int MinSettingsWindowHeight = 420;

    private double capsuleScale = 1.0;
    private int settingsWindowWidth = 420;
    private int settingsWindowHeight = 560;

    public string Hotkey { get; set; } = HotkeyDefinition.Default.Display;

    /// <summary>
    /// Set once the stored hotkey has been considered for the move from the old
    /// three-key default to the two-key one, so a deliberate Ctrl+Alt+Space is only
    /// ever replaced on the first run after the upgrade.
    /// </summary>
    public bool HotkeyDefaultMigrated { get; set; }

    public string? AuthFile { get; set; }
    public int AudioDeviceNumber { get; set; } = 0;
    public bool ShowAfterInput { get; set; } = true;
    public bool DarkMode { get; set; }

    /// <summary>Extra size multiplier applied on top of the monitor DPI scale.</summary>
    public double CapsuleScale
    {
        get => capsuleScale;
        set => capsuleScale = Math.Clamp(
            double.IsFinite(value) && value > 0 ? value : 1.0,
            MinCapsuleScale,
            MaxCapsuleScale);
    }

    /// <summary>Keeps every recognition on the clipboard without a manual copy click.</summary>
    public bool AutoCopyToClipboard { get; set; } = true;

    /// <summary>
    /// <see cref="TextInjectionMode.Paste"/> uses the clipboard plus Ctrl+V;
    /// <see cref="TextInjectionMode.Type"/> replays the text as synthetic keystrokes.
    /// </summary>
    public TextInjectionMode InjectionMode { get; set; } = TextInjectionMode.Paste;

    /// <summary>Settings window size in device-independent pixels.</summary>
    public int SettingsWindowWidth
    {
        get => settingsWindowWidth;
        set => settingsWindowWidth = Math.Max(MinSettingsWindowWidth, value);
    }

    public int SettingsWindowHeight
    {
        get => settingsWindowHeight;
        set => settingsWindowHeight = Math.Max(MinSettingsWindowHeight, value);
    }

    public static string DirectoryPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexVoiceInput");

    public static string FilePath => Path.Combine(DirectoryPath, "config.json");

    public static AppConfig Load()
    {
        Directory.CreateDirectory(DirectoryPath);
        if (!File.Exists(FilePath))
        {
            var created = new AppConfig { HotkeyDefaultMigrated = true };
            created.Save();
            return created;
        }

        try
        {
            var config = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath), JsonOptions());
            config ??= new AppConfig();
            config.MigrateHotkeyDefault();
            config.Save();
            return config;
        }
        catch (Exception error)
        {
            AppDiagnostics.Error("Failed to load config; using defaults", error);
            return new AppConfig();
        }
    }

    /// <summary>
    /// Moves configurations still on the previous <c>Ctrl+Alt+Space</c> default to the
    /// current two-key default. Runs at most once per configuration file.
    /// </summary>
    public void MigrateHotkeyDefault()
    {
        if (HotkeyDefaultMigrated)
        {
            return;
        }

        HotkeyDefaultMigrated = true;
        if (string.Equals(Hotkey, HotkeyDefinition.LegacyDefaultDisplay, StringComparison.OrdinalIgnoreCase))
        {
            Hotkey = HotkeyDefinition.Default.Display;
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(DirectoryPath);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions()));
    }

    private static JsonSerializerOptions JsonOptions()
    {
        return new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        };
    }
}
