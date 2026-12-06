using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;
using ContactHawk.Models;

namespace ContactHawk.Services;

/// <summary>A Bytehawk app ContactHawk can link with.</summary>
public sealed record BytehawkApp(string Id, string Name, string Exe, string Glyph, string Uses, string Does);

/// <summary>
/// Links with the other Bytehawk apps. Linking is off until you turn it on for each app.
/// <list type="bullet">
/// <item>Finds the apps the Bytehawk Studio Launcher installed (its installed.json) and opens them for a contact:
/// InboxHawk for email, RingHawk for calls, messages and video, DayHawk for dates and invites, GlobeHawk for addresses,
/// TaskHawk for tasks. When an app isn't installed or linked, Windows' own handler is used (mailto:, tel:, sms:,
/// an .ics file, a map in the browser).</item>
/// <item>Keeps a shared copy of the address book for linked apps in %AppData%\BytehawkStudio\Shared\Contacts:
/// contacts.json, contacts.vcf and birthdays.ics (an iCalendar feed DayHawk or any calendar can subscribe to), plus
/// manifest.json saying which apps may use it. The files are removed when no app is linked.</item>
/// </list>
/// See LINKING.md in the repository for the formats and command-line arguments.
/// </summary>
public static class BytehawkLinks
{
    public static readonly IReadOnlyList<BytehawkApp> Apps =
    [
        new("inboxhawk", "InboxHawk", "InboxHawk.exe", Ic.Inbox, "Names and email addresses", "Fills in addresses as you type and emails people from their card."),
        new("waylo", "RingHawk", "RingHawk.exe", Ic.Call, "Names, phone numbers and photos", "Calls, messages and video calls from a contact's card; shows who's calling."),
        new("dayhawk", "DayHawk", "DayHawk.exe", Ic.CalendarStar, "Birthdays, anniversaries and email addresses", "Shows birthdays and anniversaries on your calendar and invites people to events."),
        new("vaulthawk", "VaultHawk", "VaultHawk.exe", Ic.ShieldLock, "Family names and email addresses", "Picks people to share logins with in shared family collections."),
        new("coinpilot", "LedgerHawk", "LedgerHawk.exe", Ic.Wallet, "Names and companies", "Uses people and businesses as payees and for who owes who."),
        new("taskflare", "TaskHawk", "TaskHawk.exe", Ic.TaskList, "Names", "Assigns tasks to people and adds reminders to call or email them."),
        new("globehawk", "GlobeHawk", "GlobeHawk.exe", Ic.Map, "Names and addresses", "Shows contacts' addresses on the map and gets directions."),
    ];

    public static BytehawkApp App(string id) => Apps.First(a => a.Id == id);

    public static string SharedFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BytehawkStudio", "Shared", "Contacts");

    private static string LauncherInstalled =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BytehawkStudio", "Launcher", "installed.json");

    /// <summary>Test hook: where installed apps are looked up (null for the launcher's list).</summary>
    public static Func<string, string?>? FindExeOverride { get; set; }

    // ----- Installed apps -----

    private static DateTime _readAt;
    private static Dictionary<string, string> _installed = [];

    /// <summary>The app's program file if the launcher installed it (or it's in the usual places), else null.</summary>
    public static string? ExePath(string id)
    {
        if (FindExeOverride != null) return FindExeOverride(id);
        if ((DateTime.Now - _readAt).TotalSeconds > 10) ReadInstalled();
        return _installed.TryGetValue(id, out var p) ? p : null;
    }

    public static bool IsInstalled(string id) => ExePath(id) != null;

    public static bool IsLinked(string id) => App_Settings.LinkedApps.Contains(id);

    /// <summary>Linked and installed: ContactHawk hands things to it.</summary>
    public static bool Uses(string id) => IsLinked(id) && IsInstalled(id);

    private static AppSettings App_Settings => ContactHawk.App.Settings;

    private static void ReadInstalled()
    {
        _readAt = DateTime.Now;
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(LauncherInstalled))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(LauncherInstalled));
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    var app = Apps.FirstOrDefault(a => a.Id.Equals(prop.Name, StringComparison.OrdinalIgnoreCase));
                    if (app == null) continue;
                    string? launch = Prop(prop.Value, "launchPath") ?? Prop(prop.Value, "LaunchPath");
                    string? folder = Prop(prop.Value, "installFolder") ?? Prop(prop.Value, "InstallFolder");
                    string? exe = launch != null && File.Exists(launch) ? launch
                        : folder != null && Directory.Exists(folder) ? Directory.EnumerateFiles(folder, app.Exe, SearchOption.AllDirectories).FirstOrDefault()
                        : null;
                    if (exe != null) found[app.Id] = exe;
                }
            }
        }
        catch { /* the launcher's list is a convenience */ }
        // Installed with their own Setup (per user or for everyone)
        foreach (var app in Apps.Where(a => !found.ContainsKey(a.Id)))
        {
            string name = Path.GetFileNameWithoutExtension(app.Exe);
            foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + @"\Programs", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) })
            {
                string candidate = Path.Combine(root, name, app.Exe);
                if (File.Exists(candidate)) { found[app.Id] = candidate; break; }
            }
        }
        _installed = found;
    }

    private static string? Prop(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    // ----- Turning links on and off -----

    public static void SetLinked(string id, bool on)
    {
        var list = App_Settings.LinkedApps;
        if (on && !list.Contains(id)) list.Add(id);
        if (!on) list.Remove(id);
        App_Settings.ShareWithApps = list.Count > 0;
        App_Settings.Save();
        WriteShared();
    }

    // ----- Opening things -----

    /// <summary>What happened (self-test): the program or link that was opened, and its arguments.</summary>
    public static (string Target, string Args)? LastOpened { get; private set; }

    private static bool Run(string target, string args = "")
    {
        LastOpened = (target, args);
        if (SelfTest.IsRunning || Screenshots.IsRunning) return true;
        try
        {
            Process.Start(new ProcessStartInfo(target) { Arguments = args, UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            Toaster.Show($"Couldn't open it: {ex.Message}");
            return false;
        }
    }

    private static string Q(string s) => "\"" + s.Replace("\"", "\\\"") + "\"";

    /// <summary>Opens a linked app with arguments, or returns false so the caller can fall back.</summary>
    private static bool Hand(string id, string args)
    {
        if (!Uses(id)) return false;
        return Run(ExePath(id)!, args);
    }

    public static void Email(Contact c, string? address = null)
    {
        address ??= c.PrimaryEmail;
        if (address == null) return;
        if (!Hand("inboxhawk", $"--compose {Q("mailto:" + address)} --to-name {Q(c.FullName)}")) Run($"mailto:{address}");
    }

    public static void Call(Contact c, string? number = null)
    {
        number ??= c.PrimaryPhone;
        if (number == null) return;
        string tel = "tel:" + PhoneFormat.Digits(number);
        if (!Hand("waylo", $"--call {Q(tel)} --name {Q(c.FullName)}")) Run(tel);
    }

    public static void Message(Contact c)
    {
        var number = c.PrimaryPhone;
        if (number == null) return;
        string sms = "sms:" + PhoneFormat.Digits(number);
        if (!Hand("waylo", $"--message {Q(sms)} --name {Q(c.FullName)}")) Run(sms);
    }

    public static bool CanVideo => Uses("waylo");

    public static void Video(Contact c)
    {
        string who = c.PrimaryEmail ?? (c.PrimaryPhone is string p ? "tel:" + PhoneFormat.Digits(p) : c.FullName);
        if (!Hand("waylo", $"--video {Q(who)} --name {Q(c.FullName)}"))
            Toaster.Show("Video calls need RingHawk. Install it from the Bytehawk Studio Launcher and link it in Bytehawk links.");
    }

    /// <summary>Invites them to a new event in DayHawk, or opens a ready-made meeting invite in your calendar app.</summary>
    public static void Invite(Contact c)
    {
        if (c.PrimaryEmail == null) return;
        if (Hand("dayhawk", $"--new-event --with {Q(c.PrimaryEmail)} --name {Q(c.FullName)}")) return;
        string path = Path.Combine(Path.GetTempPath(), $"Meeting with {Safe(c.FullName)}.ics");
        var start = DateTime.Today.AddDays(1).AddHours(10);
        File.WriteAllText(path, CalendarFiles.Invite(c, start, start.AddHours(1)), new UTF8Encoding(false));
        Run(path);
    }

    /// <summary>Puts a birthday or anniversary on the calendar (DayHawk, or Windows' calendar app via an .ics file).</summary>
    public static void AddDateToCalendar(Contact c, string kind)
    {
        if (Hand("dayhawk", $"--subscribe {Q(Path.Combine(SharedFolder, "birthdays.ics"))} --show {Q(c.Id)}")) return;
        string path = Path.Combine(Path.GetTempPath(), $"{Safe(c.FullName)} {kind.ToLowerInvariant()}.ics");
        File.WriteAllText(path, CalendarFiles.Feed([c], kind), new UTF8Encoding(false));
        Run(path);
    }

    public static void Map(Contact c, string address)
    {
        string oneLine = address.Replace("\r", "").Replace("\n", ", ");
        if (!Hand("globehawk", $"--search {Q(oneLine)} --label {Q(c.FullName)}"))
            Run("https://www.openstreetmap.org/search?query=" + Uri.EscapeDataString(oneLine));
    }

    public static void Website(string url) => Run(url.Contains("://") ? url : "https://" + url);

    public static void NewTask(Contact c)
    {
        if (!Hand("taskflare", $"--new-task {Q($"Get in touch with {c.FullName}")} --contact {Q(c.Id)}"))
            Toaster.Show("Tasks need TaskHawk. Install it from the Bytehawk Studio Launcher and link it in Bytehawk links.");
    }

    public static void Open(string id)
    {
        if (ExePath(id) is string exe) Run(exe);
        else Toaster.Show($"{App(id).Name} isn't installed. Get it from the Bytehawk Studio Launcher.");
    }

    private static string Safe(string s) => string.Concat(s.Where(ch => !Path.GetInvalidFileNameChars().Contains(ch))).Trim() is { Length: > 0 } x ? x : "Contact";

    // ----- The shared address book -----

    private static DispatcherTimer? _debounce;

    /// <summary>Starts keeping the shared files up to date (called once at startup).</summary>
    public static void Start()
    {
        AddressBook.Saved += (_, _) =>
        {
            if (!App_Settings.ShareWithApps) return;
            _debounce ??= new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => { _debounce!.Stop(); WriteShared(); }, Dispatcher.CurrentDispatcher);
            _debounce.Stop();
            _debounce.Start();
        };
        WriteShared();
    }

    public static DateTime? LastShared { get; private set; }

    /// <summary>Writes (or, with no linked apps, removes) the shared files. <paramref name="folder"/> is for tests.</summary>
    public static void WriteShared(string? folder = null)
    {
        folder ??= SharedFolder;
        if (folder == SharedFolder && (AddressBook.InMemory || SelfTest.IsRunning || Screenshots.IsRunning)) return;
        try
        {
            if (!App_Settings.ShareWithApps || App_Settings.LinkedApps.Count == 0)
            {
                foreach (var f in new[] { "contacts.json", "contacts.vcf", "birthdays.ics", "manifest.json" })
                    if (File.Exists(Path.Combine(folder, f))) File.Delete(Path.Combine(folder, f));
                return;
            }
            Directory.CreateDirectory(folder);
            var people = AddressBook.Contacts;
            WriteAtomic(Path.Combine(folder, "contacts.json"), SharedJson(people));
            WriteAtomic(Path.Combine(folder, "contacts.vcf"), VCard.Write(people));
            WriteAtomic(Path.Combine(folder, "birthdays.ics"), CalendarFiles.Feed(people));
            WriteAtomic(Path.Combine(folder, "manifest.json"), JsonSerializer.Serialize(new
            {
                app = "ContactHawk",
                version = ContactHawk.App.VersionText,
                format = 1,
                updated = DateTime.UtcNow,
                count = people.Count,
                linkedApps = App_Settings.LinkedApps,
                open = "ContactHawk.exe --open <contact id or email>",
            }, new JsonSerializerOptions { WriteIndented = true }));
            LastShared = DateTime.Now;
        }
        catch (Exception ex)
        {
            Toaster.Show("Couldn't update the shared address book for linked apps: " + ex.Message);
        }
    }

    private static void WriteAtomic(string path, string text)
    {
        File.WriteAllText(path + ".tmp", text, new UTF8Encoding(false));
        File.Move(path + ".tmp", path, overwrite: true);
    }

    /// <summary>The simple JSON other apps read: one entry per contact.</summary>
    public static string SharedJson(IEnumerable<Contact> people) => JsonSerializer.Serialize(new
    {
        format = 1,
        me = AddressBook.Me?.Id,
        contacts = people.Select(c => new
        {
            id = c.Id,
            name = c.FullName,
            first = c.First,
            last = c.Last,
            nickname = c.Nickname,
            company = c.Company,
            jobTitle = c.JobTitle,
            isBusiness = c.IsBusiness,
            favorite = c.Favorite,
            emails = c.Emails.Select(e => new { label = e.Label, value = e.Value }),
            phones = c.Phones.Select(p => new { label = p.Label, value = p.Value, dial = PhoneFormat.Canonical(p.Value, ContactHawk.App.Settings.PhoneCountry) }),
            addresses = c.Addresses.Select(a => new { label = a.Label, value = a.Value }),
            websites = c.Websites,
            birthday = c.Birthday is DateTime b ? (Dates.HasYear(b) ? b.ToString("yyyy-MM-dd") : b.ToString("--MM-dd")) : null,
            anniversary = c.Anniversary is DateTime a ? (Dates.HasYear(a) ? a.ToString("yyyy-MM-dd") : a.ToString("--MM-dd")) : null,
            groups = c.GroupNames,
            related = c.Related.Select(r => new { label = r.Label, name = r.Name }),
            hasPhoto = c.Photo != null,
            modified = c.Modified.ToUniversalTime(),
        }),
    }, new JsonSerializerOptions { WriteIndented = true });
}

/// <summary>iCalendar (.ics) files: a feed of yearly birthdays and anniversaries, and meeting invites.</summary>
public static class CalendarFiles
{
    private static string Esc(string s) => s.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r", "").Replace("\n", "\\n");

    /// <summary>Every birthday and anniversary as an all-day event repeating every year.</summary>
    public static string Feed(IEnumerable<Contact> people, string? onlyKind = null)
    {
        var sb = new StringBuilder();
        sb.Append("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Bytehawk Studio//ContactHawk//EN\r\nCALSCALE:GREGORIAN\r\nX-WR-CALNAME:Birthdays (ContactHawk)\r\n");
        string stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");
        foreach (var c in people)
        {
            foreach (var (kind, date) in new[] { ("Birthday", c.Birthday), ("Anniversary", c.Anniversary) })
            {
                if (date is not DateTime d || (onlyKind != null && onlyKind != kind)) continue;
                // A no-year date starts this year; Feb 29 repeats on Feb 28 in other years.
                int year = Dates.HasYear(d) ? d.Year : DateTime.Today.Year;
                int day = Math.Min(d.Day, DateTime.DaysInMonth(year, d.Month));
                var start = new DateTime(year, d.Month, day);
                string title = kind == "Birthday" ? $"{c.FullName}'s birthday" : $"{c.FullName}'s anniversary";
                sb.Append("BEGIN:VEVENT\r\n");
                sb.Append($"UID:{c.Id}-{kind.ToLowerInvariant()}@contacthawk\r\n");
                sb.Append($"DTSTAMP:{stamp}\r\n");
                sb.Append($"DTSTART;VALUE=DATE:{start:yyyyMMdd}\r\n");
                sb.Append($"DTEND;VALUE=DATE:{start.AddDays(1):yyyyMMdd}\r\n");
                sb.Append(d.Month == 2 && d.Day == 29 ? "RRULE:FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=-1\r\n" : "RRULE:FREQ=YEARLY\r\n");
                sb.Append($"SUMMARY:{Esc(title)}\r\n");
                if (Dates.HasYear(d)) sb.Append($"DESCRIPTION:{Esc(kind == "Birthday" ? $"Born {d:MMMM d, yyyy}" : $"Since {d:MMMM d, yyyy}")}\r\n");
                sb.Append("TRANSP:TRANSPARENT\r\nCATEGORIES:" + kind.ToUpperInvariant() + "\r\nEND:VEVENT\r\n");
            }
        }
        sb.Append("END:VCALENDAR\r\n");
        return sb.ToString();
    }

    public static string Invite(Contact c, DateTime start, DateTime end)
    {
        string f(DateTime t) => t.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'");
        return "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Bytehawk Studio//ContactHawk//EN\r\nMETHOD:REQUEST\r\nBEGIN:VEVENT\r\n" +
               $"UID:{Guid.NewGuid():N}@contacthawk\r\nDTSTAMP:{f(DateTime.Now)}\r\nDTSTART:{f(start)}\r\nDTEND:{f(end)}\r\n" +
               $"SUMMARY:{Esc($"Meet with {c.FullName}")}\r\n" +
               $"ATTENDEE;CN={Esc(c.FullName)};ROLE=REQ-PARTICIPANT;RSVP=TRUE:mailto:{c.PrimaryEmail}\r\n" +
               "END:VEVENT\r\nEND:VCALENDAR\r\n";
    }
}
