using System.IO;
using System.Windows;
using System.Windows.Threading;
using ContactHawk.Models;
using ContactHawk.Views;

namespace ContactHawk.Services;

/// <summary>
/// <c>ContactHawk.exe --self-test &lt;file&gt;</c>: checks the sample address book, birthday and anniversary dates and
/// search, then opens every page and every group in light and dark mode, shows every contact's card, and tries copying,
/// favorites, search, related people and the Birthdays page. Writes PASS/FAIL lines to the file and exits with the
/// number of failures. Used by CI.
/// </summary>
public static class SelfTest
{
    public static string? OutputFile { get; set; }
    public static bool IsRunning => OutputFile != null;

    private static readonly List<string> Lines = [];
    private static int _failures;

    public static void RecordUnhandled(Exception ex) => Fail("unhandled", new Exception(ex.ToString().Replace(Environment.NewLine, " | ")));

    /// <summary>Each line goes to the file straight away, so a hang or crash still leaves a trail in CI.</summary>
    private static void Write(string line)
    {
        Lines.Add(line);
        try { File.AppendAllText(OutputFile!, line + Environment.NewLine); } catch { /* best effort */ }
    }

    private static void Pass(string what) => Write($"PASS  {what}");

    private static void Fail(string what, Exception ex)
    {
        _failures++;
        Write($"FAIL  {what}: {ex.GetType().Name}: {ex.Message}");
    }

    /// <summary>Called at startup: clears the output file and, if the run hangs, writes what it was doing and exits.</summary>
    public static void StartWatchdog()
    {
        try { File.WriteAllText(OutputFile!, ""); } catch { /* best effort */ }
        _watchdog = new System.Threading.Timer(_ =>
        {
            try { File.AppendAllText(OutputFile!, $"FAIL  watchdog: still running after 4 minutes (last step: {_current})" + Environment.NewLine); } catch { }
            Environment.Exit(99);
        }, null, TimeSpan.FromMinutes(4), Timeout.InfiniteTimeSpan);
    }

    private static System.Threading.Timer? _watchdog;
    private static volatile string _current = "starting up";

    private static async Task Check(string what, Func<Task> action)
    {
        _current = what;
        try { await action(); Pass(what); }
        catch (Exception ex) { Fail(what, ex); }
    }

    private static Task Check(string what, Action action) => Check(what, () => { action(); return Task.CompletedTask; });

    private static void Expect(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    public static Task Idle() => Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

    public static async Task<int> RunAsync(MainWindow window)
    {
        Write($"ContactHawk {App.VersionText} self-test, {DateTime.Now:yyyy-MM-dd h:mm tt}");

        await Check("sample address book", () =>
        {
            var all = AddressBook.Contacts;
            Expect(all.Select(c => c.Id).Distinct().Count() == all.Count, "duplicate ids");
            Expect(all.Count >= 25, $"{all.Count} contacts");
            foreach (var g in Groups.All) Expect(AddressBook.Count(g.Key) > 0, $"nobody in {g.Title}");
            foreach (var c in all)
            {
                Expect(c.Name.Length > 0 && c.Subtitle.Length > 0 && c.Initials.Length > 0, $"{c.Id}: name, subtitle or initials missing");
                Expect(c.Groups.Length > 0 && c.Groups.All(g => Groups.Keys.Contains(g) && g is not "all" and not "favorites"), $"{c.Id}: groups");
                Expect(c.Phones.Length + c.Emails.Length > 0, $"{c.Id}: no way to reach them");
                Expect(c.Modified >= c.Created && c.Created <= DateTime.Now, $"{c.Id}: dates");
                foreach (var p in c.Phones) Expect(p.Value.Contains("555-01"), $"{c.Id}: {p.Value} isn't a made-up 555-01xx number");
                foreach (var e in c.Emails) Expect(e.Value.EndsWith("example.com"), $"{c.Id}: {e.Value} isn't an example.com address");
                Ui.Hex(c.Color);
            }
            Expect(all.Any(c => c.IsBusiness) && all.Any(c => c.Birthday?.Year == 1) && all.Any(c => c.Anniversary != null), "a business, a birthday with no year and an anniversary");
            Expect(AddressBook.Find("ace-plumbing")!.Initials == "AS", AddressBook.Find("ace-plumbing")!.Initials);
            Expect(AddressBook.Find("maya-chen")!.Initials == "MC", "initials");
            Expect(AddressBook.InGroup("all").First().SortKey.StartsWith("Ace"), "A-Z order should start with Ace & Sons");
        });

        await Check("birthdays and anniversaries", () =>
        {
            var today = new DateTime(2026, 3, 1);
            Expect(Dates.Next(new DateTime(1989, 3, 14), today) == new DateTime(2026, 3, 14), "next birthday this year");
            Expect(Dates.Next(new DateTime(1990, 1, 19), today) == new DateTime(2027, 1, 19), "next birthday next year");
            Expect(Dates.Next(new DateTime(1990, 3, 1), today) == today, "a birthday today");
            Expect(Dates.Next(new DateTime(2000, 2, 29), new DateTime(2026, 2, 1)) == new DateTime(2026, 2, 28), "Feb 29 in a common year");
            Expect(Dates.Age(new DateTime(1989, 3, 14), today) == 36, "age before the birthday");
            Expect(Dates.Age(new DateTime(1989, 2, 14), today) == 37, "age after the birthday");
            Expect(Dates.Age(new DateTime(1, 5, 5), today) == null, "no year, no age");
            Expect(Dates.Ordinal(1) == "1st" && Dates.Ordinal(12) == "12th" && Dates.Ordinal(22) == "22nd" && Dates.Ordinal(43) == "43rd" && Dates.Ordinal(111) == "111th", "ordinals");
            var up = Dates.Upcoming(AddressBook.Contacts, today: today);
            int expected = AddressBook.Contacts.Count(c => c.Birthday != null) + AddressBook.Contacts.Count(c => c.Anniversary != null);
            Expect(up.Count == expected, $"{up.Count} upcoming, expected {expected}");
            Expect(up.Zip(up.Skip(1)).All(p => p.First.Next <= p.Second.Next), "not in date order");
            var sam = up.First(u => u.Contact.Id == "sam-ellis" && u.Kind == "Birthday");
            Expect(sam.What == "Turns 37" && sam.Next == new DateTime(2026, 3, 14), sam.What);
            var wedding = up.First(u => u.Contact.Id == "sam-ellis" && u.Kind == "Anniversary");
            Expect(wedding.What == "10th anniversary", wedding.What);
            Expect(up.First(u => u.Contact.Id == "dev-patel").What == "Birthday", "no-year birthday text");
        });

        await Check("search", () =>
        {
            var all = AddressBook.Contacts;
            int Find(string q) => all.Count(c => c.Matches(q));
            Expect(Find("harborline") == 4, $"company: {Find("harborline")}");
            Expect(Find("maya") == 1, "first name");
            Expect(Find("555-0130") == 1 && Find("5550130") == 1 && Find("(614) 555-0130") == 1, "phone formats");
            Expect(Find("juniper lane") == 5, $"address: {Find("juniper lane")}");
            Expect(Find("neighbors") == 3, $"group name: {Find("neighbors")}");
            Expect(Find("vegetarian") == 1, "notes");
            Expect(Find("mom") == 1, "nickname");
            Expect(Find("zzzz nothing") == 0, "nothing");
            Expect(Find("") == all.Count, "empty search");
        });

        foreach (var mode in new[] { AppTheme.Light, AppTheme.Dark })
        {
            App.ApplyTheme(mode);
            foreach (var module in ModuleCatalog.All)
                await Check($"{mode}: open {module.Title}", async () =>
                {
                    window.GoTo(module.Key, force: true);
                    await Idle();
                    Expect(window.CurrentPage != null, "no page");
                });

            foreach (var g in Groups.All)
                await Check($"{mode}: Contacts shows {g.Title}", async () =>
                {
                    window.OpenGroup(g.Key);
                    await Idle();
                    var v = window.CurrentPage as ContactsView ?? throw new InvalidOperationException("Contacts page not shown");
                    Expect(v.Shown.Count == AddressBook.Count(g.Key), $"{v.Shown.Count} shown, {AddressBook.Count(g.Key)} in the group");
                    Expect(v.Shown.All(c => Groups.Contains(c, g.Key)), "someone from another group");
                    Expect(v.Selected == v.Shown.FirstOrDefault(), "the first person should be selected");
                });
        }

        await Check("Contacts: every contact's card", async () =>
        {
            window.OpenGroup("all");
            await Idle();
            var v = (ContactsView)window.CurrentPage!;
            foreach (var c in AddressBook.Contacts)
            {
                v.Select(c);
                await Idle();
                Expect(v.Selected == c, $"selected {c.Name}");
                Expect(v.LinkedApps.Contains("TaskHawk"), $"{c.Name}: Bytehawk links");
                Expect(v.LinkedApps.Contains("InboxHawk") == (c.Emails.Length > 0) && v.LinkedApps.Contains("RingHawk") == (c.Phones.Length > 0), $"{c.Name}: linked apps {string.Join(", ", v.LinkedApps)}");
            }
        });

        await Check("Contacts: copy, favorites and related people", async () =>
        {
            var maya = AddressBook.Find("maya-chen")!;
            window.OpenContact(maya);
            await Idle();
            var v = (ContactsView)window.CurrentPage!;
            Expect(v.Selected == maya, "OpenContact");
            Expect(v.HandleCopyShortcut(System.Windows.Input.Key.E) && Copier.LastCopied == "maya.chen@example.com", "copy email");
            Expect(v.HandleCopyShortcut(System.Windows.Input.Key.P) && Copier.LastCopied == "(614) 555-0130", "copy phone");
            int favs = AddressBook.Count("favorites");
            AddressBook.ToggleFavorite(maya);
            Expect(AddressBook.Count("favorites") == favs - 1 && !maya.Favorite, "unfavorite");
            AddressBook.ToggleFavorite(maya);
            Expect(AddressBook.Count("favorites") == favs && maya.Favorite, "favorite again");

            // Opening someone from another group switches to All contacts.
            window.OpenGroup("work");
            await Idle();
            window.OpenContact(AddressBook.Find("linda-ellis")!);
            await Idle();
            v = (ContactsView)window.CurrentPage!;
            Expect(v.Group == "all" && v.Selected?.Id == "linda-ellis", $"group {v.Group}, selected {v.Selected?.Id}");

            // Staying in the group when the person is in it.
            window.OpenGroup("family");
            await Idle();
            window.OpenContact(AddressBook.Find("robert-ellis")!);
            await Idle();
            v = (ContactsView)window.CurrentPage!;
            Expect(v.Group == "family" && v.Selected?.Id == "robert-ellis", $"group {v.Group}, selected {v.Selected?.Id}");
        });

        await Check("Contacts: search box", async () =>
        {
            window.OpenGroup("all");
            await Idle();
            var v = (ContactsView)window.CurrentPage!;
            v.SetSearch("harborline");
            await Idle();
            Expect(v.Shown.Count == 4 && v.Selected != null && v.Shown.Contains(v.Selected), string.Join(", ", v.Shown.Select(c => c.Name)));
            v.SetSearch("zzzz nothing");
            Expect(v.Shown.Count == 0 && v.Selected == null, "no matches");
            v.SetSearch("");
            Expect(v.Shown.Count == AddressBook.Contacts.Count, "clearing the search");
        });

        await Check("Birthdays page lists every date", async () =>
        {
            window.GoTo("birthdays", force: true);
            await Idle();
            var b = window.CurrentPage as BirthdaysView ?? throw new InvalidOperationException("Birthdays not shown");
            int expected = AddressBook.Contacts.Count(c => c.Birthday != null) + AddressBook.Contacts.Count(c => c.Anniversary != null);
            Expect(b.Upcoming.Count == expected, $"{b.Upcoming.Count} of {expected}");
            Expect(b.Upcoming.All(u => u.DaysAway is >= 0 and < 366), "a date outside the next year");
        });

        Write(_failures == 0 ? "All checks passed." : $"{_failures} check(s) failed.");
        _watchdog?.Dispose();
        return _failures;
    }
}
