using ContactHawk.Models;

namespace ContactHawk.Services;

/// <summary>Finds people who are in the address book twice, merges contacts, tidies phone numbers and finds details
/// worth checking.</summary>
public static class Cleanup
{
    /// <summary>"maya chen" for comparing names (case, spaces and accents ignored).</summary>
    public static string NameKey(Contact c)
    {
        string s = (c.IsBusiness ? c.Company ?? "" : $"{c.First} {c.Last}").Normalize(System.Text.NormalizationForm.FormD);
        var chars = s.Where(ch => char.IsLetterOrDigit(ch) || ch == ' ').Select(char.ToLowerInvariant);
        return string.Join(' ', new string(chars.ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>True when two names could be the same person: equal, or the same last name and one first name starting
    /// the other ("Chris" / "Christopher", "J" / "Jen"), or one of them has no person's name.</summary>
    private static bool NamesFit(Contact a, Contact b)
    {
        if (a.IsBusiness || b.IsBusiness) return true;
        if (NameKey(a) == NameKey(b)) return true;
        string la = a.Last.ToLowerInvariant(), lb = b.Last.ToLowerInvariant();
        if (la.Length > 0 && lb.Length > 0 && la != lb) return false;
        string fa = a.First.ToLowerInvariant(), fb = b.First.ToLowerInvariant();
        return fa.Length > 0 && fb.Length > 0 && (fa.StartsWith(fb) || fb.StartsWith(fa));
    }

    /// <summary>Why two contacts look like the same person, or null if they don't.</summary>
    public static string? Reason(Contact a, Contact b, string country = "1")
    {
        if (NameKey(a).Length > 0 && NameKey(a) == NameKey(b)) return "Same name";
        if (!NamesFit(a, b)) return null;
        if (a.Emails.Any(x => b.Emails.Any(y => x.Value.Trim().Equals(y.Value.Trim(), StringComparison.OrdinalIgnoreCase)))) return "Same email address";
        if (a.Phones.Any(x => b.Phones.Any(y => PhoneFormat.Same(x.Value, y.Value, country)))) return "Same phone number";
        return null;
    }

    /// <summary>Sets of contacts that look like the same person, biggest first.</summary>
    public static List<List<Contact>> FindDuplicates(IReadOnlyList<Contact> contacts, string country = "1")
    {
        int n = contacts.Count;
        var parent = Enumerable.Range(0, n).ToArray();
        int Root(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }

        // Only compare contacts that share a name, an email or a phone number (fast even for big address books).
        var buckets = new Dictionary<string, List<int>>();
        void Put(string key, int i)
        {
            if (key.Length < 3) return;
            if (!buckets.TryGetValue(key, out var l)) buckets[key] = l = [];
            if (!l.Contains(i)) l.Add(i);
        }
        for (int i = 0; i < n; i++)
        {
            var c = contacts[i];
            Put("n:" + NameKey(c), i);
            foreach (var e in c.Emails) Put("e:" + e.Value.Trim().ToLowerInvariant(), i);
            foreach (var p in c.Phones) { string k = PhoneFormat.Canonical(p.Value, country); if (k.Length >= 8) Put("p:" + k, i); }
        }
        foreach (var list in buckets.Values.Where(l => l.Count > 1))
            for (int x = 0; x < list.Count; x++)
                for (int y = x + 1; y < list.Count; y++)
                    if (Reason(contacts[list[x]], contacts[list[y]], country) != null) parent[Root(list[x])] = Root(list[y]);

        return Enumerable.Range(0, n).GroupBy(Root).Where(g => g.Count() > 1)
            .Select(g => g.Select(i => contacts[i]).OrderByDescending(Richness).ToList())
            .OrderByDescending(g => g.Count).ThenBy(g => g[0].SortKey, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>How many details a contact has (the richest one is kept when merging).</summary>
    public static int Richness(Contact c) =>
        c.Phones.Count + c.Emails.Count + c.Addresses.Count + c.Websites.Count + c.Related.Count + (c.Birthday != null ? 1 : 0) +
        (c.Anniversary != null ? 1 : 0) + (c.Photo != null ? 2 : 0) + (c.Notes.Length > 0 ? 1 : 0) + (c.Company != null ? 1 : 0) + (c.JobTitle != null ? 1 : 0);

    /// <summary>Copies everything <paramref name="from"/> has that <paramref name="into"/> doesn't (no detail is lost).
    /// Doesn't save or remove anything.</summary>
    public static void MergeInto(Contact into, Contact from, string country = "1")
    {
        if (into.First.Length == 0) into.First = from.First;
        if (into.Last.Length == 0) into.Last = from.Last;
        into.Nickname ??= from.Nickname;
        into.Company ??= from.Company;
        into.JobTitle ??= from.JobTitle;
        foreach (var p in from.Phones.Where(p => !into.Phones.Any(x => PhoneFormat.Same(x.Value, p.Value, country) || x.Value == p.Value)).ToList()) into.Phones.Add(p);
        foreach (var e in from.Emails.Where(e => !into.Emails.Any(x => x.Value.Equals(e.Value, StringComparison.OrdinalIgnoreCase))).ToList()) into.Emails.Add(e);
        foreach (var a in from.Addresses.Where(a => !into.Addresses.Any(x => Squash(x.Value) == Squash(a.Value))).ToList()) into.Addresses.Add(a);
        foreach (var w in from.Websites.Where(w => !into.Websites.Any(x => x.TrimEnd('/').Equals(w.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))).ToList()) into.Websites.Add(w);
        foreach (var r in from.Related.Where(r => !into.Related.Any(x => x.Name.Equals(r.Name, StringComparison.CurrentCultureIgnoreCase))).ToList()) into.Related.Add(r);
        foreach (var g in from.Groups.Where(g => !into.Groups.Contains(g)).ToList()) into.Groups.Add(g);
        if (into.Birthday == null || (!Dates.HasYear(into.Birthday.Value) && from.Birthday is DateTime fb && Dates.HasYear(fb) && fb.Month == into.Birthday.Value.Month && fb.Day == into.Birthday.Value.Day))
            into.Birthday = from.Birthday ?? into.Birthday;
        into.Anniversary ??= from.Anniversary;
        into.Photo ??= from.Photo;
        into.Favorite |= from.Favorite;
        if (from.Notes.Length > 0 && !into.Notes.Contains(from.Notes, StringComparison.CurrentCulture))
            into.Notes = into.Notes.Length > 0 ? into.Notes + "\n\n" + from.Notes : from.Notes;
        if (from.Created < into.Created) into.Created = from.Created;
    }

    private static string Squash(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>Merges the others into the first one and moves the others to the Trash (so the merge can be undone).</summary>
    public static Contact Merge(IReadOnlyList<Contact> group, string country = "1")
    {
        var keep = group[0];
        foreach (var other in group.Skip(1)) MergeInto(keep, other, country);
        AddressBook.Commit(keep);
        AddressBook.MoveToTrash([.. group.Skip(1)]);
        return keep;
    }

    /// <summary>Numbers that would look different after tidying: (contact, index, old, new).</summary>
    public static List<(Contact Contact, int Index, string Old, string New)> UntidyNumbers(IEnumerable<Contact> contacts, string country)
    {
        var list = new List<(Contact, int, string, string)>();
        foreach (var c in contacts)
            for (int i = 0; i < c.Phones.Count; i++)
            {
                string tidy = PhoneFormat.Tidy(c.Phones[i].Value, country);
                if (tidy != c.Phones[i].Value) list.Add((c, i, c.Phones[i].Value, tidy));
            }
        return list;
    }

    /// <summary>Tidies every number in the list, with one save. Returns how many changed.</summary>
    public static int TidyNumbers(IEnumerable<Contact> contacts, string country)
    {
        var changes = UntidyNumbers(contacts, country);
        foreach (var (c, i, _, tidy) in changes) c.Phones[i] = c.Phones[i] with { Value = tidy };
        if (changes.Count > 0) AddressBook.Commit([.. changes.Select(x => x.Contact).Distinct()]);
        return changes.Count;
    }

    /// <summary>People with no phone number and no email address.</summary>
    public static List<Contact> NoWayToReach(IEnumerable<Contact> contacts) => contacts.Where(c => c.Phones.Count == 0 && c.Emails.Count == 0).ToList();

    /// <summary>People nobody has changed in this many years (their details may be out of date).</summary>
    public static List<Contact> NotUpdated(IEnumerable<Contact> contacts, int years = 3) =>
        contacts.Where(c => c.Modified < DateTime.Now.AddYears(-years)).OrderBy(c => c.Modified).ToList();
}
