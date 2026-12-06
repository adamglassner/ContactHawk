using System.Text.Json.Serialization;

namespace ContactHawk.Models;

/// <summary>A labeled value on a contact: "Mobile" 555-0142, "Work" maya@example.com, "Home" (an address).</summary>
public sealed record Labeled(string Label, string Value);

/// <summary>A person related to a contact: "Spouse" Jordan Ellis.</summary>
public sealed record Relation(string Label, string Name);

/// <summary>One person (or business) in the address book.</summary>
public sealed class Contact
{
    public string Id { get; set; } = NewId();
    public string First { get; set; } = "";
    public string Last { get; set; } = "";
    public string? Nickname { get; set; }
    public string? Company { get; set; }
    public string? JobTitle { get; set; }

    /// <summary>Marked as a business: shown by its company name, with the person (if any) as the contact there.</summary>
    public bool Business { get; set; }

    public List<Labeled> Phones { get; set; } = [];
    public List<Labeled> Emails { get; set; } = [];
    public List<Labeled> Addresses { get; set; } = [];
    public List<string> Websites { get; set; } = [];

    /// <summary>Birthday. A year before 1900 means the year isn't known (see Dates.NoYear).</summary>
    public DateTime? Birthday { get; set; }
    public DateTime? Anniversary { get; set; }
    public List<Relation> Related { get; set; } = [];

    /// <summary>Ids of the (non-smart) groups this contact is in.</summary>
    public List<string> Groups { get; set; } = [];
    public string Notes { get; set; } = "";
    public bool Favorite { get; set; }

    /// <summary>A small square JPEG photo, base64. Null for initials.</summary>
    public string? Photo { get; set; }

    /// <summary>Where the contact lives: "On this PC", or "ContactHawk Server" once it has synced.</summary>
    public string AddressBook { get; set; } = Models.AddressBooks.ThisPc;

    public DateTime Created { get; set; } = DateTime.Now;
    public DateTime Modified { get; set; } = DateTime.Now;

    /// <summary>Set when moved to the Trash; cleared after 30 days.</summary>
    public DateTime? Deleted { get; set; }

    // ----- Sync with ContactHawk Server -----

    /// <summary>The server's revision of this contact when it last synced; 0 if it never has.</summary>
    public long ServerRev { get; set; }

    /// <summary>True when there are changes the server hasn't had yet.</summary>
    public bool Dirty { get; set; } = true;

    /// <summary>The ContactHawk Server address book this contact syncs to; null keeps it on this PC only.</summary>
    public string? BookId { get; set; }

    /// <summary>The server address book it was in when it last synced (so moving it removes it from the old one).</summary>
    public string? SyncedBook { get; set; }

    public static string NewId() => Guid.NewGuid().ToString("N")[..12];

    // ----- Derived -----

    /// <summary>"Maya Chen" (or "Chen, Maya" when names are shown last-first), or the company for a business.</summary>
    [JsonIgnore]
    public string Name
    {
        get
        {
            if (IsBusiness && !string.IsNullOrWhiteSpace(Company)) return Company!;
            string n = NameFormat.LastFirst && First.Length > 0 && Last.Length > 0 ? $"{Last}, {First}" : $"{First} {Last}".Trim();
            return n.Length > 0 ? n : string.IsNullOrWhiteSpace(Company) ? "(no name)" : Company!;
        }
    }

    /// <summary>"Maya Chen" always first-last, or the company for a business (for matching related people and exports).</summary>
    [JsonIgnore]
    public string FullName
    {
        get
        {
            if (Business && !string.IsNullOrWhiteSpace(Company)) return Company!;
            var n = PersonName;
            return n.Length > 0 ? n : Company ?? "";
        }
    }

    /// <summary>The person's own name (first and last), even for a business.</summary>
    [JsonIgnore]
    public string PersonName => $"{First} {Last}".Trim();

    /// <summary>Sorting and the A–Z letters follow the "Sort by" setting.</summary>
    [JsonIgnore]
    public string SortKey => IsBusiness && !string.IsNullOrWhiteSpace(Company) ? Company! : NameFormat.SortBy switch
    {
        "first" => (First.Length > 0 ? First + " " + Last : FullName).Trim(),
        "company" => ((Company ?? "") + " " + Last + " " + First).Trim() is { Length: > 0 } s ? s : FullName,
        _ => (Last.Length > 0 ? Last + " " + First : FullName).Trim(),
    };

    [JsonIgnore]
    public bool IsBusiness => (Business && !string.IsNullOrWhiteSpace(Company)) || (First.Length == 0 && Last.Length == 0);

    [JsonIgnore]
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
    [JsonIgnore]
    public string Subtitle
    {
        get
        {
            bool job = !string.IsNullOrWhiteSpace(JobTitle), co = !string.IsNullOrWhiteSpace(Company);
            if (IsBusiness && PersonName.Length > 0) return job ? $"{PersonName} · {JobTitle}" : PersonName;
            if (job && co && !IsBusiness) return $"{JobTitle} · {Company}";
            if (co && !IsBusiness) return Company!;
            if (job) return JobTitle!;
            if (Emails.Count > 0) return Emails[0].Value;
            if (Phones.Count > 0) return Phones[0].Value;
            return GroupNames.FirstOrDefault() ?? "Contact";
        }
    }

    [JsonIgnore]
    public IEnumerable<string> GroupNames => Groups.Select(Models.Groups.Title);

    /// <summary>Avatar color, picked from the id so a contact always gets the same one.</summary>
    [JsonIgnore]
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

    [JsonIgnore]
    public string? PrimaryPhone => Phones.FirstOrDefault(p => p.Label == "Mobile")?.Value ?? Phones.FirstOrDefault()?.Value;
    [JsonIgnore]
    public string? PrimaryEmail => Emails.FirstOrDefault()?.Value;

    /// <summary>Search matches names, nickname, company, job, phones (digits too), emails, addresses, groups and notes.</summary>
    public bool Matches(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var hay = string.Join("\n", new[] { FullName, PersonName, Nickname, Company, JobTitle, Notes }
            .Concat(Emails.Select(e => e.Value)).Concat(Addresses.Select(a => a.Value)).Concat(Websites)
            .Concat(Phones.Select(p => p.Value)).Concat(GroupNames).Concat(Related.Select(r => r.Name))
            .Where(s => !string.IsNullOrEmpty(s)));
        string digits = new(Phones.SelectMany(p => p.Value).Where(char.IsDigit).ToArray());
        return words.All(w =>
            hay.Contains(w, StringComparison.CurrentCultureIgnoreCase) ||
            (w.All(c => char.IsDigit(c) || c is '-' or '(' or ')' or '.' or '+') && w.Count(char.IsDigit) >= 3 &&
             digits.Contains(new string(w.Where(char.IsDigit).ToArray()))));
    }

    /// <summary>A deep copy (the editor works on one, so Cancel leaves the contact alone).</summary>
    public Contact Clone()
    {
        var c = (Contact)MemberwiseClone();
        c.Phones = [.. Phones];
        c.Emails = [.. Emails];
        c.Addresses = [.. Addresses];
        c.Websites = [.. Websites];
        c.Related = [.. Related];
        c.Groups = [.. Groups];
        return c;
    }

    /// <summary>Copies everything the person can edit from <paramref name="other"/>.</summary>
    public void CopyFrom(Contact other)
    {
        First = other.First; Last = other.Last; Nickname = other.Nickname; Company = other.Company; JobTitle = other.JobTitle; Business = other.Business;
        Phones = [.. other.Phones]; Emails = [.. other.Emails]; Addresses = [.. other.Addresses]; Websites = [.. other.Websites];
        Birthday = other.Birthday; Anniversary = other.Anniversary; Related = [.. other.Related];
        Groups = [.. other.Groups]; Notes = other.Notes; Favorite = other.Favorite; Photo = other.Photo;
    }
}

/// <summary>How names are shown and sorted (from Settings).</summary>
public static class NameFormat
{
    /// <summary>"Chen, Maya" instead of "Maya Chen".</summary>
    public static bool LastFirst { get; set; }

    /// <summary>"last", "first" or "company".</summary>
    public static string SortBy { get; set; } = "last";
}

/// <summary>Where contacts are kept.</summary>
public static class AddressBooks
{
    public const string ThisPc = "On this PC";
    public const string Server = "ContactHawk Server";
}

/// <summary>A group of contacts: one you fill yourself, or a smart group that fills itself from a rule.</summary>
public sealed class ContactGroup
{
    public string Id { get; set; } = Contact.NewId();
    public string Name { get; set; } = "";
    /// <summary>Icon glyph (from <see cref="Ic"/>).</summary>
    public string Glyph { get; set; } = Ic.People;
    public string Color { get; set; } = "#5A48D8";
    /// <summary>For smart groups: which detail to look at (see <see cref="SmartFields"/>).</summary>
    public string? RuleField { get; set; }
    public string? RuleValue { get; set; }
    public DateTime Modified { get; set; } = DateTime.Now;
    public long ServerRev { get; set; }
    public bool Dirty { get; set; } = true;
    public bool Deleted { get; set; }

    [JsonIgnore]
    public bool IsSmart => !string.IsNullOrEmpty(RuleField);

    /// <summary>The smart-group rules people can pick: key, label, and a hint for the value box ("" = no value).</summary>
    public static readonly (string Key, string Label, string Hint)[] SmartFields =
    [
        ("company", "Company contains", "Harborline"),
        ("job", "Job title contains", "Manager"),
        ("address", "Address contains (town, street, ZIP)", "Lakeview"),
        ("email", "Email address contains", "@example.com"),
        ("notes", "Notes contain", "carpool"),
        ("birthday-month", "Birthday is in", "March"),
        ("this-month", "Has a birthday or anniversary this month", ""),
        ("no-way", "Has no phone and no email", ""),
    ];

    public bool Matches(Contact c)
    {
        if (!IsSmart) return c.Groups.Contains(Id);
        string v = RuleValue?.Trim() ?? "";
        bool Has(string? s) => v.Length > 0 && s != null && s.Contains(v, StringComparison.CurrentCultureIgnoreCase);
        return RuleField switch
        {
            "company" => Has(c.Company),
            "job" => Has(c.JobTitle),
            "address" => c.Addresses.Any(a => Has(a.Value)),
            "email" => c.Emails.Any(e => Has(e.Value)),
            "notes" => Has(c.Notes),
            "birthday-month" => c.Birthday is DateTime b && MonthNumber(v) == b.Month,
            "this-month" => c.Birthday?.Month == DateTime.Today.Month || c.Anniversary?.Month == DateTime.Today.Month,
            "no-way" => c.Phones.Count == 0 && c.Emails.Count == 0,
            _ => false,
        };
    }

    /// <summary>"March", "mar" or "3" → 3; 0 if it isn't a month.</summary>
    public static int MonthNumber(string text)
    {
        text = text.Trim();
        if (int.TryParse(text, out int n) && n is >= 1 and <= 12) return n;
        for (int m = 1; m <= 12; m++)
        {
            string name = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(m);
            if (text.Length >= 3 && name.StartsWith(text, StringComparison.CurrentCultureIgnoreCase)) return m;
        }
        return 0;
    }

    /// <summary>"Company contains “Harborline”".</summary>
    [JsonIgnore]
    public string RuleText
    {
        get
        {
            if (!IsSmart) return "";
            var f = SmartFields.FirstOrDefault(x => x.Key == RuleField);
            if (f.Label == null) return "";
            return f.Hint.Length == 0 ? f.Label : $"{f.Label} “{RuleValue}”";
        }
    }

    /// <summary>Colors and icons offered in the group editor.</summary>
    public static readonly string[] Colors = ["#5A48D8", "#E8654F", "#1F8A70", "#D2477A", "#2D7DD2", "#C77A12", "#7B4FC9", "#3A8F4B", "#5F6B7A"];

    public static readonly string[] Glyphs =
        [Ic.People, Ic.HomePerson, Ic.PersonHeart, Ic.Briefcase, Ic.Home, Ic.Community, Ic.Building, Ic.Star, Ic.Heart, Ic.Cake, Ic.Globe, Ic.Tag];
}

/// <summary>The groups in the sidebar: "all" and "favorites" are built in; the rest are the address book's own.</summary>
public static class Groups
{
    public sealed record GroupInfo(string Key, string Title, string Glyph, ContactGroup? Group = null);

    /// <summary>The address book's groups; set by AddressBook when it loads.</summary>
    public static Func<IReadOnlyList<ContactGroup>> Source { get; set; } = () => [];

    public static IReadOnlyList<GroupInfo> All
    {
        get
        {
            var list = new List<GroupInfo> { new("all", "All contacts", Ic.People), new("favorites", "Favorites", Ic.Star), new("businesses", "Businesses", Ic.Building) };
            list.AddRange(Source().Where(g => !g.Deleted).OrderBy(g => g.IsSmart).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(g => new GroupInfo(g.Id, g.Name, g.Glyph, g)));
            return list;
        }
    }

    public static IEnumerable<string> Keys => All.Select(g => g.Key);

    public static ContactGroup? Find(string key) => Source().FirstOrDefault(g => g.Id == key && !g.Deleted);

    public static string Title(string key) => key switch
    {
        "all" => "All contacts",
        "favorites" => "Favorites",
        "businesses" => "Businesses",
        _ => Find(key)?.Name ?? key,
    };

    public static string Glyph(string key) => key switch
    {
        "all" => Ic.People,
        "favorites" => Ic.Star,
        "businesses" => Ic.Building,
        _ => Find(key)?.Glyph ?? Ic.Tag,
    };

    public static bool Contains(Contact c, string key) => key switch
    {
        "all" => true,
        "favorites" => c.Favorite,
        "businesses" => c.IsBusiness,
        _ => Find(key) is ContactGroup g && g.Matches(c),
    };
}
