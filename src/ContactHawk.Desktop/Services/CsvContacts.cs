using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using ContactHawk.Models;

namespace ContactHawk.Services;

/// <summary>
/// CSV files: reads Google Contacts (old and new formats), Outlook, and most other apps' CSV by matching column names,
/// and writes Google- or Outlook-style CSV.
/// </summary>
public static partial class CsvContacts
{
    // ----- CSV basics (RFC 4180) -----

    public static List<List<string>> Parse(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (quoted)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else quoted = false;
                }
                else field.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (ch is '\n' or '\r')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString()); field.Clear();
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                row = [];
            }
            else field.Append(ch);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows;
    }

    private static string Quote(string s) => s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

    private static string Line(IEnumerable<string> fields) => string.Join(",", fields.Select(Quote));

    // ----- Reading -----

    public static List<ImportedContact> ReadFile(string path) => Read(VCard.ReadText(path));

    public static List<ImportedContact> Read(string text)
    {
        var rows = Parse(text);
        if (rows.Count < 2) return [];
        var head = rows[0].Select(h => h.Trim()).ToList();
        int Col(params string[] names)
        {
            foreach (var n in names)
            {
                int i = head.FindIndex(h => h.Equals(n, StringComparison.OrdinalIgnoreCase));
                if (i >= 0) return i;
            }
            return -1;
        }
        int first = Col("Given Name", "First Name"), middle = Col("Additional Name", "Middle Name"), last = Col("Family Name", "Last Name");
        int full = Col("Name", "Display Name", "Full Name");
        int nick = Col("Nickname"), company = Col("Organization 1 - Name", "Organization Name", "Company"), title = Col("Organization 1 - Title", "Organization Title", "Job Title", "Title");
        int notes = Col("Notes", "Note"), birthday = Col("Birthday"), anniversary = Col("Anniversary");
        int groups = Col("Group Membership", "Labels", "Categories");

        var result = new List<ImportedContact>();
        foreach (var r in rows.Skip(1))
        {
            string Get(int i) => i >= 0 && i < r.Count ? r[i].Trim() : "";
            var c = new Contact
            {
                First = string.Join(" ", new[] { Get(first), Get(middle) }.Where(s => s.Length > 0)),
                Last = Get(last),
                Nickname = NullIfEmpty(Get(nick)),
                Company = NullIfEmpty(Get(company)),
                JobTitle = NullIfEmpty(Get(title)),
                Notes = Get(notes),
                Birthday = VCard.ParseDate(Get(birthday)) ?? ParseLoose(Get(birthday)),
                Anniversary = VCard.ParseDate(Get(anniversary)) ?? ParseLoose(Get(anniversary)),
            };
            if (c.First.Length == 0 && c.Last.Length == 0 && Get(full) is { Length: > 0 } fn && fn != c.Company)
            {
                var words = fn.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 1) c.First = words[0];
                else { c.Last = words[^1]; c.First = string.Join(" ", words[..^1]); }
            }

            for (int i = 0; i < head.Count; i++)
            {
                string h = head[i], v = Get(i);
                if (v.Length == 0) continue;
                // Google: "Phone 1 - Value" (+ "Phone 1 - Type"/"Label"); several values separated by " ::: "
                var m = NumberedRegex().Match(h);
                if (m.Success && m.Groups["what"].Value.Equals("Value", StringComparison.OrdinalIgnoreCase) || m.Success && m.Groups["what"].Value.Equals("Formatted", StringComparison.OrdinalIgnoreCase))
                {
                    string kind = m.Groups["kind"].Value.ToLowerInvariant(), n = m.Groups["n"].Value;
                    string label = Get(Col($"{m.Groups["kind"].Value} {n} - Type", $"{m.Groups["kind"].Value} {n} - Label")).TrimStart('*', ' ');
                    foreach (var one in v.Split(" ::: ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    {
                        switch (kind)
                        {
                            case "phone": c.Phones.Add(new Labeled(PhoneLabel(label), one)); break;
                            case "e-mail": c.Emails.Add(new Labeled(EmailLabel(label), one)); break;
                            case "address": c.Addresses.Add(new Labeled(AddressLabel(label), one.Replace("\r", ""))); break;
                            case "website": c.Websites.Add(one); break;
                            case "relation": c.Related.Add(new Relation(label.Length > 0 ? Cap(label) : "Other", one)); break;
                        }
                    }
                    continue;
                }
                // Outlook-style columns
                switch (h.ToLowerInvariant())
                {
                    case "mobile phone": case "cell phone": c.Phones.Add(new Labeled("Mobile", v)); break;
                    case "home phone": case "home phone 2": c.Phones.Add(new Labeled("Home", v)); break;
                    case "business phone": case "business phone 2": case "work phone": c.Phones.Add(new Labeled("Work", v)); break;
                    case "primary phone": case "company main phone": c.Phones.Add(new Labeled("Main", v)); break;
                    case "other phone": c.Phones.Add(new Labeled("Other", v)); break;
                    case "business fax": c.Phones.Add(new Labeled("Work fax", v)); break;
                    case "pager": c.Phones.Add(new Labeled("Pager", v)); break;
                    case "e-mail address": case "email address": case "e-mail 2 address": case "e-mail 3 address": case "email": case "e-mail":
                        c.Emails.Add(new Labeled("Personal", v)); break;
                    case "web page": case "personal web page": case "website": c.Websites.Add(v); break;
                    case "spouse": c.Related.Add(new Relation("Spouse", v)); break;
                    case "children": c.Related.Add(new Relation("Child", v)); break;
                    case "manager's name": c.Related.Add(new Relation("Manager", v)); break;
                    case "assistant's name": c.Related.Add(new Relation("Assistant", v)); break;
                }
            }
            // Outlook addresses come in parts
            foreach (var (prefix, label) in new[] { ("Home", "Home"), ("Business", "Work"), ("Other", "Other") })
            {
                string street = Get(Col($"{prefix} Street")), street2 = Get(Col($"{prefix} Street 2")), city = Get(Col($"{prefix} City")),
                    state = Get(Col($"{prefix} State")), zip = Get(Col($"{prefix} Postal Code")), country = Get(Col($"{prefix} Country/Region", $"{prefix} Country"));
                var lines = new List<string>();
                if (street.Length > 0) lines.Add(street);
                if (street2.Length > 0) lines.Add(street2);
                string cityLine = string.Join(", ", new[] { city, state }.Where(s => s.Length > 0));
                if (zip.Length > 0) cityLine = (cityLine + " " + zip).Trim();
                if (cityLine.Length > 0) lines.Add(cityLine);
                if (country.Length > 0) lines.Add(country);
                if (lines.Count > 0) c.Addresses.Add(new Labeled(label, string.Join("\n", lines)));
            }

            if (c.First.Length == 0 && c.Last.Length == 0 && c.Company == null) continue;
            var groupNames = Get(groups).Split([" ::: ", ";"], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(g => g.TrimStart('*', ' ')).Where(g => g.Length > 0 && g != "myContacts" && !g.StartsWith("System Group", StringComparison.OrdinalIgnoreCase) && g != "starred").ToList();
            if (Get(groups).Contains("starred", StringComparison.OrdinalIgnoreCase)) c.Favorite = true;
            result.Add(new ImportedContact(c, groupNames));
        }
        return result;
    }

    [GeneratedRegex(@"^(?<kind>Phone|E-mail|Address|Website|Relation) (?<n>\d+) - (?<what>\w+)$", RegexOptions.IgnoreCase)]
    private static partial Regex NumberedRegex();

    private static string? NullIfEmpty(string s) => s.Length == 0 ? null : s;
    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant();

    private static DateTime? ParseLoose(string s)
    {
        if (s.Length == 0) return null;
        foreach (var culture in new[] { CultureInfo.CurrentCulture, CultureInfo.InvariantCulture, new CultureInfo("en-US") })
            if (DateTime.TryParse(s, culture, DateTimeStyles.None, out var d) && d.Year >= 1900) return d.Date;
        return null;
    }

    private static string PhoneLabel(string t) => t.ToLowerInvariant() switch
    {
        var x when x.Contains("mobile") || x.Contains("cell") => "Mobile",
        var x when x.Contains("fax") => "Work fax",
        var x when x.Contains("work") || x.Contains("business") => "Work",
        var x when x.Contains("home") => "Home",
        var x when x.Contains("main") => "Main",
        var x when x.Contains("pager") => "Pager",
        _ => "Other",
    };

    private static string EmailLabel(string t) => t.ToLowerInvariant() switch
    {
        var x when x.Contains("work") => "Work",
        var x when x.Contains("home") || x.Contains("personal") => "Personal",
        var x when x.Contains("school") => "School",
        _ => "Other",
    };

    private static string AddressLabel(string t) => t.ToLowerInvariant() switch
    {
        var x when x.Contains("work") || x.Contains("business") => "Work",
        var x when x.Contains("home") => "Home",
        _ => "Other",
    };

    // ----- Writing -----

    /// <summary>Google Contacts' CSV (Google, iCloud via conversion, and many other apps import it).</summary>
    public static string WriteGoogle(IEnumerable<Contact> contacts)
    {
        var list = contacts.ToList();
        int phones = Math.Max(1, list.Select(c => c.Phones.Count).DefaultIfEmpty().Max());
        int emails = Math.Max(1, list.Select(c => c.Emails.Count).DefaultIfEmpty().Max());
        int addresses = Math.Max(1, list.Select(c => c.Addresses.Count).DefaultIfEmpty().Max());
        int sites = Math.Max(1, list.Select(c => c.Websites.Count).DefaultIfEmpty().Max());
        int relations = Math.Max(1, list.Select(c => c.Related.Count).DefaultIfEmpty().Max());

        var head = new List<string> { "First Name", "Last Name", "Nickname", "Organization Name", "Organization Title", "Birthday", "Notes", "Labels" };
        for (int i = 1; i <= emails; i++) head.AddRange([$"E-mail {i} - Label", $"E-mail {i} - Value"]);
        for (int i = 1; i <= phones; i++) head.AddRange([$"Phone {i} - Label", $"Phone {i} - Value"]);
        for (int i = 1; i <= addresses; i++) head.AddRange([$"Address {i} - Label", $"Address {i} - Formatted"]);
        for (int i = 1; i <= sites; i++) head.AddRange([$"Website {i} - Label", $"Website {i} - Value"]);
        for (int i = 1; i <= relations; i++) head.AddRange([$"Relation {i} - Label", $"Relation {i} - Value"]);
        var sb = new StringBuilder();
        sb.Append(Line(head)).Append("\r\n");
        foreach (var c in list)
        {
            var labels = c.Groups.Select(Groups.Find).Where(g => g != null).Select(g => g!.Name).ToList();
            labels.Add("myContacts");
            if (c.Favorite) labels.Add("starred");
            var row = new List<string>
            {
                c.First, c.Last, c.Nickname ?? "", c.Company ?? "", c.JobTitle ?? "",
                c.Birthday is DateTime b ? (Dates.HasYear(b) ? $"{b:yyyy-MM-dd}" : $"--{b:MM-dd}") : "",
                c.Notes, string.Join(" ::: ", labels),
            };
            void Pairs<T>(List<T> items, int count, Func<T, string> label, Func<T, string> value)
            {
                for (int i = 0; i < count; i++)
                {
                    row.Add(i < items.Count ? label(items[i]) : "");
                    row.Add(i < items.Count ? value(items[i]) : "");
                }
            }
            Pairs(c.Emails, emails, e => e.Label == "Personal" ? "Home" : e.Label, e => e.Value);
            Pairs(c.Phones, phones, p => p.Label, p => p.Value);
            Pairs(c.Addresses, addresses, a => a.Label, a => a.Value);
            Pairs(c.Websites, sites, _ => "", w => w);
            Pairs(c.Related, relations, r => r.Label, r => r.Name);
            sb.Append(Line(row)).Append("\r\n");
        }
        return sb.ToString();
    }

    /// <summary>Outlook's CSV (Outlook on Windows and Outlook.com import this).</summary>
    public static string WriteOutlook(IEnumerable<Contact> contacts)
    {
        var head = new[]
        {
            "First Name", "Last Name", "Nickname", "Company", "Job Title", "Birthday", "Anniversary", "Notes", "Categories",
            "E-mail Address", "E-mail 2 Address", "E-mail 3 Address", "Mobile Phone", "Home Phone", "Business Phone", "Other Phone",
            "Home Street", "Home City", "Home State", "Home Postal Code", "Home Country/Region",
            "Business Street", "Business City", "Business State", "Business Postal Code", "Business Country/Region",
            "Web Page", "Spouse",
        };
        var sb = new StringBuilder();
        sb.Append(Line(head)).Append("\r\n");
        foreach (var c in contacts)
        {
            string Phone(string label) => c.Phones.FirstOrDefault(p => p.Label == label)?.Value ?? "";
            var others = c.Phones.Where(p => p.Label is not ("Mobile" or "Home" or "Work")).Select(p => p.Value);
            var home = c.Addresses.FirstOrDefault(a => a.Label != "Work");
            var work = c.Addresses.FirstOrDefault(a => a.Label == "Work");
            var (hs, hc, hr, hp, hco) = home != null ? VCard.SplitAddress(home.Value) : ("", "", "", "", "");
            var (ws, wc, wr, wp, wco) = work != null ? VCard.SplitAddress(work.Value) : ("", "", "", "", "");
            string Date(DateTime? d) => d is DateTime x && Dates.HasYear(x) ? x.ToString("M/d/yyyy", CultureInfo.InvariantCulture) : "";
            var row = new[]
            {
                c.First, c.Last, c.Nickname ?? "", c.Company ?? "", c.JobTitle ?? "", Date(c.Birthday), Date(c.Anniversary), c.Notes,
                string.Join(";", c.Groups.Select(Groups.Find).Where(g => g != null).Select(g => g!.Name)),
                c.Emails.ElementAtOrDefault(0)?.Value ?? "", c.Emails.ElementAtOrDefault(1)?.Value ?? "", c.Emails.ElementAtOrDefault(2)?.Value ?? "",
                Phone("Mobile"), Phone("Home"), Phone("Work"), string.Join("; ", others),
                hs, hc, hr, hp, hco, ws, wc, wr, wp, wco,
                c.Websites.FirstOrDefault() ?? "", c.Related.FirstOrDefault(r => r.Label is "Spouse" or "Partner")?.Name ?? "",
            };
            sb.Append(Line(row)).Append("\r\n");
        }
        return sb.ToString();
    }
}
