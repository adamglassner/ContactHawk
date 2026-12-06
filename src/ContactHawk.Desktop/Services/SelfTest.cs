using System.Net.Http.Json;
using System.IO;
using System.Windows;
using System.Windows.Controls;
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

        await Check("vCard: write and read back everything", () =>
        {
            var all = AddressBook.Contacts;
            string text = VCard.Write(all);
            Expect(text.Split("BEGIN:VCARD").Length - 1 == all.Count, "one card each");
            Expect(text.Split("\r\n").All(l => System.Text.Encoding.UTF8.GetByteCount(l) <= 75), "lines folded at 75 bytes");
            var back = VCard.Read(text);
            Expect(back.Count == all.Count, $"{back.Count} read back");
            foreach (var (c, names) in back)
            {
                var o = all.First(x => x.FullName == c.FullName);
                Expect(c.Phones.SequenceEqual(o.Phones), $"{o.Name}: phones {string.Join("|", c.Phones)}");
                Expect(c.Emails.Select(e => e.Value).SequenceEqual(o.Emails.Select(e => e.Value)), $"{o.Name}: emails");
                Expect(c.Addresses.Select(a => a.Value).SequenceEqual(o.Addresses.Select(a => a.Value)), $"{o.Name}: addresses {string.Join("|", c.Addresses.Select(a => a.Value))}");
                Expect(c.Birthday == o.Birthday && c.Anniversary == o.Anniversary, $"{o.Name}: dates {c.Birthday} {c.Anniversary}");
                Expect(c.Related.SequenceEqual(o.Related) && c.Websites.SequenceEqual(o.Websites), $"{o.Name}: related and websites");
                Expect(c.Notes == o.Notes && c.Nickname == o.Nickname && c.Company == o.Company && c.JobTitle == o.JobTitle && c.Favorite == o.Favorite, $"{o.Name}: other details");
                Expect(names.OrderBy(n => n).SequenceEqual(o.GroupNames.OrderBy(n => n)), $"{o.Name}: groups {string.Join(",", names)}");
            }
        });

        await Check("vCard: other apps' files", () =>
        {
            const string apple = "BEGIN:VCARD\r\nVERSION:3.0\r\nN:Rivera;Ana;;;\r\nFN:Ana Rivera\r\nORG:Corner Café;\r\nitem1.TEL:(614) 555-0177\r\nitem1.X-ABLabel:_$!<Mobile>!$_\r\n" +
                "EMAIL;type=INTERNET;type=HOME;type=pref:ana@example.com\r\nitem2.ADR;type=HOME:;;12 Oak St;Lakeview;OH;43210;USA\r\nBDAY;X-APPLE-OMIT-YEAR=1604:1604-07-09\r\n" +
                "NOTE:Line one\\nLine two\\, with a comma\r\nCATEGORIES:Friends,Book club\r\nEND:VCARD\r\n";
            var a = VCard.Read(apple).Single().Contact;
            Expect(a.First == "Ana" && a.Last == "Rivera" && a.Company == "Corner Café", "names");
            Expect(a.Phones.Single() == new Labeled("Mobile", "(614) 555-0177"), "Apple label");
            Expect(a.Emails.Single() == new Labeled("Personal", "ana@example.com"), "email type");
            Expect(a.Addresses.Single().Value == "12 Oak St\nLakeview, OH 43210\nUSA", a.Addresses.Single().Value);
            Expect(a.Birthday is DateTime b && !Dates.HasYear(b) && b.Month == 7 && b.Day == 9, "omitted year");
            Expect(a.Notes == "Line one\nLine two, with a comma", a.Notes);
            const string old = "BEGIN:VCARD\nVERSION:2.1\nN;CHARSET=UTF-8;ENCODING=QUOTED-PRINTABLE:M=C3=BCller;J=C3=BCrgen;;;\nTEL;CELL;PREF:+49 30 1234567\n" +
                "TEL;HOME:030 7654321\nBDAY:19800215\nEND:VCARD\nBEGIN:VCARD\nVERSION:4.0\nFN:Kai Tanaka\nTEL;TYPE=work;VALUE=uri:tel:+81-3-1234-5678\nBDAY:--1103\nANNIVERSARY:20100605\nEND:VCARD";
            var two = VCard.Read(old);
            Expect(two.Count == 2, $"{two.Count} cards");
            Expect(two[0].Contact.Last == "Müller" && two[0].Contact.First == "Jürgen", $"quoted-printable: {two[0].Contact.FullName}");
            Expect(two[0].Contact.Phones[0].Label == "Mobile" && two[0].Contact.Phones[1].Label == "Home" && two[0].Contact.Birthday == new DateTime(1980, 2, 15), "2.1 types and date");
            Expect(two[1].Contact.First == "Kai" && two[1].Contact.Last == "Tanaka", "name from FN only");
            Expect(two[1].Contact.Phones.Single() == new Labeled("Work", "+81-3-1234-5678") && two[1].Contact.Birthday?.Month == 11 && two[1].Contact.Anniversary == new DateTime(2010, 6, 5), "4.0 uri, no-year date and anniversary");
        });

        await Check("CSV: Google and Outlook", () =>
        {
            var all = AddressBook.Contacts;
            var google = CsvContacts.Read(CsvContacts.WriteGoogle(all));
            Expect(google.Count == all.Count, $"Google: {google.Count}");
            foreach (var (c, names) in google)
            {
                var o = all.First(x => x.FullName == c.FullName);
                Expect(c.Phones.SequenceEqual(o.Phones) && c.Emails.Select(e => e.Value).SequenceEqual(o.Emails.Select(e => e.Value)), $"{o.Name}: phones and emails");
                Expect(c.Addresses.Select(a => a.Value).SequenceEqual(o.Addresses.Select(a => a.Value)) && c.Birthday == o.Birthday, $"{o.Name}: address and birthday");
                Expect(c.Favorite == o.Favorite && names.OrderBy(n => n).SequenceEqual(o.GroupNames.OrderBy(n => n)), $"{o.Name}: favorite and labels");
            }
            var outlook = CsvContacts.Read(CsvContacts.WriteOutlook(all));
            Expect(outlook.Count == all.Count, $"Outlook: {outlook.Count}");
            var sam = outlook.First(x => x.Contact.FullName == "Sam Ellis").Contact;
            Expect(sam.Phones.Any(p => p.Label == "Mobile" && p.Value == "(614) 555-0101") && sam.Addresses.Single().Value == "418 Juniper Lane\nLakeview, OH 43210", $"Outlook parts: {sam.Addresses.FirstOrDefault()?.Value}");
            Expect(sam.Birthday == new DateTime(1989, 3, 14) && sam.Related.Any(r => r.Name == "Jordan Ellis"), "Outlook dates and spouse");
            var rows = CsvContacts.Parse("a,\"b, with comma\",\"say \"\"hi\"\"\"\r\n\"multi\nline\",x,\r\n");
            Expect(rows.Count == 2 && rows[0][1] == "b, with comma" && rows[0][2] == "say \"hi\"" && rows[1][0] == "multi\nline" && rows[1][2] == "", "CSV quoting");
        });

        await Check("import: duplicates merge instead of doubling up", () =>
        {
            int before = AddressBook.Contacts.Count;
            var again = VCard.Read(VCard.Write(AddressBook.Contacts));
            again[0].Contact.Emails.Add(new Labeled("Work", "new.address@example.com"));
            var r = Importer.Apply(again, DuplicateMode.Merge, null, makeGroups: true);
            Expect(r.Added == 0 && r.Merged == before && AddressBook.Contacts.Count == before, $"added {r.Added}, merged {r.Merged}");
            Expect(AddressBook.Contacts.Any(c => c.Emails.Any(e => e.Value == "new.address@example.com")), "a new detail was merged in");
            var fresh = VCard.Read("BEGIN:VCARD\nVERSION:3.0\nN:Okonkwo;Ada;;;\nTEL:614-555-0188\nCATEGORIES:Book club\nEND:VCARD");
            r = Importer.Apply(fresh, DuplicateMode.Merge, "friends", makeGroups: true);
            var ada = AddressBook.Contacts.Single(c => c.First == "Ada");
            Expect(r.Added == 1 && r.GroupsMade == 1 && ada.Groups.Contains("friends") && ada.GroupNames.Contains("Book club"), "new contact, group and file group");
            r = Importer.Apply(VCard.Read(VCard.Write(ada)), DuplicateMode.Skip, null, makeGroups: false);
            Expect(r.Skipped == 1 && r.Added == 0, "skip");
        });

        await Check("duplicates, merging and tidying", () =>
        {
            var maya = AddressBook.Find("maya-chen")!;
            Expect(Cleanup.FindDuplicates(AddressBook.Contacts).Count == 0, "the sample has no duplicates (Linda and Robert share a home phone but aren't the same person)");
            var twin = new Contact { First = "Maya", Last = "Chen", Phones = [new("Work", "614.555.0444")], Emails = [new("Personal", "MAYA.CHEN@example.com")], Notes = "Met at the park." };
            var shortName = new Contact { First = "M", Last = "Chen", Emails = [new("Work", "maya.chen@example.com")] };
            AddressBook.AddMany([twin, shortName]);
            var sets = Cleanup.FindDuplicates(AddressBook.Contacts);
            Expect(sets.Count == 1 && sets[0].Count == 3 && sets[0][0] == maya, $"{sets.Count} sets: {string.Join("; ", sets.Select(s => string.Join(",", s.Select(c => c.Name))))}");
            Expect(Cleanup.Reason(maya, twin) == "Same name" && Cleanup.Reason(maya, shortName) == "Same email address", "reasons");
            Cleanup.Merge(sets[0]);
            Expect(maya.Phones.Any(p => p.Value == "614.555.0444") && maya.Emails.Count == 1 && maya.Notes.Contains("Met at the park."), $"merged details: {maya.Emails.Count} emails");
            Expect(AddressBook.Trash.Count == 2 && Cleanup.FindDuplicates(AddressBook.Contacts).Count == 0, "the copies went to the Trash");
            int untidy = Cleanup.UntidyNumbers(AddressBook.Contacts, "1").Count;
            Expect(untidy >= 1, "614.555.0444 isn't tidy");
            Expect(Cleanup.TidyNumbers(AddressBook.Contacts, "1") == untidy && maya.Phones.Any(p => p.Value == "(614) 555-0444"), "tidy");
            Expect(Cleanup.UntidyNumbers(AddressBook.Contacts, "1").Count == 0, "everything tidy afterwards");
        });

        await Check("QR codes and reminders", () =>
        {
            var maya = AddressBook.Find("maya-chen")!;
            string qr = QrCodes.ContactText(maya);
            Expect(qr.Contains("FN:Maya Chen") && qr.Contains("(614) 555-0130") && !qr.Contains("PHOTO") && !qr.Contains("NOTE"), qr);
            Expect(QrCodes.Image(qr).PixelWidth > 100, "QR image");
            var s = new AppSettings { Reminders = true, ReminderDays = 7 };
            var on = new DateTime(DateTime.Today.Year, 1, 15);
            var due = RemindersDialog.Due(s, on);
            Expect(due.All(u => (u.Next - on).TotalDays <= 7), "only the next 7 days");
            s.RemindersShown = on;
            Expect(RemindersDialog.Due(s, on).Count == 0, "once a day");
            s.RemindersShown = null; s.Reminders = false;
            Expect(RemindersDialog.Due(s, on).Count == 0, "off");
            Expect(PrintPages.List(AddressBook.Contacts, "All contacts").Contains("Maya Chen") && PrintPages.Labels(AddressBook.Contacts).Contains("418 Juniper Lane"), "print pages");
        });

        await Check("Bytehawk links: opening apps and Windows' own handlers", () =>
        {
            var s = App.Settings;
            var saved = s.LinkedApps.ToList();
            BytehawkLinks.FindExeOverride = id => id is "inboxhawk" or "waylo" ? $@"C:\Apps\{id}.exe" : null;
            try
            {
                var maya = AddressBook.Find("maya-chen")!;
                s.LinkedApps.Clear();
                BytehawkLinks.Email(maya);
                Expect(BytehawkLinks.LastOpened?.Target == "mailto:maya.chen@example.com", $"not linked: {BytehawkLinks.LastOpened}");
                BytehawkLinks.Call(maya);
                Expect(BytehawkLinks.LastOpened?.Target == "tel:6145550130", $"tel: {BytehawkLinks.LastOpened}");
                s.LinkedApps.AddRange(["inboxhawk", "waylo", "globehawk"]);
                Expect(BytehawkLinks.Uses("inboxhawk") && !BytehawkLinks.Uses("globehawk") && BytehawkLinks.IsLinked("globehawk"), "linked vs installed");
                BytehawkLinks.Email(maya);
                Expect(BytehawkLinks.LastOpened?.Target == @"C:\Apps\inboxhawk.exe" && BytehawkLinks.LastOpened?.Args.Contains("--compose \"mailto:maya.chen@example.com\"") == true, $"InboxHawk: {BytehawkLinks.LastOpened}");
                BytehawkLinks.Message(maya);
                Expect(BytehawkLinks.LastOpened?.Args.Contains("--message \"sms:6145550130\"") == true, $"RingHawk message: {BytehawkLinks.LastOpened}");
                BytehawkLinks.Map(maya, maya.Addresses[0].Value);
                Expect(BytehawkLinks.LastOpened?.Target.StartsWith("https://www.openstreetmap.org/search?query=9%20Willow%20Bend") == true, $"map falls back to the browser: {BytehawkLinks.LastOpened}");
                BytehawkLinks.Website("mayachen.example.com");
                Expect(BytehawkLinks.LastOpened?.Target == "https://mayachen.example.com", "website");
            }
            finally
            {
                BytehawkLinks.FindExeOverride = null;
                s.LinkedApps.Clear();
                s.LinkedApps.AddRange(saved);
            }
        });

        await Check("Bytehawk links: the shared address book", () =>
        {
            var s = App.Settings;
            string folder = Path.Combine(Path.GetTempPath(), $"contacthawk-shared-{Guid.NewGuid():N}");
            var saved = (s.LinkedApps.ToList(), s.ShareWithApps);
            try
            {
                s.LinkedApps.Clear();
                s.LinkedApps.Add("dayhawk");
                s.ShareWithApps = true;
                BytehawkLinks.WriteShared(folder);
                foreach (var f in new[] { "contacts.json", "contacts.vcf", "birthdays.ics", "manifest.json" }) Expect(File.Exists(Path.Combine(folder, f)), f);
                using (var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "contacts.json"))))
                {
                    var list = doc.RootElement.GetProperty("contacts");
                    Expect(list.GetArrayLength() == AddressBook.Contacts.Count, "contacts.json count");
                    var maya = list.EnumerateArray().First(x => x.GetProperty("id").GetString() == "maya-chen");
                    Expect(maya.GetProperty("phones")[0].GetProperty("dial").GetString() == "+16145550130" && maya.GetProperty("birthday").GetString() == "1990-01-19", "Maya in contacts.json");
                    var dev = list.EnumerateArray().First(x => x.GetProperty("id").GetString() == "dev-patel");
                    Expect(dev.GetProperty("birthday").GetString() == "--05-05", "no-year birthday");
                }
                string ics = File.ReadAllText(Path.Combine(folder, "birthdays.ics"));
                int dates = AddressBook.Contacts.Count(c => c.Birthday != null) + AddressBook.Contacts.Count(c => c.Anniversary != null);
                Expect(ics.Split("BEGIN:VEVENT").Length - 1 == dates && ics.Contains("SUMMARY:Maya Chen's birthday") && ics.Contains("DTSTART;VALUE=DATE:19900119") && ics.Contains("RRULE:FREQ=YEARLY"), "birthdays.ics");
                var leap = new Contact { First = "Leap", Last = "Day", Birthday = new DateTime(Dates.NoYear, 2, 29) };
                Expect(CalendarFiles.Feed([leap]).Contains("BYMONTHDAY=-1"), "Feb 29 repeats on the last day of February");
                Expect(VCard.Read(File.ReadAllText(Path.Combine(folder, "contacts.vcf"))).Count == AddressBook.Contacts.Count, "contacts.vcf");
                s.LinkedApps.Clear();
                BytehawkLinks.WriteShared(folder);
                Expect(!File.Exists(Path.Combine(folder, "contacts.json")) && !File.Exists(Path.Combine(folder, "birthdays.ics")), "unlinking every app removes the shared copy");
            }
            finally
            {
                s.LinkedApps.Clear();
                s.LinkedApps.AddRange(saved.Item1);
                s.ShareWithApps = saved.Item2;
                try { Directory.Delete(folder, true); } catch { }
            }
        });

        await Check("opening a contact from another app", async () =>
        {
            Expect(window.OpenRequested("maya.chen@example.com") && window.CurrentPage is ContactsView { Selected.Id: "maya-chen" }, "by email");
            await Idle();
            Expect(window.OpenRequested("+1 614 555 0182") && (window.CurrentPage as ContactsView)?.Selected?.Id == "rosa-mechanic", "by phone");
            Expect(window.OpenRequested("zoe-whitman") && (window.CurrentPage as ContactsView)?.Selected?.Id == "zoe-whitman", "by id");
            Expect(!window.OpenRequested("nobody@example.com"), "no match");
            window.GoTo("links", force: true);
            await Idle();
            Expect((window.CurrentPage as LinksView)?.AppCards == BytehawkLinks.Apps.Count, "Links page");
        });

        await Check("businesses", () =>
        {
            Expect(AddressBook.Count("businesses") == 3 && AddressBook.InGroup("businesses").All(c => c.IsBusiness), $"{AddressBook.Count("businesses")} businesses");
            var rosa = AddressBook.Find("rosa-mechanic")!;
            Expect(!rosa.IsBusiness && rosa.Name == "Rosa Delgado", "a person at a company");
            ContactActions.ToggleBusiness(rosa);
            Expect(rosa.IsBusiness && rosa.Name == "Delgado Auto Care" && rosa.Subtitle.StartsWith("Rosa Delgado") && rosa.Initials == "DA" && AddressBook.Count("businesses") == 4, $"marked: {rosa.Name} / {rosa.Subtitle} / {rosa.Initials}");
            Expect(rosa.Matches("Rosa") && rosa.Matches("Delgado Auto"), "search finds the business and the person");
            var back = VCard.Read(VCard.Write(rosa)).Single().Contact;
            Expect(back.IsBusiness && back.Name == "Delgado Auto Care" && back.PersonName == "Rosa Delgado", "vCard keeps it a business");
            var ed = new ContactEditor(rosa);
            ed.Fill("Rosa", "Delgado", "614 555 0182", null, "");
            Expect(ed.Validate()?.Contains("Company") == true, "a business needs a company name");
            ed.Close();
            ContactActions.ToggleBusiness(rosa);
            Expect(!rosa.IsBusiness && rosa.Name == "Rosa Delgado", "back to a person");
        });

        await Check("my card", async () =>
        {
            AddressBook.SetMe(null);
            window.GoTo("me", force: true);
            await Idle();
            Expect(window.CurrentPage is MyCardView && AddressBook.Me == null, "no card yet");
            var maya = AddressBook.Find("maya-chen")!;
            AddressBook.SetMe(maya);
            window.GoTo("me", force: true);
            await Idle();
            Expect(AddressBook.Me == maya && AddressBook.IsMe(maya) && window.CurrentPage is MyCardView, "Maya is my card");
            window.GoTo("home", force: true);
            await Idle();
            string Greeting() => ((window.CurrentPage as HomeView)?.Content as StackPanel)?.Children.OfType<Border>().First().Child is DockPanel d
                ? d.Children.OfType<StackPanel>().Last().Children.OfType<TextBlock>().First().Text : "";
            Expect(Greeting().EndsWith(", Maya"), $"greeting: {Greeting()}");
            Expect(MyCardView.TextCard(maya).Contains("(614) 555-0130") && MyCardView.TextCard(maya).StartsWith("Maya Chen"), "text card");
            Expect(BytehawkLinks.SharedJson(AddressBook.Contacts).Contains("\"me\": \"maya-chen\""), "linked apps know which card is you");
            AddressBook.MoveToTrash(maya);
            Expect(AddressBook.Me == null, "a card in the Trash isn't yours");
            AddressBook.Restore(maya);
            AddressBook.SetMe(null);
            window.GoTo("home", force: true);
            await Idle();
            Expect(!Greeting().Contains(","), $"no card, no name: {Greeting()}");
        });

        string? testServer = Environment.GetEnvironmentVariable("CH_TEST_SERVER");
        if (testServer == null) Write("SKIP  sync with ContactHawk Server (CH_TEST_SERVER isn't set)");
        else await Check("sync with ContactHawk Server", async () =>
        {
            AddressBook.LoadSampleInMemory();
            string user = Environment.GetEnvironmentVariable("CH_TEST_USER") ?? "tester", pass = Environment.GetEnvironmentVariable("CH_TEST_PASSWORD") ?? "";
            string? offline = await SyncService.ConnectAsync("http://nowhere.invalid:1", user, pass, true);
            Expect(offline != null && !SyncService.IsConnected, "an unreachable server is reported");
            string? wrong = await SyncService.ConnectAsync(testServer, user, "wrong-password-1", true);
            Expect(wrong != null && wrong.Contains("match") && !SyncService.IsConnected, $"wrong password: {wrong}");
            string? err = await SyncService.ConnectAsync(testServer, user, pass, upload: true);
            Expect(err == null && SyncService.IsConnected, $"connect: {err}");
            string personal = SyncService.PersonalBook ?? throw new Exception("no personal book");
            int count = AddressBook.Contacts.Count;
            Expect(AddressBook.Contacts.All(c => c.BookId == personal && !c.Dirty && c.ServerRev > 0 && c.AddressBook == "My contacts"), "everything uploaded");
            Expect(AddressBook.AllGroups.All(g => !g.Dirty && g.ServerRev > 0), "groups uploaded");

            // A second PC (straight to the API)
            using var other = new System.Net.Http.HttpClient { BaseAddress = new Uri(SyncService.NormalizeUrl(testServer)) };
            var login = await (await System.Net.Http.Json.HttpClientJsonExtensions.PostAsJsonAsync(other, "/api/v1/login", new ContactHawk.Sync.LoginRequest(user, pass, "Second PC", "Windows", "test"), ContactHawk.Sync.Protocol.Json))
                .Content.ReadFromJsonAsync<ContactHawk.Sync.LoginResponse>(ContactHawk.Sync.Protocol.Json);
            other.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", login!.Token);
            async Task<ContactHawk.Sync.SyncResponse> OtherSync(long cursor, params ContactHawk.Sync.SyncRecord[] changes) =>
                (await (await System.Net.Http.Json.HttpClientJsonExtensions.PostAsJsonAsync(other, "/api/v1/sync", new ContactHawk.Sync.SyncRequest(cursor, [.. changes]), ContactHawk.Sync.Protocol.Json))
                    .Content.ReadFromJsonAsync<ContactHawk.Sync.SyncResponse>(ContactHawk.Sync.Protocol.Json))!;
            var o = await OtherSync(0);
            Expect(o.Records.Count(r => r.Kind == "contact" && !r.Deleted) == count && o.Records.Count(r => r.Kind == "group") == AddressBook.AllGroups.Count, $"the other PC got {o.Records.Count} records");

            var mayaRec = o.Records.Single(r => r.Id == "maya-chen");
            var maya2 = ContactHawk.Sync.Protocol.ReadContact(mayaRec.Data)!;
            maya2.Nickname = "Edited on the second PC";
            maya2.Modified = DateTime.Now.AddSeconds(1);
            var o2 = await OtherSync(o.Cursor, new ContactHawk.Sync.SyncRecord(personal, "contact", "maya-chen", 0, mayaRec.Rev, false, maya2.Modified, ContactHawk.Sync.Protocol.ContactData(maya2)));
            Expect(o2.Conflicts.Count == 0, "second PC's edit");
            Expect(await SyncService.SyncNowAsync(), SyncService.LastError ?? "");
            Expect(AddressBook.Find("maya-chen")!.Nickname == "Edited on the second PC" && !AddressBook.Find("maya-chen")!.Dirty, "this PC got the edit");

            var zoe = AddressBook.Find("zoe-whitman")!;
            zoe.Notes = "Edited on this PC";
            AddressBook.Commit(zoe);
            var pizza = AddressBook.Find("pizza")!;
            AddressBook.MoveToTrash(pizza);
            AddressBook.DeleteForever(pizza);
            var walt = AddressBook.Find("walt-jansen")!;
            walt.BookId = null;
            AddressBook.Commit(walt);
            var club = new ContactGroup { Name = "Synced club" };
            AddressBook.AddGroup(club);
            Expect(await SyncService.SyncNowAsync(), SyncService.LastError ?? "");
            Expect(AddressBook.Data.PendingDeletes.Count == 0 && !zoe.Dirty && walt.SyncedBook == null, "sent");
            var o3 = await OtherSync(o2.Cursor);
            Expect(ContactHawk.Sync.Protocol.ReadContact(o3.Records.Last(r => r.Id == "zoe-whitman").Data)!.Notes == "Edited on this PC", "edit reached the other PC");
            Expect(o3.Records.Any(r => r.Id == "pizza" && r.Deleted) && o3.Records.Any(r => r.Id == "walt-jansen" && r.Deleted), "delete and on-this-PC-only reached the other PC");
            Expect(o3.Records.Any(r => r.Kind == "group" && ContactHawk.Sync.Protocol.ReadGroup(r.Data)?.Name == "Synced club"), "new group reached the other PC");

            // Deleted on the other PC
            var sam = o.Records.Single(r => r.Id == "sam-ellis");
            await OtherSync(o3.Cursor, new ContactHawk.Sync.SyncRecord(personal, "contact", "sam-ellis", 0, long.MaxValue, true, DateTime.Now, null));
            Expect(await SyncService.SyncNowAsync() && AddressBook.Find("sam-ellis") == null, "deleted on the other PC");

            var devices = await SyncService.DevicesAsync();
            Expect(devices.Count >= 2 && devices.Count(d => d.ThisDevice) == 1, $"{devices.Count} devices");
            window.GoTo("devices", force: true);
            await Idle();
            Expect(window.CurrentPage is DevicesView, "Devices & sync page when connected");

            await SyncService.DisconnectAsync();
            Expect(!SyncService.IsConnected && AddressBook.Contacts.All(c => c.BookId == null) && AddressBook.Contacts.Count == count - 2, "disconnect keeps everything on this PC");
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
                Expect(v.LinkedApps.Contains("InboxHawk") == (c.Emails.Count > 0) && v.LinkedApps.Contains("RingHawk") == (c.Phones.Count > 0), $"{c.Name}: linked apps {string.Join(", ", v.LinkedApps)}");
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
