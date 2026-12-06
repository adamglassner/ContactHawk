using System.IO;
using System.Text.Json;

namespace ContactHawk.Services;

public static class AppTheme
{
    public const string System = "System";
    public const string Light = "Light";
    public const string Dark = "Dark";
}

/// <summary>Per-user preferences saved to %AppData%\ContactHawk\settings.json.</summary>
public sealed class AppSettings
{
    public string Theme { get; set; } = AppTheme.System;

    /// <summary>Your name, for the greeting on Home. Empty: just "Good evening".</summary>
    public string? YourName { get; set; }

    /// <summary>Where the address book is saved; null for %AppData%\ContactHawk\addressbook.json.</summary>
    public string? DataFile { get; set; }

    /// <summary>Show names as "Chen, Maya".</summary>
    public bool LastNameFirst { get; set; }

    /// <summary>"last", "first" or "company".</summary>
    public string SortBy { get; set; } = "last";

    /// <summary>Birthday and anniversary reminders when ContactHawk starts.</summary>
    public bool Reminders { get; set; } = true;

    /// <summary>How many days ahead reminders look.</summary>
    public int ReminderDays { get; set; } = 7;

    /// <summary>The day reminders were last shown, so they show once a day.</summary>
    public DateTime? RemindersShown { get; set; }

    /// <summary>Default country code for tidying phone numbers ("1" for the US and Canada).</summary>
    public string PhoneCountry { get; set; } = "1";

    /// <summary>Bytehawk apps allowed to use the address book (by launcher id, e.g. "inboxhawk").</summary>
    public List<string> LinkedApps { get; set; } = [];

    /// <summary>Share the address book with linked apps (writes the shared files).</summary>
    public bool ShareWithApps { get; set; }

    /// <summary>ContactHawk Server: address, username and the device's sign-in token.</summary>
    public string? ServerUrl { get; set; }
    public string? ServerUser { get; set; }
    public string? ServerToken { get; set; }
    public string? DeviceId { get; set; }
    public long ServerCursor { get; set; }
    public DateTime? LastSync { get; set; }

    /// <summary>The server address books this PC can use (from the last sync).</summary>
    public List<ContactHawk.Sync.BookInfo> ServerBooks { get; set; } = [];

    // Window position and size, restored on the next start.
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }

    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ContactHawk");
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
