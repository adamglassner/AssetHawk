using System.IO;
using System.Text.Json;

namespace AssetHawk.Services;

public static class AppTheme
{
    public const string System = "System";
    public const string Light = "Light";
    public const string Dark = "Dark";
}

/// <summary>Per-user preferences saved to %AppData%\AssetHawk\settings.json.</summary>
public sealed class AppSettings
{
    public string Theme { get; set; } = AppTheme.System;

    /// <summary>Where the asset list is saved; null for %AppData%\AssetHawk\assets.json.</summary>
    public string? DataFile { get; set; }

    /// <summary>Assets page: "name", "type", "updated" or "serial".</summary>
    public string SortBy { get; set; } = "name";

    /// <summary>"Remember on this PC" for the master password: the unlocked key (DPAPI-protected for this Windows account)
    /// and the salt of the asset list it belongs to.</summary>
    public string? VaultSalt { get; set; }
    public string? VaultKey { get; set; }

    /// <summary>AssetHawk Server (optional): its address, the account, this PC's sign-in token (DPAPI-protected), whether the
    /// account can edit, and the last successful sync.</summary>
    public string? ServerUrl { get; set; }
    public string? ServerUser { get; set; }
    public string? ServerToken { get; set; }
    public bool ServerCanEdit { get; set; } = true;
    public DateTime? LastSync { get; set; }

    // Window position and size, restored on the next start.
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }

    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AssetHawk");
    private static string FilePath => Path.Combine(Root, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch
        {
            // Corrupt or unreadable settings fall back to defaults.
        }
        return new AppSettings();
    }

    public void Save()
    {
        if (SelfTest.IsRunning || Screenshots.IsRunning) return; // automated runs never touch real settings
        try
        {
            Directory.CreateDirectory(Root);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // Settings are a convenience; never crash over them.
        }
    }
}
