using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using ContactHawk.Models;
using ContactHawk.Services;

namespace ContactHawk.Views;

/// <summary>Import & export: bring contacts in from vCard or CSV files (with a preview first), export everyone or a
/// group to vCard or CSV, and print an address list or mailing labels. Contact files can also be dropped on the window.</summary>
public sealed class ImportExportView : UserControl
{
    private readonly ComboBox _exportWhat = new() { MinWidth = 220 };
    private readonly ComboBox _printWhat = new() { MinWidth = 220 };
    private readonly WrapPanel _format = new();

    public ImportExportView()
    {
        var root = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 22) };
        var tile = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 16, 0) };
        tile.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
        tile.Child = Ui.Icon(Ic.Import, 24, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center);
        header.Children.Add(tile);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = "Import & export", Style = Ui.S("PageTitle") });
        titles.Children.Add(new TextBlock { Text = "Bring contacts in from your phone, Google, Outlook or iCloud, and take them anywhere.", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        header.Children.Add(titles);
        root.Children.Add(header);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new StackPanel();
        var right = new StackPanel();
        grid.Children.Add(left.At(0));
        grid.Children.Add(right.At(2));
        root.Children.Add(grid);

        // ----- Import -----
        var imp = new StackPanel();
        imp.Children.Add(Ui.CardHeader(Ic.Import, "Import contacts"));
        imp.Children.Add(Ui.Wrap("Pick a vCard (.vcf) or CSV file. You'll see what's in it first, and people you already have are matched up so they aren't added twice.", muted: true, lineHeight: 20).Also(t => t.Margin = new Thickness(0, 0, 0, 14)));
        imp.Children.Add(Ui.MakeButton(Ic.FolderOpen, "Choose a file…", primary: true, () => ChooseAndImport()).Also(b => b.HorizontalAlignment = HorizontalAlignment.Left));
        imp.Children.Add(new TextBlock { Text = "WHERE TO GET THE FILE", Style = Ui.S("SectionLabel"), Margin = new Thickness(0, 18, 0, 6) });
        foreach (var (from, how) in new[]
        {
            ("Google Contacts", "contacts.google.com › Export › vCard or Google CSV"),
            ("iPhone / iCloud", "icloud.com › Contacts › select all › Export vCard"),
            ("Android", "Contacts app › Settings › Export to .vcf file"),
            ("Outlook", "Outlook › People › Manage contacts › Export (CSV)"),
            ("Another ContactHawk", "Export › vCard, then import it here"),
        })
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            row.Children.Add(Ui.Text(from, size: 12.5, weight: FontWeights.SemiBold).Also(t => { t.Width = 150; DockPanel.SetDock(t, Dock.Left); }));
            row.Children.Add(Ui.Wrap(how, muted: true, size: 12.5));
            imp.Children.Add(row);
        }
        imp.Children.Add(Ui.Wrap("You can also drop .vcf and .csv files anywhere on the ContactHawk window.", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 12, 0, 0)));
        left.Children.Add(Ui.Card(imp).Also(c => c.Margin = new Thickness(0, 0, 0, 16)));

        // ----- Export -----
        var exp = new StackPanel();
        exp.Children.Add(Ui.CardHeader(Ic.Export, "Export contacts"));
        FillGroups(_exportWhat);
        System.Windows.Automation.AutomationProperties.SetName(_exportWhat, "Who to export");
        exp.Children.Add(Labeled("Who", _exportWhat));
        string fmt = "fmt" + Guid.NewGuid().ToString("N");
        foreach (var (key, label) in new[] { ("vcf", "vCard (.vcf)"), ("google", "CSV for Google"), ("outlook", "CSV for Outlook") })
            _format.Children.Add(new RadioButton { Style = Ui.S("ChipRadio"), Content = label, Tag = key, GroupName = fmt, IsChecked = key == "vcf" });
        exp.Children.Add(Labeled("Format", _format));
        exp.Children.Add(Ui.Wrap("vCard keeps everything (photos too) and works with phones, Google, iCloud and Outlook.", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 0, 0, 14)));
        exp.Children.Add(Ui.MakeButton(Ic.Export, "Export…", primary: false, Export).Also(b => b.HorizontalAlignment = HorizontalAlignment.Left));
        right.Children.Add(Ui.Card(exp).Also(c => c.Margin = new Thickness(0, 0, 0, 16)));

        // ----- Print -----
        var print = new StackPanel();
        print.Children.Add(Ui.CardHeader(Ic.Print, "Print"));
        FillGroups(_printWhat);
        System.Windows.Automation.AutomationProperties.SetName(_printWhat, "Who to print");
        print.Children.Add(Labeled("Who", _printWhat));
        var buttons = new WrapPanel();
        buttons.Children.Add(Ui.MakeButton(Ic.DocumentText, "Address list", primary: false, () => Print(labels: false)).Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        buttons.Children.Add(Ui.MakeButton(Ic.Table, "Mailing labels", primary: false, () => Print(labels: true)));
        print.Children.Add(buttons);
        print.Children.Add(Ui.Wrap("Opens a page in your browser to print (or save as PDF). Labels fit 30-per-sheet address labels (Avery 5160 and similar).", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 12, 0, 0)));
        right.Children.Add(Ui.Card(print).Also(c => c.Margin = new Thickness(0, 0, 0, 16)));

        Content = root;
    }

    private static void FillGroups(ComboBox combo)
    {
        foreach (var g in Groups.All) combo.Items.Add(new ComboBoxItem { Content = $"{g.Title} ({AddressBook.Count(g.Key)})", Tag = g.Key });
        combo.SelectedIndex = 0;
    }

    private static FrameworkElement Labeled(string label, UIElement input)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        sp.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        sp.Children.Add(input);
        return sp;
    }

    private static string Key(ComboBox c) => (c.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";

    public static void ChooseAndImport()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Import contacts",
            Filter = "Contact files (*.vcf;*.vcard;*.csv)|*.vcf;*.vcard;*.csv|vCard (*.vcf)|*.vcf;*.vcard|CSV (*.csv)|*.csv|All files (*.*)|*.*",
            Multiselect = true,
        };
        if (dlg.ShowDialog() != true) return;
        foreach (var f in dlg.FileNames) ImportFile(f);
    }

    public static void ImportFile(string path)
    {
        List<ImportedContact> items;
        try { items = Importer.Read(path); }
        catch (Exception ex) { Prompts.Info("Couldn't read that file", ex.Message, Ic.Warning); return; }
        if (items.Count == 0) { Prompts.Info("No contacts found", $"{Path.GetFileName(path)} doesn't have any contacts ContactHawk can read. Try a vCard (.vcf) or a Google or Outlook CSV.", Ic.Info); return; }
        var dlg = new ImportDialog(items, Path.GetFileName(path));
        if (dlg.ShowDialog() != true || dlg.Result is not ImportResult r) return;
        var parts = new List<string>();
        if (r.Added > 0) parts.Add($"{r.Added} added");
        if (r.Merged > 0) parts.Add($"{r.Merged} merged with people you had");
        if (r.Skipped > 0) parts.Add($"{r.Skipped} skipped");
        if (r.GroupsMade > 0) parts.Add($"{r.GroupsMade} group{(r.GroupsMade == 1 ? "" : "s")} made");
        Toaster.Show("Imported: " + string.Join(", ", parts) + ".");
        MainWindow.Instance?.OpenGroup("all");
    }

    private void Export()
    {
        string group = Key(_exportWhat);
        var people = AddressBook.InGroup(group).ToList();
        if (people.Count == 0) { Toaster.Show("Nobody to export in that group."); return; }
        string format = _format.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string ?? "vcf";
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export contacts",
            FileName = $"{(group == "all" ? "Contacts" : Groups.Title(group))} {DateTime.Now:yyyy-MM-dd}",
            Filter = format == "vcf" ? "vCard (*.vcf)|*.vcf" : "CSV (*.csv)|*.csv",
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            ExportTo(dlg.FileName, people, format);
            Toaster.Show($"Exported {people.Count} contact{(people.Count == 1 ? "" : "s")}.");
        }
        catch (Exception ex)
        {
            Prompts.Info("Couldn't export", ex.Message, Ic.Warning);
        }
    }

    public static void ExportTo(string path, IEnumerable<Contact> people, string format)
    {
        string text = format switch
        {
            "google" => CsvContacts.WriteGoogle(people),
            "outlook" => CsvContacts.WriteOutlook(people),
            _ => VCard.Write(people),
        };
        // CSV gets a byte-order mark so Excel and Outlook read accents correctly.
        File.WriteAllText(path, text, new UTF8Encoding(format != "vcf"));
    }

    private void Print(bool labels)
    {
        var people = AddressBook.InGroup(Key(_printWhat)).ToList();
        if (labels) people = people.Where(c => c.Addresses.Count > 0).ToList();
        if (people.Count == 0) { Toaster.Show(labels ? "Nobody in that group has an address." : "Nobody to print in that group."); return; }
        string path = Path.Combine(Path.GetTempPath(), labels ? "ContactHawk mailing labels.html" : "ContactHawk address list.html");
        File.WriteAllText(path, labels ? PrintPages.Labels(people) : PrintPages.List(people, Groups.Title(Key(_printWhat))));
        if (SelfTest.IsRunning || Screenshots.IsRunning) return;
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { Toaster.Show("Couldn't open the page: " + ex.Message); }
    }
}

/// <summary>Printable pages (opened in the browser).</summary>
public static class PrintPages
{
    private static string H(string? s) => WebUtility.HtmlEncode(s ?? "").Replace("\n", "<br>");

    public static string List(IReadOnlyList<Contact> people, string title)
    {
        var sb = new StringBuilder();
        sb.Append($$"""
            <!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><title>{{H(title)}} · ContactHawk</title>
            <style>
              body { font-family: "Segoe UI", sans-serif; color: #17152E; margin: 32px; }
              h1 { margin: 0 0 4px; color: #5A48D8; } .muted { color: #625E80; margin: 0 0 22px; }
              .grid { columns: 2; column-gap: 32px; }
              .c { break-inside: avoid; border-bottom: 1px solid #DEDCF0; padding: 10px 0; }
              .n { font-weight: 600; font-size: 15px; } .s { color: #625E80; font-size: 12.5px; } .d { font-size: 13px; margin-top: 3px; }
              .l { color: #625E80; display: inline-block; min-width: 64px; }
              .letter { font-weight: 700; color: #5A48D8; margin: 14px 0 0; break-after: avoid; }
              @media print { .noprint { display: none; } body { margin: 0; } }
            </style></head><body>
            <p class="noprint"><button onclick="window.print()">Print</button></p>
            <h1>{{H(title)}}</h1><p class="muted">{{people.Count}} contacts · printed {{DateTime.Now:MMMM d, yyyy}}</p><div class="grid">
            """);
        char? letter = null;
        foreach (var c in people)
        {
            char first = char.ToUpperInvariant(c.SortKey.FirstOrDefault('#'));
            if (first != letter) { letter = first; sb.Append($"<div class=\"letter\">{first}</div>"); }
            sb.Append($"<div class=\"c\"><div class=\"n\">{H(c.Name)}</div>");
            if (!c.IsBusiness && (c.JobTitle != null || c.Company != null)) sb.Append($"<div class=\"s\">{H(string.Join(" · ", new[] { c.JobTitle, c.Company }.Where(x => x != null)))}</div>");
            foreach (var p in c.Phones) sb.Append($"<div class=\"d\"><span class=\"l\">{H(p.Label)}</span> {H(p.Value)}</div>");
            foreach (var e in c.Emails) sb.Append($"<div class=\"d\"><span class=\"l\">{H(e.Label)}</span> {H(e.Value)}</div>");
            foreach (var a in c.Addresses) sb.Append($"<div class=\"d\"><span class=\"l\">{H(a.Label)}</span> {H(a.Value)}</div>");
            if (c.Birthday is DateTime b) sb.Append($"<div class=\"d\"><span class=\"l\">Birthday</span> {H(Dates.Pretty(b))}</div>");
            sb.Append("</div>");
        }
        sb.Append("</div></body></html>");
        return sb.ToString();
    }

    public static string Labels(IReadOnlyList<Contact> people)
    {
        var sb = new StringBuilder();
        sb.Append("""
            <!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><title>Mailing labels · ContactHawk</title>
            <style>
              @page { size: letter; margin: 0.5in 0.19in 0 0.19in; }
              body { margin: 0; font-family: "Segoe UI", sans-serif; font-size: 11pt; }
              .sheet { display: grid; grid-template-columns: repeat(3, 2.625in); column-gap: 0.125in; grid-auto-rows: 1in; }
              .label { padding: 0.12in 0.2in; overflow: hidden; line-height: 1.25; display: flex; flex-direction: column; justify-content: center; }
              .noprint { padding: 12px; font-family: "Segoe UI", sans-serif; }
              @media print { .noprint { display: none; } }
            </style></head><body>
            <div class="noprint"><button onclick="window.print()">Print</button> Print at 100% (no scaling) on 30-per-sheet labels.</div>
            <div class="sheet">
            """);
        foreach (var c in people)
            foreach (var a in c.Addresses.Take(1))
                sb.Append($"<div class=\"label\"><div>{H(c.FullName)}</div><div>{H(a.Value)}</div></div>");
        sb.Append("</div></body></html>");
        return sb.ToString();
    }
}

/// <summary>Shows what's in a contact file before importing it, and how to handle people who are already there.</summary>
public sealed class ImportDialog : DialogShell
{
    private readonly IReadOnlyList<ImportedContact> _items;
    private readonly WrapPanel _mode = new();
    private readonly ComboBox _group = new();
    private readonly CheckBox _makeGroups = new();

    public ImportResult? Result { get; private set; }

    public ImportDialog(IReadOnlyList<ImportedContact> items, string fileName)
        : base("Import contacts", fileName, allowDelete: false, $"Import {items.Count}", width: 600)
    {
        _items = items;
        HeaderGlyph = Ic.Import;
        string country = App.Settings.PhoneCountry;
        var existing = AddressBook.Contacts;
        int dupes = items.Count(i => Importer.Existing(i.Contact, existing, country) != null);
        int withPhotos = items.Count(i => i.Contact.Photo != null);

        var summary = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
        summary.Children.Add(Ui.Badge($"{items.Count} contact{(items.Count == 1 ? "" : "s")}", "Brush.Accent", "Brush.AccentSoft", Ic.People).Also(b => b.Margin = new Thickness(0, 0, 8, 6)));
        if (dupes > 0) summary.Children.Add(Ui.Badge($"{dupes} already in your contacts", "Brush.Warn", "Brush.WarnSoft", Ic.Merge).Also(b => b.Margin = new Thickness(0, 0, 8, 6)));
        if (withPhotos > 0) summary.Children.Add(Ui.Badge($"{withPhotos} with photos", "Brush.Positive", "Brush.PositiveSoft", Ic.Person).Also(b => b.Margin = new Thickness(0, 0, 8, 6)));
        Body.Children.Add(summary);

        var list = new StackPanel();
        foreach (var (c, _) in items.Take(8))
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var match = Importer.Existing(c, existing, country);
            if (match != null) row.Children.Add(Ui.Text($"matches {match.Name}", muted: true, size: 12).Also(t => DockPanel.SetDock(t, Dock.Right)));
            row.Children.Add(Ui.Avatar(c, 26).Also(a => { a.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(a, Dock.Left); }));
            row.Children.Add(Ui.Text($"{c.Name}  ·  {c.Subtitle}", size: 13));
            list.Children.Add(row);
        }
        if (items.Count > 8) list.Children.Add(Ui.Text($"…and {items.Count - 8} more", muted: true, size: 12).Also(t => t.Margin = new Thickness(36, 4, 0, 0)));
        Body.Children.Add(Ui.Card(list, new Thickness(14, 10, 14, 10)).Also(c => c.Margin = new Thickness(0, 0, 0, 16)));

        string g = "dup" + Guid.NewGuid().ToString("N");
        foreach (var (mode, label) in new[] { (DuplicateMode.Merge, "Merge them (add any new details)"), (DuplicateMode.Skip, "Skip them"), (DuplicateMode.AddAnyway, "Add them anyway") })
            _mode.Children.Add(new RadioButton { Style = Ui.S("ChipRadio"), Content = label, Tag = mode, GroupName = g, IsChecked = mode == DuplicateMode.Merge });
        if (dupes > 0) AddField("People you already have", _mode);

        _group.Items.Add(new ComboBoxItem { Content = "No group", Tag = null });
        foreach (var grp in AddressBook.AllGroups.Where(x => !x.IsSmart).OrderBy(x => x.Name)) _group.Items.Add(new ComboBoxItem { Content = grp.Name, Tag = grp.Id });
        _group.SelectedIndex = 0;
        System.Windows.Automation.AutomationProperties.SetName(_group, "Put them in a group");
        AddField("Put them all in a group", _group);

        var fileGroups = items.SelectMany(i => i.GroupNames).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        _makeGroups.Content = $"Use the file's groups too ({string.Join(", ", fileGroups.Take(4))}{(fileGroups.Count > 4 ? "…" : "")})";
        _makeGroups.IsChecked = true;
        if (fileGroups.Count > 0) Body.Children.Add(_makeGroups.Also(c => c.Margin = new Thickness(0, 0, 0, 12)));
    }

    protected override string? TrySave()
    {
        var mode = _mode.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag is DuplicateMode m ? m : DuplicateMode.Merge;
        string? group = (_group.SelectedItem as ComboBoxItem)?.Tag as string;
        Result = Importer.Apply(_items, mode, group, _makeGroups.IsChecked == true, App.Settings.PhoneCountry);
        return null;
    }
}
