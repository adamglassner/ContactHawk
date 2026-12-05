using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ContactHawk.Models;
using ContactHawk.Services;

namespace ContactHawk.Views;

/// <summary>Merge & clean up: people who are in the address book twice (merge in one click, undo from the Trash),
/// phone numbers to tidy, people with no way to reach them, and contacts nobody has updated in years.</summary>
public sealed class CleanupView : UserControl
{
    public List<List<Contact>> Duplicates { get; }
    public int Untidy { get; }

    public CleanupView()
    {
        string country = App.Settings.PhoneCountry;
        var all = AddressBook.Contacts;
        Duplicates = Cleanup.FindDuplicates(all, country);
        var untidy = Cleanup.UntidyNumbers(all, country);
        Untidy = untidy.Count;
        var unreachable = Cleanup.NoWayToReach(all);
        var old = Cleanup.NotUpdated(all);

        var root = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 22) };
        var tile = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 16, 0) };
        tile.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
        tile.Child = Ui.Icon(Ic.Merge, 24, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center);
        header.Children.Add(tile);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = "Merge & clean up", Style = Ui.S("PageTitle") });
        titles.Children.Add(new TextBlock { Text = "Find people who are in here twice, tidy phone numbers and spot details to check.", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        header.Children.Add(titles);
        root.Children.Add(header);

        var tiles = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -14, 20) };
        tiles.Children.Add(Tile("Possible duplicates", Duplicates.Count, Ic.Merge));
        tiles.Children.Add(Tile("Numbers to tidy", untidy.Count, Ic.Call));
        tiles.Children.Add(Tile("No way to reach", unreachable.Count, Ic.PersonDelete));
        tiles.Children.Add(Tile("Not updated in 3 years", old.Count, Ic.History));
        root.Children.Add(tiles);

        // ----- Duplicates -----
        var dup = new StackPanel();
        dup.Children.Add(Ui.CardHeader(Ic.Merge, "Possible duplicates", null,
            Duplicates.Count > 1 ? Ui.MakeButton(Ic.Merge, $"Merge all {Duplicates.Count}", primary: true, () =>
            {
                if (!Prompts.Confirm($"Merge all {Duplicates.Count}?", "Each set becomes one contact with every detail from all of them. The extra copies go to the Trash, so you can get them back.", "Merge all", danger: false)) return;
                foreach (var set in Duplicates) Cleanup.Merge(set, App.Settings.PhoneCountry);
                Toaster.Show($"Merged {Duplicates.Count} sets of duplicates.");
            }) : null));
        if (Duplicates.Count == 0) dup.Children.Add(Ui.Text("Nobody is in your address book twice.", muted: true));
        foreach (var set in Duplicates.Take(40)) dup.Children.Add(DuplicateRow(set, country));
        if (Duplicates.Count > 40) dup.Children.Add(Ui.Text($"…and {Duplicates.Count - 40} more. Merge these first.", muted: true, size: 12));
        root.Children.Add(Ui.Card(dup).Also(c => c.Margin = new Thickness(0, 0, 0, 16)));

        // ----- Phone numbers -----
        var tidy = new StackPanel();
        tidy.Children.Add(Ui.CardHeader(Ic.Call, "Tidy phone numbers", null,
            untidy.Count > 0 ? Ui.MakeButton(Ic.Wand, $"Tidy all {untidy.Count}", primary: false, () =>
            {
                int n = Cleanup.TidyNumbers(AddressBook.Contacts, App.Settings.PhoneCountry);
                Toaster.Show($"Tidied {n} phone number{(n == 1 ? "" : "s")}.");
            }) : null));
        string countryName = PhoneFormat.Countries.FirstOrDefault(c => c.Code == country)?.Name ?? "+" + country;
        tidy.Children.Add(Ui.Wrap($"Numbers are written one way, with your country ({countryName}) left off. Change your country in Settings.", muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, 0, 0, 8)));
        if (untidy.Count == 0) tidy.Children.Add(Ui.Text("Every number is already tidy.", muted: true));
        foreach (var (c, _, before, after) in untidy.Take(12))
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            row.Children.Add(Ui.Avatar(c, 26).Also(a => { a.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(a, Dock.Left); }));
            row.Children.Add(Ui.Text(c.Name, size: 13, weight: FontWeights.SemiBold).Also(t => { t.Width = 190; DockPanel.SetDock(t, Dock.Left); }));
            row.Children.Add(Ui.Text($"{before}   →   {after}", size: 13));
            tidy.Children.Add(row);
        }
        if (untidy.Count > 12) tidy.Children.Add(Ui.Text($"…and {untidy.Count - 12} more", muted: true, size: 12));
        root.Children.Add(Ui.Card(tidy).Also(c => c.Margin = new Thickness(0, 0, 0, 16)));

        // ----- To check -----
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(PeopleCard(Ic.PersonDelete, "No phone or email", "Nothing here yet: everyone has a phone number or an email address.", unreachable).At(0));
        grid.Children.Add(PeopleCard(Ic.History, "Not updated in 3 years", "Everyone was updated in the last 3 years.", old, c => $"Last edited {c.Modified:MMM yyyy}").At(2));
        root.Children.Add(grid);

        Content = root;
    }

    private static Border Tile(string label, int value, string glyph)
    {
        var sp = new StackPanel();
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        top.Children.Add(Ui.Icon(glyph, 14, "Brush.Accent").Also(i => i.Margin = new Thickness(0, 0, 8, 0)));
        top.Children.Add(new TextBlock { Text = label, Style = Ui.S("Muted"), FontSize = 13 });
        sp.Children.Add(top);
        sp.Children.Add(new TextBlock { Text = value.ToString(), Style = Ui.S("BigNumber") });
        return Ui.Card(sp).Also(c => c.Margin = new Thickness(0, 0, 14, 0));
    }

    private static FrameworkElement DuplicateRow(List<Contact> set, string country)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 6, 0, 10) };
        var merge = Ui.MakeButton(Ic.Merge, "Merge", primary: false, () =>
        {
            var kept = Cleanup.Merge(set, App.Settings.PhoneCountry);
            Toaster.Show($"Merged into {kept.Name}. The other copy is in the Trash if you need it.");
        });
        merge.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(merge, Dock.Right);
        dock.Children.Add(merge);
        var people = new WrapPanel();
        foreach (var c in set)
        {
            var b = new Button { Style = Ui.S("BaseButton"), Padding = new Thickness(8, 6, 12, 6), Margin = new Thickness(0, 0, 8, 4), ToolTip = "Open" };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Ui.Avatar(c, 30).Also(a => a.Margin = new Thickness(0, 0, 9, 0)));
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(Ui.Text(c.Name, size: 13.5, weight: FontWeights.SemiBold));
            t.Children.Add(Ui.Text($"{c.Phones.Count} phone · {c.Emails.Count} email · {c.Addresses.Count} address", muted: true, size: 11.5));
            row.Children.Add(t);
            b.Content = row;
            var target = c;
            b.Click += (_, _) => MainWindow.Instance?.OpenContact(target);
            people.Children.Add(b);
        }
        var sp = new StackPanel();
        sp.Children.Add(Ui.Badge(Cleanup.Reason(set[0], set[1], country) ?? "Look alike", "Brush.Warn", "Brush.WarnSoft", Ic.Merge).Also(b => b.Margin = new Thickness(0, 0, 0, 6)));
        sp.Children.Add(people);
        dock.Children.Add(sp);
        return dock;
    }

    private static Border PeopleCard(string glyph, string title, string none, List<Contact> people, Func<Contact, string>? note = null)
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(glyph, title, null, Ui.Text(people.Count.ToString(), muted: true)));
        if (people.Count == 0) sp.Children.Add(Ui.Wrap(none, muted: true));
        foreach (var c in people.Take(10))
        {
            var b = new Button { Style = Ui.S("BaseButton"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(-10, 0, -10, 0) };
            var row = new DockPanel();
            row.Children.Add(Ui.Avatar(c, 26).Also(a => { a.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(a, Dock.Left); }));
            row.Children.Add(Ui.Text(note?.Invoke(c) ?? "Edit", muted: true, size: 12).Also(t => DockPanel.SetDock(t, Dock.Right)));
            row.Children.Add(Ui.Text(c.Name, size: 13.5));
            b.Content = row;
            var target = c;
            b.Click += (_, _) => ContactActions.Edit(target);
            sp.Children.Add(b);
        }
        if (people.Count > 10) sp.Children.Add(Ui.Text($"…and {people.Count - 10} more", muted: true, size: 12));
        return Ui.Card(sp);
    }
}

/// <summary>Pick a contact (merging two by hand).</summary>
public sealed class PickContactDialog : DialogShell
{
    private readonly TextBox _search = new();
    private readonly StackPanel _list = new();
    private readonly Contact _not;
    private Contact? _highlight;
    public Contact? Chosen { get; private set; }

    public PickContactDialog(Contact not, string title, string subtitle, string action)
        : base(title, subtitle, allowDelete: false, action, width: 520)
    {
        _not = not;
        HeaderGlyph = Ic.Merge;
        _search.Text = not.Last.Length > 0 ? not.Last : not.First;
        System.Windows.Automation.AutomationProperties.SetName(_search, "Search");
        AddField("Search", _search);
        _search.TextChanged += (_, _) => Build();
        Body.Children.Add(_list);
        Build();
        Loaded += (_, _) => { _search.Focus(); _search.SelectAll(); };
    }

    private void Build()
    {
        _list.Children.Clear();
        var shown = AddressBook.Contacts.Where(c => c != _not && c.Matches(_search.Text)).OrderBy(c => c.SortKey, StringComparer.CurrentCultureIgnoreCase).Take(8).ToList();
        if (_highlight == null || !shown.Contains(_highlight)) _highlight = shown.FirstOrDefault();
        foreach (var c in shown)
        {
            var row = new DockPanel();
            row.Children.Add(Ui.Avatar(c, 30).Also(a => { a.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(a, Dock.Left); }));
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(Ui.Text(c.Name, size: 14, weight: FontWeights.SemiBold));
            t.Children.Add(Ui.Text(c.Subtitle, muted: true, size: 12));
            row.Children.Add(t);
            var b = new Button { Style = Ui.S("BaseButton"), Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 1, 0, 1) };
            if (c == _highlight) b.SetResourceReference(BackgroundProperty, "Brush.RowSelected");
            var target = c;
            b.Click += (_, _) => { _highlight = target; Build(); };
            b.MouseDoubleClick += (_, _) => { Chosen = target; DialogResult = true; };
            _list.Children.Add(b);
        }
        if (shown.Count == 0) _list.Children.Add(Ui.Text("Nobody matches.", muted: true));
    }

    protected override string? TrySave()
    {
        Chosen = _highlight;
        return Chosen == null ? "Pick someone." : null;
    }
}

/// <summary>A contact's QR code: point a phone's camera at it to add them.</summary>
public sealed class QrDialog : DialogShell
{
    public QrDialog(Contact c)
        : base($"{c.Name}", "Point a phone's camera at the code to add them to its contacts.", allowDelete: false, "Done", width: 460)
    {
        HeaderGlyph = Ic.QrCode;
        HideCancel();
        var img = new Image { Width = 300, Height = 300, Source = QrCodes.Image(QrCodes.ContactText(c)), Margin = new Thickness(0, 0, 0, 12) };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
        Body.Children.Add(new Border { Background = Brushes.White, CornerRadius = new CornerRadius(14), Padding = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Center, Child = img, Margin = new Thickness(0, 0, 0, 12) });
        Body.Children.Add(Ui.Wrap("The code holds their name, phone numbers, emails, address, company and website (not the photo or notes).", muted: true, size: 12).Also(t => { t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 0, 0, 8); }));
    }

    protected override string? TrySave() => null;
}

/// <summary>QR codes for contacts (QRCoder).</summary>
public static class QrCodes
{
    /// <summary>A small vCard with the details a phone needs (photos and notes left out so the code stays readable).</summary>
    public static string ContactText(Contact c)
    {
        var slim = c.Clone();
        slim.Photo = null;
        slim.Notes = "";
        slim.Groups = [];
        slim.Related = [];
        var lines = VCard.Write(slim).Split("\r\n").Where(l => !l.StartsWith("REV:") && !l.StartsWith("UID:") && !l.StartsWith("X-")).Where(l => l.Length > 0);
        return string.Join("\n", lines);
    }

    public static BitmapImage Image(string text)
    {
        using var gen = new QRCoder.QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCoder.QRCodeGenerator.ECCLevel.M);
        var png = new QRCoder.PngByteQRCode(data).GetGraphic(10);
        var img = new BitmapImage();
        using (var ms = new MemoryStream(png))
        {
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.StreamSource = ms;
            img.EndInit();
        }
        img.Freeze();
        return img;
    }
}

/// <summary>Birthdays and anniversaries coming up, shown once a day when ContactHawk starts.</summary>
public sealed class RemindersDialog : DialogShell
{
    public RemindersDialog(IReadOnlyList<UpcomingDate> dates)
        : base(dates.Any(d => d.DaysAway == 0) ? "Today" : "Coming up", "Birthdays and anniversaries soon.", allowDelete: false, "Thanks", width: 500)
    {
        HeaderGlyph = Ic.Cake;
        HideCancel();
        foreach (var u in dates)
        {
            var b = new Button { Style = Ui.S("BaseButton"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(-10, 0, -10, 0) };
            var row = new DockPanel();
            row.Children.Add(Ui.Avatar(u.Contact, 34).Also(a => { a.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(a, Dock.Left); }));
            row.Children.Add(Ui.Text(u.WhenText, size: 13.5, weight: FontWeights.SemiBold, brushKey: u.DaysAway == 0 ? "Brush.Accent" : null).Also(w => DockPanel.SetDock(w, Dock.Right)));
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(Ui.Text(u.Contact.Name, size: 14, weight: FontWeights.SemiBold));
            texts.Children.Add(Ui.Text(u.What, muted: true, size: 12));
            row.Children.Add(texts);
            b.Content = row;
            var who = u.Contact;
            b.Click += (_, _) => { DialogResult = true; MainWindow.Instance?.OpenContact(who); };
            Body.Children.Add(b);
        }
        Body.Children.Add(Ui.Wrap("Turn these off or change how far ahead they look in Settings.", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 10, 0, 6)));
    }

    protected override string? TrySave() => null;

    /// <summary>What to remind about today (empty if reminders are off or were already shown today).</summary>
    public static List<UpcomingDate> Due(AppSettings s, DateTime? today = null)
    {
        var t = (today ?? DateTime.Today).Date;
        if (!s.Reminders || s.RemindersShown?.Date == t) return [];
        return Dates.Upcoming(AddressBook.Contacts, s.ReminderDays + 1, t);
    }
}
