namespace ContactHawk.Services;

/// <summary>Tidies phone numbers into one consistent style: (614) 555-0130 for North American numbers at home,
/// +44 20 7946 0958-style international numbers for everything else. Extensions are kept.</summary>
public static class PhoneFormat
{
    public sealed record Country(string Code, string Name);

    public static readonly Country[] Countries =
    [
        new("1", "United States / Canada"), new("44", "United Kingdom"), new("61", "Australia"), new("64", "New Zealand"),
        new("353", "Ireland"), new("49", "Germany"), new("33", "France"), new("34", "Spain"), new("39", "Italy"),
        new("31", "Netherlands"), new("52", "Mexico"), new("55", "Brazil"), new("91", "India"), new("81", "Japan"),
        new("82", "South Korea"), new("63", "Philippines"), new("27", "South Africa"),
    ];

    /// <summary>Just the digits (and a leading + if it had one), without any extension.</summary>
    public static string Digits(string number)
    {
        var (main, _) = SplitExtension(number);
        string d = new(main.Where(char.IsDigit).ToArray());
        return main.TrimStart().StartsWith('+') ? "+" + d : d;
    }

    /// <summary>True when two numbers are the same number written differently.</summary>
    public static bool Same(string a, string b, string country = "1")
    {
        string x = Canonical(a, country), y = Canonical(b, country);
        return x.Length >= 7 && x == y;
    }

    /// <summary>+16145550130-style: country code included, so numbers compare equal however they were typed.</summary>
    public static string Canonical(string number, string country = "1")
    {
        string d = Digits(number);
        if (d.StartsWith('+')) return d;
        if (d.StartsWith("011")) return "+" + d[3..];
        if (d.StartsWith("00")) return "+" + d[2..];
        if (country == "1" && d.Length == 11 && d[0] == '1') return "+" + d;
        if (country != "1" && d.StartsWith('0')) d = d[1..];
        return "+" + country + d;
    }

    /// <summary>The tidy form of a number, or the number unchanged if it doesn't look like a phone number.</summary>
    public static string Tidy(string number, string country = "1")
    {
        var (main, ext) = SplitExtension(number);
        string d = new(main.Where(char.IsDigit).ToArray());
        if (d.Length < 7) return number.Trim();
        string canon = Canonical(main, country);
        string tidy;
        if (canon.StartsWith("+1") && canon.Length == 12)
        {
            string n = canon[2..];
            tidy = country == "1" ? $"({n[..3]}) {n[3..6]}-{n[6..]}" : $"+1 {n[..3]} {n[3..6]} {n[6..]}";
        }
        else
        {
            string cc = Countries.Select(c => c.Code).OrderByDescending(c => c.Length).FirstOrDefault(c => canon[1..].StartsWith(c)) ?? canon.Substring(1, Math.Min(2, canon.Length - 1));
            string rest = canon[(1 + cc.Length)..];
            if (cc == country)
            {
                // At home: a leading 0 and groups of digits
                tidy = "0" + Group(rest);
            }
            else tidy = $"+{cc} {Group(rest)}";
        }
        return ext.Length > 0 ? $"{tidy} ext. {ext}" : tidy;
    }

    private static string Group(string digits)
    {
        if (digits.Length <= 4) return digits;
        // 2-4-4 for 10 digits, 4-3-3 otherwise: readable for most countries
        if (digits.Length == 10) return $"{digits[..2]} {digits[2..6]} {digits[6..]}";
        var parts = new List<string>();
        int i = 0;
        int first = digits.Length % 3 == 1 ? 4 : digits.Length % 3 == 2 ? 2 : 3;
        parts.Add(digits[..first]);
        i = first;
        while (i < digits.Length) { parts.Add(digits.Substring(i, Math.Min(3, digits.Length - i))); i += 3; }
        return string.Join(' ', parts);
    }

    private static (string Main, string Ext) SplitExtension(string number)
    {
        string lower = number.ToLowerInvariant();
        foreach (var marker in new[] { " ext. ", " ext.", " ext ", "ext.", "ext", " x", "#" })
        {
            int i = lower.LastIndexOf(marker, StringComparison.Ordinal);
            if (i > 0)
            {
                string ext = new(number[(i + marker.Length)..].Where(char.IsDigit).ToArray());
                if (ext.Length is > 0 and <= 6) return (number[..i], ext);
            }
        }
        return (number, "");
    }
}
