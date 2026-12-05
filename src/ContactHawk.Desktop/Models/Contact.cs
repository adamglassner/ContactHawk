namespace ContactHawk.Models;

/// <summary>A labeled value on a contact: "Mobile" 555-0142, "Work" maya@example.com, "Home" (an address).</summary>
public sealed record Labeled(string Label, string Value);

/// <summary>A person related to a contact: "Spouse" Jordan Ellis.</summary>
public sealed record Relation(string Label, string Name);

/// <summary>One person in the address book.</summary>
public sealed class Contact
{
    public required string Id { get; init; }
    public string First { get; init; } = "";
    public string Last { get; init; } = "";
    public string? Nickname { get; init; }
    public string? Company { get; init; }
    public string? JobTitle { get; init; }

    public Labeled[] Phones { get; init; } = [];
    public Labeled[] Emails { get; init; } = [];
    public Labeled[] Addresses { get; init; } = [];
    public string[] Websites { get; init; } = [];

    /// <summary>Birthday. Year 1 means the year isn't known.</summary>
    public DateTime? Birthday { get; init; }
    public DateTime? Anniversary { get; init; }
    public Relation[] Related { get; init; } = [];

    /// <summary>Group keys (see <see cref="Groups"/>).</summary>
    public string[] Groups { get; init; } = [];
    public string Notes { get; init; } = "";
    public bool Favorite { get; set; }

    /// <summary>Where the contact lives. Only "On this PC" in the preview; ContactHawk Server address books are coming soon.</summary>
    public string AddressBook { get; init; } = Models.AddressBooks.ThisPc;

    public DateTime Created { get; init; }
    public DateTime Modified { get; init; }

    // ----- Derived -----

    /// <summary>"Maya Chen", or the company for a business with no person's name.</summary>
    public string Name
    {
        get
        {
            var n = $"{First} {Last}".Trim();
            return n.Length > 0 ? n : Company ?? "(no name)";
        }
    }

    /// <summary>Sorting and the A–Z letters use the last name, then the first.</summary>
    public string SortKey => (Last.Length > 0 ? Last + " " + First : Name).Trim();

    public bool IsBusiness => First.Length == 0 && Last.Length == 0;

    public string Initials
    {
        get
        {
            if (IsBusiness)
            {
                var words = (Company ?? "?").Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => char.IsLetterOrDigit(w[0])).ToArray();
                if (words.Length == 0) return "?";
                return string.Concat(words.Take(2).Select(w => char.ToUpperInvariant(w[0])));
            }
            return (First.Length > 0 ? First[..1] : "").ToUpperInvariant() + (Last.Length > 0 ? Last[..1] : "").ToUpperInvariant();
        }
    }

    /// <summary>The second line in lists: job and company, else the first email or phone.</summary>
    public string Subtitle
    {
        get
        {
            if (JobTitle != null && Company != null && !IsBusiness) return $"{JobTitle} · {Company}";
            if (Company != null && !IsBusiness) return Company;
            if (JobTitle != null) return JobTitle;
            if (Emails.Length > 0) return Emails[0].Value;
            if (Phones.Length > 0) return Phones[0].Value;
            return GroupNames.FirstOrDefault() ?? "Contact";
        }
    }

    public IEnumerable<string> GroupNames => Groups.Select(Models.Groups.Title);

    /// <summary>Avatar color, picked from the name so a contact always gets the same one.</summary>
    public string Color
    {
        get
        {
            uint h = 2166136261;
            foreach (char c in Id) h = (h ^ c) * 16777619;
            return AvatarColors[h % (uint)AvatarColors.Length];
        }
    }

    private static readonly string[] AvatarColors =
        ["#5A48D8", "#E8654F", "#1F8A70", "#D2477A", "#2D7DD2", "#C77A12", "#7B4FC9", "#2A9D8F", "#B5476B", "#4D6CD9", "#8A6B16", "#3A8F4B"];

    public string? PrimaryPhone => Phones.FirstOrDefault(p => p.Label == "Mobile")?.Value ?? Phones.FirstOrDefault()?.Value;
    public string? PrimaryEmail => Emails.FirstOrDefault()?.Value;

    /// <summary>Search matches names, nickname, company, job, phones (digits too), emails, addresses, groups and notes.</summary>
    public bool Matches(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var hay = string.Join("\n", new[] { Name, Nickname, Company, JobTitle, Notes }
            .Concat(Emails.Select(e => e.Value)).Concat(Addresses.Select(a => a.Value)).Concat(Websites)
            .Concat(Phones.Select(p => p.Value)).Concat(GroupNames).Concat(Related.Select(r => r.Name))
            .Where(s => !string.IsNullOrEmpty(s)));
        string digits = new(Phones.SelectMany(p => p.Value).Where(char.IsDigit).ToArray());
        return words.All(w =>
            hay.Contains(w, StringComparison.CurrentCultureIgnoreCase) ||
            (w.All(c => char.IsDigit(c) || c is '-' or '(' or ')' or '.') && w.Count(char.IsDigit) >= 3 &&
             digits.Contains(new string(w.Where(char.IsDigit).ToArray()))));
    }
}

/// <summary>Where contacts are kept.</summary>
public static class AddressBooks
{
    public const string ThisPc = "On this PC";
    public const string Server = "ContactHawk Server";
}

/// <summary>The groups in the sidebar. "all" and "favorites" are built in; the rest are the sample's groups.</summary>
public static class Groups
{
    public sealed record GroupInfo(string Key, string Title, string Glyph);

    public static readonly IReadOnlyList<GroupInfo> All =
    [
        new("all", "All contacts", Ic.People),
        new("favorites", "Favorites", Ic.Star),
        new("family", "Family", Ic.HomePerson),
        new("friends", "Friends", Ic.PersonHeart),
        new("work", "Work", Ic.Briefcase),
        new("neighbors", "Neighbors", Ic.Home),
        new("school", "School", Ic.Community),
        new("services", "Services", Ic.Building),
    ];

    public static IEnumerable<string> Keys => All.Select(g => g.Key);

    public static string Title(string key) => All.FirstOrDefault(g => g.Key == key)?.Title ?? key;
    public static string Glyph(string key) => All.FirstOrDefault(g => g.Key == key)?.Glyph ?? Ic.Tag;

    public static bool Contains(Contact c, string key) => key switch
    {
        "all" => true,
        "favorites" => c.Favorite,
        _ => c.Groups.Contains(key),
    };
}
