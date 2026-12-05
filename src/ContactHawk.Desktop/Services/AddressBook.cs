using ContactHawk.Models;

namespace ContactHawk.Services;

/// <summary>
/// The open address book. In the preview it's the made-up sample, kept in memory only; saving to this PC and syncing
/// with ContactHawk Server are coming soon.
/// </summary>
public static class AddressBook
{
    public static IReadOnlyList<Contact> Contacts { get; private set; } = SampleContacts.Build();

    /// <summary>Raised when a contact changes (favorites, for now).</summary>
    public static event EventHandler? Changed;

    public static Contact? Find(string id) => Contacts.FirstOrDefault(c => c.Id == id);

    public static int Count(string group) => Contacts.Count(c => Groups.Contains(c, group));

    public static IEnumerable<Contact> InGroup(string group) =>
        Contacts.Where(c => Groups.Contains(c, group)).OrderBy(c => c.SortKey, StringComparer.CurrentCultureIgnoreCase);

    public static void ToggleFavorite(Contact c)
    {
        c.Favorite = !c.Favorite;
        Changed?.Invoke(null, EventArgs.Empty);
    }

    public static void Reset()
    {
        Contacts = SampleContacts.Build();
        Changed?.Invoke(null, EventArgs.Empty);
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
        int? years = date.Year > 1 ? next.Year - date.Year : null;
        return new UpcomingDate(c, kind, next, years);
    }

    /// <summary>Age today, or null if the birth year isn't known.</summary>
    public static int? Age(DateTime? birthday, DateTime? today = null)
    {
        if (birthday is not DateTime b || b.Year <= 1) return null;
        var t = (today ?? DateTime.Today).Date;
        int age = t.Year - b.Year;
        if (t.Month < b.Month || (t.Month == b.Month && t.Day < b.Day)) age--;
        return age;
    }

    /// <summary>"March 14, 1989", or "May 5" with no year.</summary>
    public static string Pretty(DateTime date) => date.Year > 1 ? date.ToString("MMMM d, yyyy") : date.ToString("MMMM d");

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
