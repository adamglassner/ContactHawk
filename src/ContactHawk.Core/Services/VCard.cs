using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using ContactHawk.Models;

namespace ContactHawk.Services;

/// <summary>A contact read from a file, with the group names it listed (vCard CATEGORIES, Google labels).</summary>
public sealed record ImportedContact(Contact Contact, List<string> GroupNames);

/// <summary>
/// vCard (.vcf) files: reads 2.1, 3.0 and 4.0 (including the quirks of Apple, Google, Outlook and Android exports:
/// quoted-printable, folded lines, item groups, X-ABLabel, omitted birth years) and writes 3.0, which every app reads.
/// </summary>
public static partial class VCard
{
    /// <summary>Turns a vCard photo into the stored form. The app sets this to make a 256×256 JPEG; by default
    /// (the server) the picture is kept as it is.</summary>
    public static Func<byte[], string?> PhotoDecoder { get; set; } = bytes => Convert.ToBase64String(bytes);

    // ----- Reading -----

    public static List<ImportedContact> Read(string text)
    {
        var result = new List<ImportedContact>();
        List<(string Group, string Name, Dictionary<string, List<string>> Params, string Value)>? props = null;
        foreach (var line in Unfold(text))
        {
            if (line.Length == 0) continue;
            var p = ParseLine(line);
            if (p == null) continue;
            if (p.Value.Name == "BEGIN" && p.Value.Value.Equals("VCARD", StringComparison.OrdinalIgnoreCase)) { props = []; continue; }
            if (p.Value.Name == "END" && p.Value.Value.Equals("VCARD", StringComparison.OrdinalIgnoreCase))
            {
                if (props != null && Build(props) is ImportedContact c) result.Add(c);
                props = null;
                continue;
            }
            props?.Add(p.Value);
        }
        return result;
    }

    /// <summary>Joins folded lines (and quoted-printable soft line breaks).</summary>
    private static IEnumerable<string> Unfold(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var sb = new StringBuilder();
        bool qpSoft = false;
        foreach (var raw in lines)
        {
            if (sb.Length > 0 && (qpSoft || raw.StartsWith(' ') || raw.StartsWith('\t')))
            {
                sb.Append(qpSoft ? raw : raw[1..]);
            }
            else
            {
                if (sb.Length > 0) yield return sb.ToString();
                sb.Clear();
                sb.Append(raw);
            }
            string s = sb.ToString();
            qpSoft = s.Contains("QUOTED-PRINTABLE", StringComparison.OrdinalIgnoreCase) && s.EndsWith('=');
            if (qpSoft) sb.Length--;
        }
        if (sb.Length > 0) yield return sb.ToString();
    }

    private static (string Group, string Name, Dictionary<string, List<string>> Params, string Value)? ParseLine(string line)
    {
        // The name and parameters end at the first colon that isn't inside quotes.
        int colon = -1;
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') quoted = !quoted;
            else if (line[i] == ':' && !quoted) { colon = i; break; }
        }
        if (colon <= 0) return null;
        string head = line[..colon], value = line[(colon + 1)..];
        var parts = SplitUnquoted(head, ';');
        string name = parts[0].Trim();
        string group = "";
        int dot = name.IndexOf('.');
        if (dot > 0) { group = name[..dot]; name = name[(dot + 1)..]; }
        var ps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in parts.Skip(1))
        {
            int eq = part.IndexOf('=');
            string key = eq < 0 ? "TYPE" : part[..eq].Trim();
            string val = eq < 0 ? part.Trim() : part[(eq + 1)..].Trim().Trim('"');
            if (!ps.TryGetValue(key, out var list)) ps[key] = list = [];
            list.AddRange(val.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }
        if (Has(ps, "ENCODING", "QUOTED-PRINTABLE"))
        {
            var cs = ps.TryGetValue("CHARSET", out var c) && c.Count > 0 ? c[0] : "UTF-8";
            value = DecodeQuotedPrintable(value, cs);
        }
        return (group, name.ToUpperInvariant(), ps, value);
    }

    private static List<string> SplitUnquoted(string s, char sep)
    {
        var list = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        foreach (char ch in s)
        {
            if (ch == '"') quoted = !quoted;
            if (ch == sep && !quoted) { list.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        list.Add(sb.ToString());
        return list;
    }

    private static bool Has(Dictionary<string, List<string>> ps, string key, string value) =>
        ps.TryGetValue(key, out var l) && l.Any(v => v.Equals(value, StringComparison.OrdinalIgnoreCase));

    private static string DecodeQuotedPrintable(string s, string charset)
    {
        var bytes = new List<byte>();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '=' && i + 2 < s.Length && Uri.IsHexDigit(s[i + 1]) && Uri.IsHexDigit(s[i + 2]))
            {
                bytes.Add(Convert.ToByte(s.Substring(i + 1, 2), 16));
                i += 2;
            }
            else bytes.AddRange(Encoding.UTF8.GetBytes(s[i].ToString()));
        }
        Encoding enc;
        try { enc = Encoding.GetEncoding(charset); } catch { enc = Encoding.UTF8; }
        return enc.GetString(bytes.ToArray());
    }

    /// <summary>Splits on unescaped separators, then unescapes \n \, \; \\.</summary>
    private static List<string> Components(string value, char sep = ';')
    {
        var list = new List<string>();
        var sb = new StringBuilder();
        for (int i = 0; i < value.Length; i++)
        {
            char ch = value[i];
            if (ch == '\\' && i + 1 < value.Length)
            {
                char n = value[++i];
                sb.Append(n is 'n' or 'N' ? '\n' : n);
            }
            else if (ch == sep) { list.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        list.Add(sb.ToString());
        return list;
    }

    private static string Unescape(string value) => string.Join(";", Components(value, '\u0000'));

    private static ImportedContact? Build(List<(string Group, string Name, Dictionary<string, List<string>> Params, string Value)> props)
    {
        var c = new Contact();
        var groups = new List<string>();
        string? fn = null;
        // Apple puts labels on a separate line in the same item group: item1.TEL + item1.X-ABLabel
        var labels = props.Where(p => p.Name == "X-ABLABEL" && p.Group.Length > 0)
            .GroupBy(p => p.Group, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => CleanLabel(Unescape(g.First().Value)), StringComparer.OrdinalIgnoreCase);
        string? Label(string group) => group.Length > 0 && labels.TryGetValue(group, out var l) ? l : null;

        foreach (var (group, name, ps, value) in props)
        {
            switch (name)
            {
                case "N":
                {
                    var n = Components(value);
                    c.Last = n.ElementAtOrDefault(0)?.Trim() ?? "";
                    c.First = string.Join(" ", new[] { n.ElementAtOrDefault(1), n.ElementAtOrDefault(2) }.Where(x => !string.IsNullOrWhiteSpace(x))).Trim();
                    break;
                }
                case "FN": fn = Unescape(value).Trim(); break;
                case "NICKNAME": c.Nickname = NullIfEmpty(Components(value, ',')[0]); break;
                case "ORG": c.Company = NullIfEmpty(Components(value).FirstOrDefault()); break;
                case "TITLE": c.JobTitle = NullIfEmpty(Unescape(value)); break;
                case "NOTE": c.Notes = (c.Notes.Length > 0 ? c.Notes + "\n" : "") + Unescape(value).Trim(); break;
                case "TEL":
                {
                    string number = value.StartsWith("tel:", StringComparison.OrdinalIgnoreCase) ? value[4..] : Unescape(value);
                    if (number.Trim().Length > 0) c.Phones.Add(new Labeled(Label(group) ?? PhoneLabel(ps), number.Trim()));
                    break;
                }
                case "EMAIL":
                {
                    string email = Unescape(value).Trim();
                    if (email.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) email = email[7..];
                    if (email.Length > 0) c.Emails.Add(new Labeled(Label(group) ?? EmailLabel(ps), email));
                    break;
                }
                case "ADR":
                {
                    string text = AddressText(Components(value));
                    if (text.Length > 0) c.Addresses.Add(new Labeled(Label(group) ?? AddressLabel(ps), text));
                    break;
                }
                case "URL":
                {
                    string url = Unescape(value).Trim();
                    if (url.Length > 0) c.Websites.Add(url);
                    break;
                }
                case "BDAY": c.Birthday = ParseDate(value, ps) ?? c.Birthday; break;
                case "ANNIVERSARY":
                case "X-ANNIVERSARY":
                case "X-MS-ANNIVERSARY":
                case "X-EVOLUTION-ANNIVERSARY":
                    c.Anniversary = ParseDate(value, ps) ?? c.Anniversary;
                    break;
                case "X-ABDATE":
                    if ((Label(group) ?? "").Contains("anniversary", StringComparison.OrdinalIgnoreCase)) c.Anniversary = ParseDate(value, ps) ?? c.Anniversary;
                    break;
                case "CATEGORIES":
                    groups.AddRange(Components(value, ',').Select(g => g.Trim()).Where(g => g.Length > 0));
                    break;
                case "RELATED":
                case "X-ABRELATEDNAMES":
                {
                    string who = Unescape(value).Trim();
                    if (who.StartsWith("urn:", StringComparison.OrdinalIgnoreCase) || who.Length == 0) break;
                    string label = Label(group) ?? (ps.TryGetValue("TYPE", out var t) && t.Count > 0 ? Cap(t[0]) : "Other");
                    c.Related.Add(new Relation(label, who));
                    break;
                }
                case "X-SPOUSE":
                case "X-MS-SPOUSE":
                case "X-EVOLUTION-SPOUSE":
                    if (Unescape(value).Trim() is { Length: > 0 } spouse) c.Related.Add(new Relation("Spouse", spouse));
                    break;
                case "PHOTO":
                    c.Photo = ReadPhoto(value, ps) ?? c.Photo;
                    break;
                case "X-ABSHOWAS":
                    if (value.Trim().Equals("COMPANY", StringComparison.OrdinalIgnoreCase)) c.Business = true;
                    break;
                case "X-FAVORITE":
                    c.Favorite = value.Trim() is "1" or "true" or "TRUE";
                    break;
            }
        }
        if (c.First.Length == 0 && c.Last.Length == 0 && fn != null && fn != c.Company)
        {
            // Only a formatted name: split it into first and last
            var words = fn.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 1) c.First = words[0];
            else if (words.Length > 1) { c.Last = words[^1]; c.First = string.Join(" ", words[..^1]); }
        }
        if (c.First.Length == 0 && c.Last.Length == 0 && string.IsNullOrWhiteSpace(c.Company)) return null;
        c.Dirty = true;
        return new ImportedContact(c, groups.Distinct(StringComparer.CurrentCultureIgnoreCase).ToList());
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant();

    /// <summary>"_$!&lt;Mobile&gt;!$_" (Apple) → "Mobile".</summary>
    private static string CleanLabel(string s)
    {
        s = s.Trim();
        if (s.StartsWith("_$!<") && s.EndsWith(">!$_")) s = s[4..^4];
        return s.Length == 0 ? "Other" : Cap(s);
    }

    private static List<string> Types(Dictionary<string, List<string>> ps) =>
        ps.TryGetValue("TYPE", out var t) ? t.Select(x => x.ToUpperInvariant()).ToList() : [];

    private static string PhoneLabel(Dictionary<string, List<string>> ps)
    {
        var t = Types(ps);
        if (t.Contains("CELL") || t.Contains("MOBILE") || t.Contains("IPHONE")) return "Mobile";
        if (t.Contains("FAX")) return t.Contains("HOME") ? "Home fax" : "Work fax";
        if (t.Contains("PAGER")) return "Pager";
        if (t.Contains("MAIN")) return "Main";
        if (t.Contains("WORK")) return "Work";
        if (t.Contains("HOME")) return "Home";
        return "Other";
    }

    private static string EmailLabel(Dictionary<string, List<string>> ps)
    {
        var t = Types(ps);
        if (t.Contains("WORK")) return "Work";
        if (t.Contains("HOME") || t.Contains("PERSONAL")) return "Personal";
        return "Other";
    }

    private static string AddressLabel(Dictionary<string, List<string>> ps)
    {
        var t = Types(ps);
        if (t.Contains("WORK")) return "Work";
        if (t.Contains("HOME")) return "Home";
        return "Other";
    }

    /// <summary>ADR parts (PO box; extended; street; city; region; postal code; country) as address lines.</summary>
    private static string AddressText(List<string> a)
    {
        string Part(int i) => a.ElementAtOrDefault(i)?.Trim() ?? "";
        var lines = new List<string>();
        foreach (var s in new[] { Part(0), Part(1), Part(2) }.Where(s => s.Length > 0)) lines.AddRange(s.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        string city = Part(3), region = Part(4), postal = Part(5), country = Part(6);
        string cityLine = city;
        if (region.Length > 0) cityLine = cityLine.Length > 0 ? $"{cityLine}, {region}" : region;
        if (postal.Length > 0) cityLine = cityLine.Length > 0 ? $"{cityLine} {postal}" : postal;
        if (cityLine.Length > 0) lines.Add(cityLine);
        if (country.Length > 0) lines.Add(country);
        return string.Join("\n", lines);
    }

    /// <summary>20240314, 2024-03-14, --0314, --03-14, 1604-03-14 (Apple's "no year"), 2024-03-14T00:00:00Z.</summary>
    public static DateTime? ParseDate(string value, Dictionary<string, List<string>>? ps = null)
    {
        string v = value.Trim();
        if (v.Length == 0) return null;
        bool omitYear = ps != null && ps.ContainsKey("X-APPLE-OMIT-YEAR");
        int t = v.IndexOf('T');
        if (t > 0) v = v[..t];
        int year, month, day;
        var m = DateRegex().Match(v);
        if (m.Success)
        {
            year = m.Groups["y"].Success ? int.Parse(m.Groups["y"].Value) : Dates.NoYear;
            month = int.Parse(m.Groups["m"].Value);
            day = int.Parse(m.Groups["d"].Value);
        }
        else if (DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            year = parsed.Year; month = parsed.Month; day = parsed.Day;
        }
        else return null;
        if (omitYear || year < 1900) year = Dates.NoYear;
        if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return null;
        return new DateTime(year, month, day);
    }

    [GeneratedRegex(@"^(?:(?<y>\d{4})-?|--)(?<m>\d{2})-?(?<d>\d{2})$")]
    private static partial Regex DateRegex();

    private static string? ReadPhoto(string value, Dictionary<string, List<string>> ps)
    {
        try
        {
            string data = value.Trim();
            if (data.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                int comma = data.IndexOf(',');
                if (comma < 0) return null;
                data = data[(comma + 1)..];
            }
            else if (data.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return null; // links aren't downloaded
            if (data.Length < 100) return null;
            return PhotoDecoder(Convert.FromBase64String(data));
        }
        catch
        {
            return null;
        }
    }

    // ----- Writing -----

    public static string Write(IEnumerable<Contact> contacts)
    {
        var sb = new StringBuilder();
        foreach (var c in contacts) sb.Append(Write(c));
        return sb.ToString();
    }

    public static string Write(Contact c) => Write(c, null);

    /// <summary>One vCard; <paramref name="groupName"/> turns group ids into names (default: this address book's groups).</summary>
    public static string Write(Contact c, Func<string, string?>? groupName)
    {
        groupName ??= id => Groups.Find(id)?.Name;
        var lines = new List<string> { "BEGIN:VCARD", "VERSION:3.0" };
        lines.Add($"N:{Esc(c.Last)};{Esc(c.First)};;;");
        lines.Add($"FN:{Esc(c.FullName)}");
        if (c.IsBusiness) lines.Add("X-ABShowAs:COMPANY");
        if (c.Nickname != null) lines.Add($"NICKNAME:{Esc(c.Nickname)}");
        if (c.Company != null) lines.Add($"ORG:{Esc(c.Company)};");
        if (c.JobTitle != null) lines.Add($"TITLE:{Esc(c.JobTitle)}");
        foreach (var p in c.Phones) lines.Add($"TEL;TYPE={PhoneType(p.Label)}:{Esc(p.Value)}");
        foreach (var e in c.Emails) lines.Add($"EMAIL;TYPE=INTERNET{(e.Label == "Work" ? ",WORK" : e.Label == "Personal" ? ",HOME" : "")}:{Esc(e.Value)}");
        int item = 1;
        foreach (var a in c.Addresses)
        {
            var (street, city, region, postal, country) = SplitAddress(a.Value);
            string type = a.Label == "Work" ? "WORK" : a.Label == "Home" ? "HOME" : "OTHER";
            lines.Add($"item{item}.ADR;TYPE={type}:;;{Esc(street)};{Esc(city)};{Esc(region)};{Esc(postal)};{Esc(country)}");
            lines.Add($"item{item}.X-ABLabel:{Esc(a.Label)}");
            item++;
        }
        foreach (var w in c.Websites) lines.Add($"URL:{Esc(w)}");
        if (c.Birthday is DateTime b)
            lines.Add(Dates.HasYear(b) ? $"BDAY;VALUE=date:{b:yyyy-MM-dd}" : $"BDAY;X-APPLE-OMIT-YEAR=1604:1604-{b:MM-dd}");
        if (c.Anniversary is DateTime an)
        {
            string d = Dates.HasYear(an) ? $"{an:yyyy-MM-dd}" : $"1604-{an:MM-dd}";
            lines.Add($"item{item}.X-ABDATE:{d}");
            lines.Add($"item{item}.X-ABLabel:_$!<Anniversary>!$_");
            lines.Add($"X-ANNIVERSARY:{d}");
            item++;
        }
        foreach (var r in c.Related)
        {
            lines.Add($"item{item}.X-ABRELATEDNAMES:{Esc(r.Name)}");
            lines.Add($"item{item}.X-ABLabel:{Esc(r.Label)}");
            item++;
        }
        var groups = c.Groups.Select(groupName).Where(g => g != null).Select(g => g!).ToList();
        if (groups.Count > 0) lines.Add("CATEGORIES:" + string.Join(",", groups.Select(Esc)));
        if (c.Notes.Length > 0) lines.Add($"NOTE:{Esc(c.Notes)}");
        if (c.Favorite) lines.Add("X-FAVORITE:1");
        if (c.Photo != null) lines.Add($"PHOTO;ENCODING=b;TYPE=JPEG:{c.Photo}");
        lines.Add($"UID:{c.Id}");
        lines.Add($"REV:{c.Modified.ToUniversalTime():yyyyMMdd'T'HHmmss'Z'}");
        lines.Add("END:VCARD");
        var sb = new StringBuilder();
        foreach (var l in lines) sb.Append(Fold(l)).Append("\r\n");
        return sb.ToString();
    }

    private static string PhoneType(string label) => label switch
    {
        "Mobile" => "CELL,VOICE",
        "Home" => "HOME,VOICE",
        "Work" => "WORK,VOICE",
        "Main" => "MAIN",
        "Work fax" => "WORK,FAX",
        "Home fax" => "HOME,FAX",
        "Pager" => "PAGER",
        _ => "VOICE",
    };

    private static string Esc(string s) => s.Replace("\\", "\\\\").Replace("\r\n", "\n").Replace("\n", "\\n").Replace(",", "\\,").Replace(";", "\\;");

    /// <summary>Lines longer than 75 bytes continue on the next line after a space.</summary>
    private static string Fold(string line)
    {
        if (Encoding.UTF8.GetByteCount(line) <= 75) return line;
        var sb = new StringBuilder();
        int count = 0;
        foreach (var ch in line)
        {
            int size = Encoding.UTF8.GetByteCount(ch.ToString());
            if (count + size > 75) { sb.Append("\r\n "); count = 1; }
            sb.Append(ch);
            count += size;
        }
        return sb.ToString();
    }

    /// <summary>Free-text address → street, city, region, postal code and country (best effort; US style).</summary>
    public static (string Street, string City, string Region, string Postal, string Country) SplitAddress(string text)
    {
        var lines = text.Replace("\r", "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        string country = "";
        if (lines.Count > 2 && !lines[^1].Any(char.IsDigit)) { country = lines[^1]; lines.RemoveAt(lines.Count - 1); }
        if (lines.Count >= 2)
        {
            var m = CityLineRegex().Match(lines[^1]);
            if (m.Success)
            {
                lines.RemoveAt(lines.Count - 1);
                return (string.Join("\n", lines), m.Groups["city"].Value.Trim(), m.Groups["region"].Value.Trim(), m.Groups["postal"].Value.Trim(), country);
            }
        }
        return (string.Join("\n", lines), "", "", "", country);
    }

    [GeneratedRegex(@"^(?<city>[^,]+),\s*(?<region>[A-Za-z .]+?)(?:\s+(?<postal>\d[A-Za-z0-9 -]{2,9}))?$")]
    private static partial Regex CityLineRegex();

    /// <summary>Reads a .vcf file, guessing the text encoding (UTF-8 unless it has a byte-order mark).</summary>
    public static List<ImportedContact> ReadFile(string path) => Read(ReadText(path));

    public static string ReadText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        using var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }
}
