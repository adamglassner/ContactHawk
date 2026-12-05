using System.IO;
using System.Text;
using System.Text.Json;
using ContactHawk.Models;

namespace ContactHawk.Services;

/// <summary>What's in the address book file.</summary>
public sealed class AddressBookFile
{
    public int Format { get; set; } = 1;
    public string App { get; set; } = "ContactHawk";
    public List<Contact> Contacts { get; set; } = [];
    public List<ContactGroup> Groups { get; set; } = [];
    /// <summary>Ids of contacts deleted forever that ContactHawk Server still needs to hear about.</summary>
    public List<string> PendingDeletes { get; set; } = [];
}

/// <summary>Reads and writes address book files: JSON, written to a temporary file first and swapped in, keeping the
/// previous version as <c>.bak</c>.</summary>
public static class AddressBookStore
{
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ContactHawk", "addressbook.json");

    public static AddressBookFile Read(string path)
    {
        var text = File.ReadAllText(path, Encoding.UTF8);
        var file = JsonSerializer.Deserialize<AddressBookFile>(text, Json) ?? throw new InvalidDataException("The file is empty.");
        if (file.App != "ContactHawk") throw new InvalidDataException("This isn't a ContactHawk address book.");
        file.Contacts ??= [];
        foreach (var c in file.Contacts)
        {
            // Older or hand-edited files: no nulls in lists
            c.Phones ??= []; c.Emails ??= []; c.Addresses ??= []; c.Websites ??= []; c.Related ??= []; c.Groups ??= [];
            c.First ??= ""; c.Last ??= ""; c.Notes ??= ""; c.AddressBook ??= AddressBooks.ThisPc;
        }
        file.Groups ??= [];
        file.PendingDeletes ??= [];
        return file;
    }

    public static void Write(string path, AddressBookFile file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(file, Json), new UTF8Encoding(false));
        if (File.Exists(path)) File.Copy(path, path + ".bak", overwrite: true);
        File.Move(temp, path, overwrite: true);
    }
}

/// <summary>
/// The open address book: every contact (including the Trash) and every group. Changes are saved straight away to the
/// address book file on this PC (see Settings for where it is). The self-test and screenshots use the made-up sample in
/// memory and never touch the real file.
/// </summary>
public static class AddressBook
{
    public const int TrashDays = 30;

    private static AddressBookFile _file = new();

    static AddressBook() => Models.Groups.Source = () => _file.Groups;

    /// <summary>Raised after any change (and after loading).</summary>
    public static event EventHandler? Changed;

    /// <summary>Raised after a change was saved (sync and app links listen to this).</summary>
    public static event EventHandler? Saved;

    /// <summary>Where the address book is saved.</summary>
    public static string FilePath => string.IsNullOrWhiteSpace(App.Settings.DataFile) ? AddressBookStore.DefaultPath : App.Settings.DataFile!;

    /// <summary>True when the open address book is the in-memory sample (self-test and screenshots).</summary>
    public static bool InMemory { get; private set; }

    /// <summary>A problem from the last load or save, shown in Settings; null when all is well.</summary>
    public static string? Problem { get; private set; }

    public static DateTime? LastSaved { get; private set; }

    /// <summary>Everyone not in the Trash.</summary>
    public static IReadOnlyList<Contact> Contacts => _file.Contacts.Where(c => c.Deleted == null).ToList();

    /// <summary>Everyone in the Trash, most recently deleted first.</summary>
    public static IReadOnlyList<Contact> Trash => _file.Contacts.Where(c => c.Deleted != null).OrderByDescending(c => c.Deleted).ToList();

    public static IReadOnlyList<ContactGroup> AllGroups => _file.Groups.Where(g => !g.Deleted).ToList();

    /// <summary>The whole file (sync and backups).</summary>
    public static AddressBookFile Data => _file;

    public static Contact? Find(string id) => _file.Contacts.FirstOrDefault(c => c.Id == id);

    public static int Count(string group) => Contacts.Count(c => Models.Groups.Contains(c, group));

    public static IEnumerable<Contact> InGroup(string group) =>
        Contacts.Where(c => Models.Groups.Contains(c, group)).OrderBy(c => c.SortKey, StringComparer.CurrentCultureIgnoreCase);

    // ----- Loading and saving -----

    /// <summary>Opens the address book file, or starts a new one with a few empty groups.</summary>
    public static void Load()
    {
        InMemory = false;
        Problem = null;
        string path = FilePath;
        try
        {
            _file = File.Exists(path) ? AddressBookStore.Read(path) : NewFile();
        }
        catch (Exception ex)
        {
            // Keep the unreadable file, then try the backup.
            try { File.Copy(path, path + ".unreadable", overwrite: true); } catch { }
            try
            {
                _file = AddressBookStore.Read(path + ".bak");
                Problem = $"The address book couldn't be read ({ex.Message}), so the previous version was opened. The unreadable file was kept as {Path.GetFileName(path)}.unreadable.";
            }
            catch
            {
                _file = NewFile();
                Problem = $"The address book couldn't be read ({ex.Message}). It was kept as {Path.GetFileName(path)}.unreadable and a new one was started.";
            }
        }
        PurgeOldTrash();
        Changed?.Invoke(null, EventArgs.Empty);
    }

    private static AddressBookFile NewFile() => new()
    {
        Groups =
        [
            new() { Name = "Family", Glyph = Ic.HomePerson, Color = "#E8654F" },
            new() { Name = "Friends", Glyph = Ic.PersonHeart, Color = "#D2477A" },
            new() { Name = "Work", Glyph = Ic.Briefcase, Color = "#2D7DD2" },
        ],
    };

    /// <summary>Opens the made-up sample in memory only (self-test and screenshots).</summary>
    public static void LoadSampleInMemory()
    {
        InMemory = true;
        _file = new AddressBookFile { Contacts = SampleContacts.Build(), Groups = SampleContacts.BuildGroups() };
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Adds the made-up sample contacts and groups to this address book (for trying ContactHawk out).</summary>
    public static int AddSample()
    {
        var map = new Dictionary<string, string>();
        foreach (var g in SampleContacts.BuildGroups())
        {
            var existing = _file.Groups.FirstOrDefault(x => !x.Deleted && x.Name.Equals(g.Name, StringComparison.CurrentCultureIgnoreCase));
            if (existing != null) { map[g.Id] = existing.Id; continue; }
            string newId = Contact.NewId();
            map[g.Id] = newId;
            g.Id = newId;
            _file.Groups.Add(g);
        }
        var people = SampleContacts.Build();
        foreach (var c in people)
        {
            c.Id = Contact.NewId();
            c.Groups = c.Groups.Select(k => map.TryGetValue(k, out var v) ? v : k).ToList();
            _file.Contacts.Add(c);
        }
        SaveAndNotify();
        return people.Count;
    }

    public static void Save()
    {
        if (InMemory || SelfTest.IsRunning || Screenshots.IsRunning) return;
        try
        {
            AddressBookStore.Write(FilePath, _file);
            LastSaved = DateTime.Now;
            Problem = null;
        }
        catch (Exception ex)
        {
            Problem = "Couldn't save the address book: " + ex.Message;
            Toaster.Show(Problem);
        }
    }

    private static void SaveAndNotify()
    {
        Save();
        Changed?.Invoke(null, EventArgs.Empty);
        Saved?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Replaces the whole address book (restoring a backup).</summary>
    public static void Replace(AddressBookFile file)
    {
        _file = file;
        foreach (var c in _file.Contacts) c.Dirty = true;
        foreach (var g in _file.Groups) g.Dirty = true;
        SaveAndNotify();
    }

    /// <summary>Moves the address book file to a new place and remembers it.</summary>
    public static void MoveTo(string path)
    {
        string old = FilePath;
        AddressBookStore.Write(path, _file);
        App.Settings.DataFile = path;
        App.Settings.Save();
        try
        {
            if (File.Exists(old) && !string.Equals(Path.GetFullPath(old), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) File.Delete(old);
        }
        catch { /* the old copy can stay */ }
        LastSaved = DateTime.Now;
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Tells everyone something changed that isn't a contact (name format, sort order).</summary>
    public static void Refresh() => Changed?.Invoke(null, EventArgs.Empty);

    /// <summary>Saves after sync changed things (without marking anything as needing to sync again).</summary>
    public static void SaveFromSync() => SaveAndNotifyQuiet();

    private static void SaveAndNotifyQuiet()
    {
        Save();
        Changed?.Invoke(null, EventArgs.Empty);
    }

    // ----- Contacts -----

    private static void Touch(Contact c)
    {
        c.Modified = DateTime.Now;
        c.Dirty = true;
    }

    public static void Add(Contact c)
    {
        c.Created = c.Modified = DateTime.Now;
        c.Dirty = true;
        c.Deleted = null;
        _file.Contacts.Add(c);
        SaveAndNotify();
    }

    /// <summary>Adds several at once (importing), with one save.</summary>
    public static void AddMany(IEnumerable<Contact> contacts)
    {
        foreach (var c in contacts)
        {
            c.Created = c.Modified = DateTime.Now;
            c.Dirty = true;
            _file.Contacts.Add(c);
        }
        SaveAndNotify();
    }

    /// <summary>Saves the editor's copy back into the contact.</summary>
    public static void Update(Contact c, Contact edited)
    {
        c.CopyFrom(edited);
        Touch(c);
        SaveAndNotify();
    }

    /// <summary>Saves changes made directly to one or more contacts.</summary>
    public static void Commit(params Contact[] contacts)
    {
        foreach (var c in contacts) Touch(c);
        SaveAndNotify();
    }

    public static void ToggleFavorite(Contact c)
    {
        c.Favorite = !c.Favorite;
        Touch(c);
        SaveAndNotify();
    }

    public static void MoveToTrash(params Contact[] contacts)
    {
        foreach (var c in contacts) { c.Deleted = DateTime.Now; Touch(c); }
        SaveAndNotify();
    }

    public static void Restore(params Contact[] contacts)
    {
        foreach (var c in contacts) { c.Deleted = null; Touch(c); }
        SaveAndNotify();
    }

    public static void DeleteForever(params Contact[] contacts)
    {
        foreach (var c in contacts)
        {
            _file.Contacts.Remove(c);
            if (c.ServerRev > 0) _file.PendingDeletes.Add(c.Id);
        }
        SaveAndNotify();
    }

    public static void EmptyTrash() => DeleteForever([.. Trash]);

    /// <summary>Contacts in the Trash for more than 30 days go for good.</summary>
    private static void PurgeOldTrash()
    {
        var old = _file.Contacts.Where(c => c.Deleted is DateTime d && (DateTime.Now - d).TotalDays > TrashDays).ToList();
        if (old.Count == 0) return;
        foreach (var c in old)
        {
            _file.Contacts.Remove(c);
            if (c.ServerRev > 0) _file.PendingDeletes.Add(c.Id);
        }
        Save();
    }

    /// <summary>Days until a contact in the Trash is deleted for good.</summary>
    public static int DaysLeft(Contact c) => c.Deleted is DateTime d ? Math.Max(0, TrashDays - (int)(DateTime.Now - d).TotalDays) : TrashDays;

    // ----- Groups -----

    public static void AddGroup(ContactGroup g)
    {
        g.Modified = DateTime.Now;
        g.Dirty = true;
        _file.Groups.Add(g);
        SaveAndNotify();
    }

    public static void UpdateGroup(ContactGroup g)
    {
        g.Modified = DateTime.Now;
        g.Dirty = true;
        SaveAndNotify();
    }

    /// <summary>Deletes a group. The people in it stay in the address book.</summary>
    public static void DeleteGroup(ContactGroup g)
    {
        g.Deleted = true;
        g.Modified = DateTime.Now;
        g.Dirty = true;
        foreach (var c in _file.Contacts.Where(c => c.Groups.Contains(g.Id)).ToList())
        {
            c.Groups.Remove(g.Id);
            Touch(c);
        }
        if (g.ServerRev == 0) _file.Groups.Remove(g);
        SaveAndNotify();
    }

    /// <summary>Puts a contact in exactly these (non-smart) groups.</summary>
    public static void SetGroups(Contact c, IEnumerable<string> groupIds)
    {
        c.Groups = groupIds.Distinct().ToList();
        Touch(c);
        SaveAndNotify();
    }

    public static void AddToGroup(ContactGroup g, IEnumerable<Contact> contacts)
    {
        foreach (var c in contacts.Where(c => !c.Groups.Contains(g.Id)).ToList()) { c.Groups.Add(g.Id); Touch(c); }
        SaveAndNotify();
    }
}

/// <summary>A birthday or anniversary coming up.</summary>
public sealed record UpcomingDate(Contact Contact, string Kind, DateTime Next, int? Years)
{
    public int DaysAway => (int)(Next - DateTime.Today).TotalDays;

    /// <summary>"Turns 37", "12th anniversary", or just "Birthday" when the year isn't known.</summary>
    public string What => Kind == "Birthday"
        ? Years is int y ? $"Turns {y}" : "Birthday"
        : Years is int a ? $"{Dates.Ordinal(a)} anniversary" : "Anniversary";

    public string WhenText => DaysAway switch
    {
        0 => "Today",
        1 => "Tomorrow",
        < 7 => $"{Next:dddd}",
        _ => $"{Next:MMM d}",
    };
}

public static class Dates
{
    /// <summary>The year stored when it isn't known (a leap year, so Feb 29 birthdays work).</summary>
    public const int NoYear = 4;

    /// <summary>True when the year is known.</summary>
    public static bool HasYear(DateTime d) => d.Year >= 1900;

    /// <summary>The next time this month and day comes round, today included. Feb 29 falls on Feb 28 in other years.</summary>
    public static DateTime Next(DateTime date, DateTime? today = null)
    {
        var t = (today ?? DateTime.Today).Date;
        DateTime On(int year) => new(year, date.Month, Math.Min(date.Day, DateTime.DaysInMonth(year, date.Month)));
        var d = On(t.Year);
        return d >= t ? d : On(t.Year + 1);
    }

    /// <summary>Every birthday and anniversary in the next <paramref name="days"/> days, soonest first.</summary>
    public static List<UpcomingDate> Upcoming(IEnumerable<Contact> contacts, int days = 366, DateTime? today = null)
    {
        var t = (today ?? DateTime.Today).Date;
        var list = new List<UpcomingDate>();
        foreach (var c in contacts)
        {
            if (c.Birthday is DateTime b) list.Add(Make(c, "Birthday", b, t));
            if (c.Anniversary is DateTime a) list.Add(Make(c, "Anniversary", a, t));
        }
        return list.Where(u => (u.Next - t).TotalDays < days)
            .OrderBy(u => u.Next).ThenBy(u => u.Contact.SortKey, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static UpcomingDate Make(Contact c, string kind, DateTime date, DateTime today)
    {
        var next = Next(date, today);
        int? years = HasYear(date) ? next.Year - date.Year : null;
        return new UpcomingDate(c, kind, next, years);
    }

    /// <summary>Age today, or null if the birth year isn't known.</summary>
    public static int? Age(DateTime? birthday, DateTime? today = null)
    {
        if (birthday is not DateTime b || !HasYear(b)) return null;
        var t = (today ?? DateTime.Today).Date;
        int age = t.Year - b.Year;
        if (t.Month < b.Month || (t.Month == b.Month && t.Day < b.Day)) age--;
        return age;
    }

    /// <summary>"March 14, 1989", or "May 5" with no year.</summary>
    public static string Pretty(DateTime date) => HasYear(date) ? date.ToString("MMMM d, yyyy") : date.ToString("MMMM d");

    public static string Ordinal(int n)
    {
        string suffix = (n % 100) is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return n + suffix;
    }
}

public static class When
{
    public static string Ago(DateTime time)
    {
        var days = (DateTime.Today - time.Date).TotalDays;
        if (days < 1) return "Today";
        if (days < 2) return "Yesterday";
        if (days < 7) return $"{(int)days} days ago";
        if (days < 30) return $"{(int)(days / 7)} week{((int)(days / 7) == 1 ? "" : "s")} ago";
        if (days < 365) return $"{(int)(days / 30)} month{((int)(days / 30) == 1 ? "" : "s")} ago";
        return time.ToString("MMM yyyy");
    }

    public static string Full(DateTime time) => time.ToString("MMMM d, yyyy 'at' h:mm tt");
}

/// <summary>Copies a contact's details to the clipboard and says so.</summary>
public static class Copier
{
    /// <summary>The last thing copied (the self-test checks this instead of the real clipboard).</summary>
    public static string? LastCopied { get; private set; }

    public static void Copy(string text, string what)
    {
        LastCopied = text;
        if (SelfTest.IsRunning || Screenshots.IsRunning) return; // CI machines may have no clipboard
        try
        {
            System.Windows.Clipboard.SetDataObject(text, true);
            Toaster.Show($"{what} copied.");
        }
        catch
        {
            Toaster.Show("Couldn't reach the clipboard. Try again.");
        }
    }
}
