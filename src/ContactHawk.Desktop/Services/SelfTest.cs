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
            var groupIds = AddressBook.AllGroups.Select(g => g.Id).ToHashSet();
            foreach (var g in AddressBook.AllGroups) Expect(AddressBook.Count(g.Id) > 0, $"nobody in {g.Name}");
            foreach (var c in all)
            {
                Expect(c.Name.Length > 0 && c.Subtitle.Length > 0 && c.Initials.Length > 0, $"{c.Id}: name, subtitle or initials missing");
                Expect(c.Groups.Count > 0 && c.Groups.All(groupIds.Contains), $"{c.Id}: groups");
                Expect(c.Phones.Count + c.Emails.Count > 0, $"{c.Id}: no way to reach them");
                Expect(c.Modified >= c.Created && c.Created <= DateTime.Now, $"{c.Id}: dates");
                foreach (var p in c.Phones) Expect(p.Value.Contains("555-01"), $"{c.Id}: {p.Value} isn't a made-up 555-01xx number");
                foreach (var e in c.Emails) Expect(e.Value.EndsWith("example.com"), $"{c.Id}: {e.Value} isn't an example.com address");
                Ui.Hex(c.Color);
            }
            Expect(all.Any(c => c.IsBusiness) && all.Any(c => c.Birthday is DateTime b && !Dates.HasYear(b)) && all.Any(c => c.Anniversary != null), "a business, a birthday with no year and an anniversary");
            Expect(AddressBook.Find("ace-plumbing")!.Initials == "AS", AddressBook.Find("ace-plumbing")!.Initials);
            Expect(AddressBook.Find("maya-chen")!.Initials == "MC", "initials");
            Expect(AddressBook.InGroup("all").First().SortKey.StartsWith("Ace"), "A-Z order should start with Ace & Sons");
            Expect(AddressBook.Count("harborline") == 4, $"smart group: {AddressBook.Count("harborline")}");
        });

        await Check("birthdays and anniversaries", () =>
        {
            var today = new DateTime(2026, 3, 1);
            Expect(Dates.Next(new DateTime(1989, 3, 14), today) == new DateTime(2026, 3, 14), "next birthday this year");
            Expect(Dates.Next(new DateTime(1990, 1, 19), today) == new DateTime(2027, 1, 19), "next birthday next year");
            Expect(Dates.Next(new DateTime(1990, 3, 1), today) == today, "a birthday today");
            Expect(Dates.Next(new DateTime(2000, 2, 29), new DateTime(2026, 2, 1)) == new DateTime(2026, 2, 28), "Feb 29 in a common year");
            Expect(Dates.Next(new DateTime(Dates.NoYear, 2, 29), new DateTime(2028, 2, 1)) == new DateTime(2028, 2, 29), "Feb 29 with no year in a leap year");
            Expect(Dates.Age(new DateTime(1989, 3, 14), today) == 36, "age before the birthday");
            Expect(Dates.Age(new DateTime(1989, 2, 14), today) == 37, "age after the birthday");
            Expect(Dates.Age(new DateTime(Dates.NoYear, 5, 5), today) == null, "no year, no age");
            Expect(Dates.Ordinal(1) == "1st" && Dates.Ordinal(12) == "12th" && Dates.Ordinal(22) == "22nd" && Dates.Ordinal(43) == "43rd" && Dates.Ordinal(111) == "111th", "ordinals");
            var up = Dates.Upcoming(AddressBook.Contacts, today: today);
            int expected = AddressBook.Contacts.Count(c => c.Birthday != null) + AddressBook.Contacts.Count(c => c.Anniversary != null);
            Expect(up.Count == expected, $"{up.Count} upcoming, expected {expected}");
            Expect(up.Zip(up.Skip(1)).All(p => p.First.Next <= p.Second.Next), "not in date order");
            var sam = up.First(u => u.Contact.Id == "sam-ellis" && u.Kind == "Birthday");
            Expect(sam.What == "Turns 37" && sam.Next == new DateTime(2026, 3, 14), sam.What);
            Expect(up.First(u => u.Contact.Id == "sam-ellis" && u.Kind == "Anniversary").What == "10th anniversary", "anniversary text");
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

        await Check("phone numbers tidy up", () =>
        {
            Expect(PhoneFormat.Tidy("614.555.0130") == "(614) 555-0130", PhoneFormat.Tidy("614.555.0130"));
            Expect(PhoneFormat.Tidy("+1 614 555 0130") == "(614) 555-0130", PhoneFormat.Tidy("+1 614 555 0130"));
            Expect(PhoneFormat.Tidy("16145550130") == "(614) 555-0130", PhoneFormat.Tidy("16145550130"));
            Expect(PhoneFormat.Tidy("614-555-0130 x12") == "(614) 555-0130 ext. 12", PhoneFormat.Tidy("614-555-0130 x12"));
            Expect(PhoneFormat.Tidy("+44 20 7946 0958") == "+44 20 7946 0958", PhoneFormat.Tidy("+44 20 7946 0958"));
            Expect(PhoneFormat.Tidy("020 7946 0958", "44") == "020 7946 0958", PhoneFormat.Tidy("020 7946 0958", "44"));
            Expect(PhoneFormat.Tidy("555") == "555", "too short stays as it was");
            Expect(PhoneFormat.Same("(614) 555-0130", "+16145550130") && !PhoneFormat.Same("(614) 555-0130", "(614) 555-0131"), "same number");
        });

        await Check("saving and reading the address book file", () =>
        {
            string path = Path.Combine(Path.GetTempPath(), $"contacthawk-selftest-{Guid.NewGuid():N}.json");
            try
            {
                var data = AddressBook.Data;
                AddressBookStore.Write(path, data);
                AddressBookStore.Write(path, data);
                Expect(File.Exists(path + ".bak") && !File.Exists(path + ".tmp"), "backup and temp files");
                var back = AddressBookStore.Read(path);
                Expect(back.Contacts.Count == data.Contacts.Count && back.Groups.Count == data.Groups.Count, "counts");
                var maya = back.Contacts.First(c => c.Id == "maya-chen");
                Expect(maya.Phones[0] == new Labeled("Mobile", "(614) 555-0130") && maya.Birthday == new DateTime(1990, 1, 19) && maya.Favorite, "Maya's details");
                Expect(back.Groups.First(g => g.Id == "harborline").IsSmart, "smart group rule");
                File.WriteAllText(path, "{ not json");
                bool threw = false;
                try { AddressBookStore.Read(path); } catch { threw = true; }
                Expect(threw, "a damaged file should fail to read, not open empty");
            }
            finally
            {
                foreach (var f in new[] { path, path + ".bak", path + ".tmp" }) try { File.Delete(f); } catch { }
            }
        });

        await Check("add, edit, trash, restore and delete contacts", () =>
        {
            int before = AddressBook.Contacts.Count;
            var editor = new ContactEditor(null, "friends");
            Expect(editor.Validate() != null, "an empty contact should not save");
            editor.Fill("Test", "Person", "614 555 0199", "not-an-email");
            Expect(editor.Validate()?.Contains("email") == true, "bad email");
            editor.Fill("Test", "Person", "614 555 0199", "test.person@example.com");
            Expect(editor.Validate() == null, editor.Validate() ?? "");
            var added = editor.Result;
            Expect(added.Groups.SequenceEqual(new[] { "friends" }), "new contact goes in the group it was added from");
            AddressBook.Add(added);
            Expect(AddressBook.Contacts.Count == before + 1 && AddressBook.Count("friends") > 0, "added");
            editor.Close();

            var edit = new ContactEditor(added);
            edit.Fill("Tess", "Person", "614 555 0198", null, "Brightwater Brewing");
            Expect(edit.Validate() == null, "edit validates");
            Expect(added.First == "Test", "Cancel must leave the contact alone (editor works on a copy)");
            AddressBook.Update(added, edit.Result);
            Expect(added.First == "Tess" && added.Company == "Brightwater Brewing" && added.Emails.Count == 0 && added.Dirty, "edit saved");
            edit.Close();

            var copy = ContactActions.Duplicate(added);
            Expect(copy.Id != added.Id && copy.First.EndsWith("(copy)") && AddressBook.Contacts.Count == before + 2, "duplicate");
            AddressBook.MoveToTrash(added, copy);
            Expect(AddressBook.Contacts.Count == before && AddressBook.Trash.Count == 2 && AddressBook.DaysLeft(added) == AddressBook.TrashDays, "trash");
            AddressBook.Restore(added);
            Expect(AddressBook.Contacts.Contains(added) && AddressBook.Trash.Count == 1, "restore");
            AddressBook.EmptyTrash();
            Expect(AddressBook.Trash.Count == 0 && AddressBook.Find(copy.Id) == null, "empty trash");
            AddressBook.DeleteForever(added);
            Expect(AddressBook.Find(added.Id) == null && AddressBook.Contacts.Count == before, "delete forever");
        });

        await Check("dates in the editor", () =>
        {
            var d = new DateInput(null, "Birthday");
            Expect(d.Read(out var none) == null && none == null, "nothing picked");
            d.Set(2, 29, null);
            Expect(d.Read(out var leap) == null && leap is DateTime l && !Dates.HasYear(l) && l.Month == 2 && l.Day == 29, "Feb 29 with no year");
            d.Set(2, 29, 2023);
            Expect(d.Read(out _) != null, "Feb 29, 2023 doesn't exist");
            d.Set(4, 31, null);
            Expect(d.Read(out _) != null, "April 31");
            d.Set(5, 0, 1990);
            Expect(d.Read(out _) != null, "month without a day");
            d.Set(12, 24, 1993);
            Expect(d.Read(out var xmas) == null && xmas == new DateTime(1993, 12, 24), "a full date");
        });

        await Check("groups and smart groups", () =>
        {
            int groups = AddressBook.AllGroups.Count;
            var ed = new GroupEditor(null);
            ed.Fill("Family");
            Expect(ed.Validate() != null, "a second Family group");
            ed.Fill("Book club");
            Expect(ed.Validate() == null, "new group");
            AddressBook.AddGroup(ed.Result);
            ed.Close();
            var club = ed.Result;
            AddressBook.AddToGroup(club, [AddressBook.Find("maya-chen")!, AddressBook.Find("zoe-whitman")!]);
            Expect(AddressBook.Count(club.Id) == 2 && AddressBook.AllGroups.Count == groups + 1, "add people to a group");

            var smart = new GroupEditor(null, smart: true);
            smart.Fill("Lakeview", "address", "Lakeview");
            Expect(smart.Validate() == null, "smart group");
            AddressBook.AddGroup(smart.Result);
            smart.Close();
            int lakeview = AddressBook.Contacts.Count(c => c.Addresses.Any(a => a.Value.Contains("Lakeview")));
            Expect(AddressBook.Count(smart.Result.Id) == lakeview && lakeview > 3, $"smart group has {AddressBook.Count(smart.Result.Id)}, expected {lakeview}");
            var month = new ContactGroup { RuleField = "birthday-month", RuleValue = "mar" };
            Expect(AddressBook.Contacts.Where(month.Matches).Select(c => c.Id).Contains("sam-ellis"), "birthday month rule");
            Expect(ContactGroup.MonthNumber("December") == 12 && ContactGroup.MonthNumber("3") == 3 && ContactGroup.MonthNumber("xyz") == 0, "month names");

            AddressBook.DeleteGroup(club);
            Expect(AddressBook.AllGroups.Count == groups + 1 && AddressBook.Find("maya-chen")!.Groups.All(g => g != club.Id) && AddressBook.Find("maya-chen")!.Deleted == null, "deleting a group keeps its people");
            AddressBook.DeleteGroup(smart.Result);
            Expect(AddressBook.AllGroups.Count == groups, "delete smart group");
        });

        await Check("name order and sorting", () =>
        {
            var maya = AddressBook.Find("maya-chen")!;
            NameFormat.LastFirst = true;
            Expect(maya.Name == "Chen, Maya" && maya.FullName == "Maya Chen", maya.Name);
            NameFormat.LastFirst = false;
            NameFormat.SortBy = "first";
            Expect(AddressBook.InGroup("all").First().SortKey.StartsWith("Ace") && AddressBook.InGroup("work").First().First == "Ben", "sort by first name");
            NameFormat.SortBy = "last";
        });

        AddressBook.LoadSampleInMemory();

        foreach (var mode in new[] { AppTheme.Light, AppTheme.Dark })
        {
            App.ApplyTheme(mode);
            foreach (var module in ModuleCatalog.All)
                await Check($"{mode}: open {module.Title}", async () =>
                {
                    window.GoTo(module.Key, force: true);
                    await Idle();
                    Expect(window.CurrentPage != null, "no page");
                    Expect(module.IsComingSoon == window.CurrentPage is ComingSoonView, $"{module.Title}: page type {window.CurrentPage?.GetType().Name}");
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
            Expect(AddressBook.Count("all") == AddressBook.Contacts.Count, "all contacts");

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

        await Check("Groups and Trash pages", async () =>
        {
            window.GoTo("groups", force: true);
            await Idle();
            var g = window.CurrentPage as GroupsView ?? throw new InvalidOperationException("Groups not shown");
            Expect(g.Cards == AddressBook.AllGroups.Count, $"{g.Cards} cards");
            AddressBook.MoveToTrash(AddressBook.Find("pizza")!);
            window.GoTo("trash", force: true);
            await Idle();
            var t = window.CurrentPage as TrashView ?? throw new InvalidOperationException("Trash not shown");
            Expect(t.Count == 1, $"{t.Count} in the Trash");
            AddressBook.Restore(AddressBook.Find("pizza")!);
        });

        Write(_failures == 0 ? "All checks passed." : $"{_failures} check(s) failed.");
        _watchdog?.Dispose();
        return _failures;
    }
}
