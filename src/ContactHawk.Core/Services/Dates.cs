using ContactHawk.Models;

namespace ContactHawk.Services;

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
