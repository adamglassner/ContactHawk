using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using ContactHawk.Models;
using ContactHawk.Services;

namespace ContactHawk.Views;

/// <summary>
/// Add or edit a contact: photo, name, company and job, phone numbers, emails, addresses and websites (as many as you
/// like, each with a label), birthday and anniversary (the year is optional), related people, groups, notes and
/// favorite. Works on a copy, so Cancel changes nothing.
/// </summary>
public sealed class ContactEditor : DialogShell
{
    public static readonly string[] PhoneLabels = ["Mobile", "Home", "Work", "Main", "Work fax", "Pager", "Other"];
    public static readonly string[] EmailLabels = ["Personal", "Work", "School", "Other"];
    public static readonly string[] AddressLabels = ["Home", "Work", "Mailing", "Other"];
    public static readonly string[] RelationLabels = ["Spouse", "Partner", "Child", "Parent", "Sibling", "Relative", "Friend", "Assistant", "Manager", "Other"];

    private readonly Contact _work;
    private readonly TextBox _first = new(), _last = new(), _nick = new(), _company = new(), _job = new();
    private readonly TextBox _notes = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 76, VerticalContentAlignment = VerticalAlignment.Top };
    private readonly CheckBox _favorite = new() { Content = "Favorite" };
    private readonly CheckBox _business = new() { Content = "This is a business (show it by the company name)" };
    private readonly StackPanel _phones = new(), _emails = new(), _addresses = new(), _websites = new(), _related = new();
    private readonly DateInput _birthday, _anniversary;
    private readonly WrapPanel _groups = new();
    private readonly ComboBox _book = new();
    private readonly Border _photo = new() { Width = 84, Height = 84, CornerRadius = new CornerRadius(42) };
    private readonly Button _removePhoto;

    /// <summary>The edited copy (valid after Save).</summary>
    public Contact Result => _work;

    public bool IsNew { get; }

    public ContactEditor(Contact? existing, string? presetGroup = null, bool isMyCard = false)
        : base(isMyCard ? (existing == null ? "Make my card" : "Edit my card") : existing == null ? "New contact" : "Edit contact",
               isMyCard ? "Your own details, to keep and share." : existing == null ? "Add someone to your address book." : $"Changing {existing.FullName}.",
               allowDelete: existing != null, existing == null ? "Add contact" : "Save", width: 680)
    {
        IsNew = existing == null;
        _work = existing?.Clone() ?? new Contact();
        if (existing == null && presetGroup != null && Groups.Find(presetGroup) is { IsSmart: false }) _work.Groups.Add(presetGroup);
        if (existing == null && presetGroup == "favorites") _work.Favorite = true;
        if (existing == null && presetGroup == "businesses") _work.Business = true;
        HeaderGlyph = IsNew ? Ic.PersonAdd : Ic.Pencil;

        // ----- Photo + names -----
        var top = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        var photoCol = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
        photoCol.Children.Add(_photo);
        var choose = new Button { Style = Ui.S("LinkButton"), Content = "Choose photo…", Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        choose.Click += (_, _) => ChoosePhoto();
        photoCol.Children.Add(choose);
        _removePhoto = new Button { Style = Ui.S("LinkButton"), Content = "Remove photo", HorizontalAlignment = HorizontalAlignment.Left };
        _removePhoto.Click += (_, _) => { _work.Photo = null; ShowPhoto(); };
        photoCol.Children.Add(_removePhoto);
        top.Children.Add(photoCol.At(0));

        var names = new Grid();
        names.ColumnDefinitions.Add(new ColumnDefinition());
        names.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        names.ColumnDefinitions.Add(new ColumnDefinition());
        names.RowDefinitions.Add(new RowDefinition());
        names.RowDefinitions.Add(new RowDefinition());
        names.Children.Add(Field("First name", _first).At(0, 0));
        names.Children.Add(Field("Last name", _last).At(2, 0));
        names.Children.Add(Field("Company", _company).At(0, 1));
        names.Children.Add(Field("Job title", _job).At(2, 1));
        top.Children.Add(names.At(1));
        Body.Children.Add(top);
        _business.IsChecked = _work.IsBusiness && !string.IsNullOrWhiteSpace(_work.Company) || _work.Business;
        _business.Margin = new Thickness(0, 0, 0, 14);
        _business.ToolTip = "Businesses show by their company name, with the person's name (if any) as who you deal with there.";
        Body.Children.Add(_business);
        Body.Children.Add(Field("Nickname", _nick));

        _first.Text = _work.First; _last.Text = _work.Last; _nick.Text = _work.Nickname ?? "";
        _company.Text = _work.Company ?? ""; _job.Text = _work.JobTitle ?? "";
        foreach (var (box, label) in new[] { (_first, "First name"), (_last, "Last name"), (_nick, "Nickname"), (_company, "Company"), (_job, "Job title") })
            System.Windows.Automation.AutomationProperties.SetName(box, label);
        _first.TextChanged += (_, _) => ShowPhoto();
        _last.TextChanged += (_, _) => ShowPhoto();
        _company.TextChanged += (_, _) => ShowPhoto();
        _business.Checked += (_, _) => ShowPhoto();
        _business.Unchecked += (_, _) => ShowPhoto();
        ShowPhoto();

        // ----- Repeating details -----
        Section("Phone numbers", _phones, "Add phone number", () => AddLabeledRow(_phones, PhoneLabels, "Mobile", "", false));
        foreach (var p in _work.Phones) AddLabeledRow(_phones, PhoneLabels, p.Label, p.Value, false);
        Section("Email addresses", _emails, "Add email address", () => AddLabeledRow(_emails, EmailLabels, "Personal", "", false));
        foreach (var e in _work.Emails) AddLabeledRow(_emails, EmailLabels, e.Label, e.Value, false);
        Section("Addresses", _addresses, "Add address", () => AddLabeledRow(_addresses, AddressLabels, "Home", "", true));
        foreach (var a in _work.Addresses) AddLabeledRow(_addresses, AddressLabels, a.Label, a.Value, true);
        Section("Websites", _websites, "Add website", () => AddWebsiteRow(""));
        foreach (var w in _work.Websites) AddWebsiteRow(w);
        if (IsNew && _work.Phones.Count == 0) AddLabeledRow(_phones, PhoneLabels, "Mobile", "", false);
        if (IsNew && _work.Emails.Count == 0) AddLabeledRow(_emails, EmailLabels, "Personal", "", false);

        // ----- Dates -----
        _birthday = new DateInput(_work.Birthday, "Birthday");
        _anniversary = new DateInput(_work.Anniversary, "Anniversary");
        var dates = new Grid();
        dates.ColumnDefinitions.Add(new ColumnDefinition());
        dates.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        dates.ColumnDefinitions.Add(new ColumnDefinition());
        dates.Children.Add(Field("Birthday", _birthday).At(0));
        dates.Children.Add(Field("Anniversary", _anniversary).At(2));
        Body.Children.Add(dates);
        Body.Children.Add(Ui.Wrap("Leave the year empty if you don't know it.", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, -8, 0, 14)));

        Section("Related people", _related, "Add related person", () => AddRelationRow("Spouse", ""));
        foreach (var r in _work.Related) AddRelationRow(r.Label, r.Name);

        // ----- Groups -----
        var plain = AddressBook.AllGroups.Where(g => !g.IsSmart).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        foreach (var g in plain)
            _groups.Children.Add(new CheckBox { Content = g.Name, Tag = g.Id, IsChecked = _work.Groups.Contains(g.Id), Margin = new Thickness(0, 2, 18, 6) });
        if (plain.Count == 0) _groups.Children.Add(Ui.Text("No groups yet. Make one on the Groups page.", muted: true));
        AddField("Groups", _groups, "Smart groups fill themselves, so they aren't listed here.");

        // ----- Where it's kept (when this PC syncs with a ContactHawk Server) -----
        if (SyncService.IsConnected)
        {
            _book.Items.Add(new ComboBoxItem { Content = "On this PC only (not synced)", Tag = null });
            string? current = IsNew ? SyncService.DefaultBook : _work.BookId;
            foreach (var b in SyncService.Books.Where(b => b.CanEdit || b.Id == current))
                _book.Items.Add(new ComboBoxItem { Content = b.Personal ? "My contacts (synced)" : $"{b.Name} (shared with {b.Members - 1} other{(b.Members == 2 ? "" : "s")})", Tag = b.Id });
            _book.SelectedItem = _book.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string?)i.Tag == current) ?? _book.Items[0];
            System.Windows.Automation.AutomationProperties.SetName(_book, "Address book");
            AddField("Address book", _book, "Shared address books are seen by everyone the server's admin added to them.");
        }

        _notes.Text = _work.Notes;
        System.Windows.Automation.AutomationProperties.SetName(_notes, "Notes");
        AddField("Notes", _notes);
        _favorite.IsChecked = _work.Favorite;
        Body.Children.Add(_favorite.Also(f => f.Margin = new Thickness(0, 0, 0, 10)));

        Loaded += (_, _) => (_first.Text.Length == 0 && _company.Text.Length > 0 ? _company : _first).Focus();
    }

    // ----- Building blocks -----

    private static StackPanel Field(string label, UIElement input)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        sp.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        sp.Children.Add(input);
        return sp;
    }

    private void Section(string title, StackPanel rows, string addText, Action add)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        sp.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        sp.Children.Add(rows);
        var b = new Button { Style = Ui.S("LinkButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 0) };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Ui.Icon(Ic.Add, 12, "Brush.Accent").Also(i => i.Margin = new Thickness(0, 0, 6, 0)));
        row.Children.Add(new TextBlock { Text = addText });
        b.Content = row;
        b.Click += (_, _) => add();
        sp.Children.Add(b);
        Body.Children.Add(sp);
    }

    private static ComboBox LabelCombo(string[] labels, string current)
    {
        var combo = new ComboBox();
        string[] options = labels.Contains(current) || string.IsNullOrEmpty(current) ? labels : labels.Prepend(current).ToArray();
        foreach (var l in options) combo.Items.Add(l);
        combo.SelectedItem = options.Contains(current) ? current : options[0];
        System.Windows.Automation.AutomationProperties.SetName(combo, "Label");
        return combo;
    }

    private static Button RemoveButton(StackPanel rows, FrameworkElement row)
    {
        var b = new Button { Style = Ui.S("BaseButton"), Padding = new Thickness(8), MinHeight = 34, MinWidth = 34, ToolTip = "Remove", Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        b.Content = Ui.Icon(Ic.Dismiss, 12, "Brush.TextMuted");
        System.Windows.Automation.AutomationProperties.SetName(b, "Remove");
        b.Click += (_, _) => rows.Children.Remove(row);
        return b;
    }

    private void AddLabeledRow(StackPanel rows, string[] labels, string label, string value, bool multiline)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var combo = LabelCombo(labels, label);
        combo.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(combo.At(0));
        var box = new TextBox { Text = value };
        if (multiline) { box.AcceptsReturn = true; box.TextWrapping = TextWrapping.Wrap; box.MinHeight = 58; box.VerticalContentAlignment = VerticalAlignment.Top; }
        System.Windows.Automation.AutomationProperties.SetName(box, labels == PhoneLabels ? "Phone number" : labels == EmailLabels ? "Email address" : "Address");
        grid.Children.Add(box.At(2));
        grid.Children.Add(RemoveButton(rows, grid).At(3));
        grid.Tag = (combo, box);
        rows.Children.Add(grid);
        if (IsLoaded && value.Length == 0) box.Focus();
    }

    private void AddWebsiteRow(string value)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var box = new TextBox { Text = value };
        System.Windows.Automation.AutomationProperties.SetName(box, "Website");
        grid.Children.Add(box.At(0));
        grid.Children.Add(RemoveButton(_websites, grid).At(1));
        grid.Tag = box;
        _websites.Children.Add(grid);
        if (IsLoaded && value.Length == 0) box.Focus();
    }

    private void AddRelationRow(string label, string name)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var combo = LabelCombo(RelationLabels, label);
        grid.Children.Add(combo.At(0));
        var box = new TextBox { Text = name };
        System.Windows.Automation.AutomationProperties.SetName(box, "Name");
        grid.Children.Add(box.At(2));
        grid.Children.Add(RemoveButton(_related, grid).At(3));
        grid.Tag = (combo, box);
        _related.Children.Add(grid);
        if (IsLoaded && name.Length == 0) box.Focus();
    }

    // ----- Photo -----

    private void ShowPhoto()
    {
        var preview = new Contact { Id = _work.Id, First = _first.Text.Trim(), Last = _last.Text.Trim(), Company = _company.Text.Trim(), Photo = _work.Photo, Business = _business.IsChecked == true };
        var avatar = Ui.Avatar(preview, 84);
        _photo.Background = avatar.Background;
        var child = avatar.Child;
        avatar.Child = null;
        _photo.Child = child;
        _removePhoto.Visibility = _work.Photo == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ChoosePhoto()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose a photo",
            Filter = "Pictures (*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff)|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff|All files (*.*)|*.*",
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            _work.Photo = Photos.FromFile(dlg.FileName);
            ShowPhoto();
            ShowError(null);
        }
        catch (Exception ex)
        {
            ShowError("That picture couldn't be opened: " + ex.Message);
        }
    }

    // ----- Saving -----

    private static IEnumerable<Labeled> Read(StackPanel rows) =>
        rows.Children.OfType<Grid>().Select(g => g.Tag).OfType<ValueTuple<ComboBox, TextBox>>()
            .Select(t => new Labeled(t.Item1.SelectedItem as string ?? "Other", t.Item2.Text.Trim()))
            .Where(l => l.Value.Length > 0);

    /// <summary>Fills the editor from code (self-test).</summary>
    public void Fill(string first, string last, string? phone = null, string? email = null, string? company = null)
    {
        _first.Text = first; _last.Text = last; _company.Text = company ?? "";
        _phones.Children.Clear(); _emails.Children.Clear();
        if (phone != null) AddLabeledRow(_phones, PhoneLabels, "Mobile", phone, false);
        if (email != null) AddLabeledRow(_emails, EmailLabels, "Personal", email, false);
    }

    /// <summary>Runs the same checks as the Save button (self-test). Returns the error, or null.</summary>
    public string? Validate() => TrySave();

    protected override string? TrySave()
    {
        string first = _first.Text.Trim(), last = _last.Text.Trim(), company = _company.Text.Trim();
        if (first.Length == 0 && last.Length == 0 && company.Length == 0) return "Give them a name, or a company for a business.";
        bool business = _business.IsChecked == true;
        if (business && company.Length == 0) return "Type the business's name in Company.";

        var emails = Read(_emails).ToList();
        if (emails.FirstOrDefault(e => !e.Value.Contains('@') || e.Value.Contains(' ')) is Labeled bad)
            return $"“{bad.Value}” doesn't look like an email address.";
        var phones = Read(_phones).ToList();
        if (phones.FirstOrDefault(p => p.Value.Count(char.IsDigit) < 3) is Labeled badPhone)
            return $"“{badPhone.Value}” doesn't look like a phone number.";

        if (_birthday.Read(out var birthday) is string bErr) return "Birthday: " + bErr;
        if (_anniversary.Read(out var anniversary) is string aErr) return "Anniversary: " + aErr;

        _work.Business = business;
        _work.First = first;
        _work.Last = last;
        _work.Company = company.Length > 0 ? company : null;
        _work.JobTitle = _job.Text.Trim() is { Length: > 0 } j ? j : null;
        _work.Nickname = _nick.Text.Trim() is { Length: > 0 } n ? n : null;
        _work.Phones = phones;
        _work.Emails = emails;
        _work.Addresses = Read(_addresses).ToList();
        _work.Websites = _websites.Children.OfType<Grid>().Select(g => (g.Tag as TextBox)?.Text.Trim() ?? "").Where(w => w.Length > 0).ToList();
        _work.Birthday = birthday;
        _work.Anniversary = anniversary;
        _work.Related = _related.Children.OfType<Grid>().Select(g => g.Tag).OfType<ValueTuple<ComboBox, TextBox>>()
            .Select(t => new Relation(t.Item1.SelectedItem as string ?? "Other", t.Item2.Text.Trim())).Where(r => r.Name.Length > 0).ToList();
        var smartOrMissing = _work.Groups.Where(id => _groups.Children.OfType<CheckBox>().All(cb => (string)cb.Tag != id));
        _work.Groups = _groups.Children.OfType<CheckBox>().Where(cb => cb.IsChecked == true).Select(cb => (string)cb.Tag).Concat(smartOrMissing).Distinct().ToList();
        _work.Notes = _notes.Text.Trim();
        if (SyncService.IsConnected && _book.SelectedItem is ComboBoxItem bookItem) _work.BookId = bookItem.Tag as string;
        _work.Favorite = _favorite.IsChecked == true;
        return null;
    }
}

/// <summary>A month, a day and an optional year.</summary>
public sealed class DateInput : Grid
{
    private readonly ComboBox _month = new(), _day = new();
    private readonly TextBox _year = new() { MaxLength = 4 };

    public DateInput(DateTime? value, string name)
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.8, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _month.Items.Add("Month");
        for (int m = 1; m <= 12; m++) _month.Items.Add(CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(m));
        _day.Items.Add("Day");
        for (int d = 1; d <= 31; d++) _day.Items.Add(d.ToString());
        _month.SelectedIndex = value?.Month ?? 0;
        _day.SelectedIndex = value?.Day ?? 0;
        _year.Text = value is DateTime v && Dates.HasYear(v) ? v.Year.ToString() : "";
        System.Windows.Automation.AutomationProperties.SetName(_month, name + " month");
        System.Windows.Automation.AutomationProperties.SetName(_day, name + " day");
        System.Windows.Automation.AutomationProperties.SetName(_year, name + " year");
        _year.ToolTip = "Year (optional)";
        Children.Add(_month.At(0));
        Children.Add(_day.At(2));
        Children.Add(_year.At(4));
    }

    /// <summary>Sets the date from code (self-test).</summary>
    public void Set(int month, int day, int? year)
    {
        _month.SelectedIndex = month;
        _day.SelectedIndex = day;
        _year.Text = year?.ToString() ?? "";
    }

    /// <summary>Reads the date: null value when nothing is picked. Returns an error message, or null.</summary>
    public string? Read(out DateTime? value)
    {
        value = null;
        int m = _month.SelectedIndex, d = _day.SelectedIndex;
        string y = _year.Text.Trim();
        if (m == 0 && d == 0 && y.Length == 0) return null;
        if (m == 0 || d == 0) return "pick both the month and the day.";
        int year = Dates.NoYear;
        if (y.Length > 0)
        {
            if (!int.TryParse(y, out year) || year < 1900 || year > DateTime.Today.Year) return $"the year should be between 1900 and {DateTime.Today.Year}.";
        }
        int daysIn = DateTime.DaysInMonth(year, m);
        if (d > daysIn) return $"{CultureInfo.CurrentCulture.DateTimeFormat.GetMonthName(m)} only has {daysIn} days{(year != Dates.NoYear ? $" in {year}" : "")}.";
        value = new DateTime(year, m, d);
        return null;
    }
}
