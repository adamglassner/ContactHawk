using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using ContactHawk.Models;
using ContactHawk.Services;

namespace ContactHawk.Views;

/// <summary>Settings: how names show and sort, where the address book is kept (and backups), birthday reminders,
/// phone numbers, appearance and shortcuts. Changes save as soon as they're made.</summary>
public sealed class SettingsView : UserControl
{
    public SettingsView()
    {
        var root = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 22) };
        var tile = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 16, 0) };
        tile.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
        tile.Child = Ui.Icon(Ic.Settings, 24, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center);
        header.Children.Add(tile);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = "Settings", Style = Ui.S("PageTitle") });
        titles.Children.Add(new TextBlock { Text = "Changes are saved as you make them.", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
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

        var s = App.Settings;

        // ----- Names -----
        var names = Section(Ic.Person, "Names");
        var yourName = new TextBox { Text = s.YourName ?? "", MinWidth = 200 };
        System.Windows.Automation.AutomationProperties.SetName(yourName, "Your name");
        yourName.LostFocus += (_, _) => { s.YourName = yourName.Text.Trim().Length > 0 ? yourName.Text.Trim() : null; s.Save(); };
        names.Children.Add(Row("Your name", "Used for the greeting on Home. Leave it empty for just “Good evening”.", yourName));
        names.Children.Add(Row("Show names as", null, Chips(new[] { (false, "Maya Chen"), (true, "Chen, Maya") }, s.LastNameFirst, v =>
        {
            s.LastNameFirst = v; s.Save(); NameFormat.LastFirst = v; AddressBook.Refresh();
        })));
        names.Children.Add(Row("Sort by", null, Chips(new[] { ("last", "Last name"), ("first", "First name"), ("company", "Company") }, s.SortBy, v =>
        {
            s.SortBy = v; s.Save(); NameFormat.SortBy = v; AddressBook.Refresh();
        })));
        left.Children.Add(Card(names));

        // ----- Address book file -----
        var file = Section(Ic.Laptop, "Where your contacts are kept");
        if (AddressBook.Problem != null)
            file.Children.Add(Ui.Badge(AddressBook.Problem, "Brush.Warn", "Brush.WarnSoft", Ic.Warning).Also(b => { b.Margin = new Thickness(0, 0, 0, 10); ((TextBlock)((StackPanel)b.Child).Children[1]).TextWrapping = TextWrapping.Wrap; }));
        file.Children.Add(Row("On this PC", AddressBook.InMemory ? "The sample address book (in memory only)." : AddressBook.FilePath, null));
        if (AddressBook.LastSaved is DateTime saved) file.Children.Add(Ui.Text($"Last saved {saved:h:mm tt}", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, -6, 0, 10)));
        var buttons = new WrapPanel();
        var open = MakeButton(Ic.FolderOpen, "Open folder");
        open.IsEnabled = File.Exists(AddressBook.FilePath);
        open.Click += (_, _) => { try { Process.Start("explorer.exe", $"/select,\"{AddressBook.FilePath}\""); } catch { } };
        buttons.Children.Add(open);
        var move = MakeButton(Ic.Folder, "Move…");
        move.Click += (_, _) => MoveFile();
        buttons.Children.Add(move);
        var backup = MakeButton(Ic.Save, "Back up now…");
        backup.Click += (_, _) => Backup();
        buttons.Children.Add(backup);
        var restore = MakeButton(Ic.History, "Restore a backup…");
        restore.Click += (_, _) => RestoreBackup();
        buttons.Children.Add(restore);
        foreach (var b in buttons.Children.OfType<Button>()) b.Margin = new Thickness(0, 0, 8, 8);
        file.Children.Add(buttons);
        file.Children.Add(Ui.Wrap("Nothing leaves this PC unless you connect a ContactHawk Server (Devices & sync). The previous version is always kept next to the file as addressbook.json.bak; SafeHawk can back up the folder too.", muted: true, size: 12, lineHeight: 17).Also(t => t.Margin = new Thickness(0, 4, 0, 0)));
        var sample = MakeButton(Ic.People, "Add the sample contacts");
        sample.Margin = new Thickness(0, 12, 0, 0);
        sample.HorizontalAlignment = HorizontalAlignment.Left;
        sample.ToolTip = "Adds 28 made-up people and businesses so you can try things out. Delete them any time.";
        sample.Click += (_, _) =>
        {
            if (!Prompts.Confirm("Add the sample contacts?", "28 made-up people and businesses (and their groups) are added to your address book so you can try ContactHawk out. You can delete them any time.", "Add them", danger: false)) return;
            int n = AddressBook.AddSample();
            Toaster.Show($"{n} sample contacts added.");
        };
        file.Children.Add(sample);
        left.Children.Add(Card(file));

        // ----- Birthdays -----
        var birthdays = Section(Ic.Cake, "Birthdays & anniversaries");
        birthdays.Children.Add(Toggle("Remind me when ContactHawk starts", s.Reminders, v => { s.Reminders = v; s.Save(); }));
        birthdays.Children.Add(Row("Look ahead", "Birthdays and anniversaries this many days away are mentioned (once a day).",
            Combo(new[] { (0, "Today only"), (1, "1 day"), (3, "3 days"), (7, "1 week"), (14, "2 weeks"), (30, "1 month") }, s.ReminderDays, v => { s.ReminderDays = v; s.Save(); })));
        right.Children.Add(Card(birthdays));

        // ----- Phone numbers -----
        var phones = Section(Ic.Call, "Phone numbers");
        phones.Children.Add(Row("Your country", "Used when tidying phone numbers in Merge & clean up.",
            Combo(PhoneFormat.Countries.Select(c => (c.Code, $"{c.Name} (+{c.Code})")).ToArray(), s.PhoneCountry, v => { s.PhoneCountry = v; s.Save(); })));
        right.Children.Add(Card(phones));

        // ----- Appearance -----
        var look = Section(Ic.Sun, "Appearance");
        var themes = new WrapPanel();
        foreach (var (key, label) in new[] { (AppTheme.System, "Match Windows"), (AppTheme.Light, "Light"), (AppTheme.Dark, "Dark") })
        {
            var r = new RadioButton { Style = Ui.S("ChipRadio"), Content = label, GroupName = "Theme", IsChecked = s.Theme == key };
            var k = key;
            r.Checked += (_, _) => App.SetThemePreference(k);
            themes.Children.Add(r);
        }
        look.Children.Add(Row("Theme", null, themes));
        right.Children.Add(Card(look));

        // ----- Shortcuts -----
        var keys = Section(Ic.Keyboard, "Keyboard shortcuts");
        foreach (var (k, what) in new[]
        {
            ("Ctrl+N", "New contact"), ("Ctrl+E", "Edit the selected contact"), ("Delete", "Move the selected contact to the Trash"),
            ("Ctrl+F", "Search"), ("Ctrl+Shift+E", "Copy their email"), ("Ctrl+Shift+P", "Copy their phone number"),
            ("Ctrl+B", "Birthdays"), ("Ctrl+I", "Import"), ("Ctrl+,", "Settings"),
        })
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            row.Children.Add(Ui.Text(k, size: 12.5, weight: FontWeights.SemiBold).Also(t => { t.Width = 110; DockPanel.SetDock(t, Dock.Left); }));
            row.Children.Add(Ui.Text(what, muted: true, size: 12.5));
            keys.Children.Add(row);
        }
        right.Children.Add(Card(keys));

        var about = Section(Ic.Info, "About");
        about.Children.Add(Ui.Text($"ContactHawk {App.VersionText}", size: 13.5, weight: FontWeights.SemiBold));
        about.Children.Add(Ui.Text("© 2026 Bytehawk Studio · Free and open source (MIT)", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 3, 0, 0)));
        right.Children.Add(Card(about));

        Content = root;
    }

    private static void MoveFile()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Move the address book",
            FileName = "addressbook.json",
            Filter = "ContactHawk address book (*.json)|*.json",
            InitialDirectory = Path.GetDirectoryName(AddressBook.FilePath),
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            AddressBook.MoveTo(dlg.FileName);
            Toaster.Show("Address book moved.");
            MainWindow.Instance?.GoTo("settings", force: true);
        }
        catch (Exception ex)
        {
            Prompts.Info("Couldn't move it", ex.Message, Ic.Warning);
        }
    }

    private static void Backup()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Back up the address book",
            FileName = $"ContactHawk backup {DateTime.Now:yyyy-MM-dd}.json",
            Filter = "ContactHawk address book (*.json)|*.json",
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            AddressBookStore.Write(dlg.FileName, AddressBook.Data);
            Toaster.Show($"Backed up {AddressBook.Contacts.Count} contacts.");
        }
        catch (Exception ex)
        {
            Prompts.Info("Couldn't back up", ex.Message, Ic.Warning);
        }
    }

    private static void RestoreBackup()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Restore a backup", Filter = "ContactHawk address book (*.json;*.bak)|*.json;*.bak|All files (*.*)|*.*" };
        if (dlg.ShowDialog() != true) return;
        AddressBookFile backup;
        try { backup = AddressBookStore.Read(dlg.FileName); }
        catch (Exception ex) { Prompts.Info("Couldn't open that backup", ex.Message, Ic.Warning); return; }
        int n = backup.Contacts.Count(c => c.Deleted == null);
        if (!Prompts.Confirm("Restore this backup?", $"Your address book is replaced with the backup's {n} contacts and {backup.Groups.Count(g => !g.Deleted)} groups. Your current address book is kept as addressbook.json.bak until the next change.", "Restore")) return;
        AddressBook.Replace(backup);
        Toaster.Show($"Backup restored: {n} contacts.");
        MainWindow.Instance?.GoTo("settings", force: true);
    }

    // ----- Building blocks -----

    private static StackPanel Section(string glyph, string title)
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(glyph, title));
        return sp;
    }

    private static Border Card(StackPanel content) => Ui.Card(content).Also(c => c.Margin = new Thickness(0, 0, 0, 16));

    private static FrameworkElement Row(string label, string? note, UIElement? control)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 4, 0, 10) };
        if (control != null)
        {
            if (control is FrameworkElement fe) { fe.VerticalAlignment = VerticalAlignment.Center; fe.Margin = new Thickness(14, 0, 0, 0); }
            DockPanel.SetDock(control, Dock.Right);
            dock.Children.Add(control);
        }
        var sp = new StackPanel();
        sp.Children.Add(Ui.Text(label, size: 13.5, weight: FontWeights.SemiBold));
        if (note != null) sp.Children.Add(Ui.Wrap(note, muted: true, size: 12, lineHeight: 17).Also(t => t.Margin = new Thickness(0, 2, 0, 0)));
        dock.Children.Add(sp);
        return dock;
    }

    private static WrapPanel Chips<T>((T Value, string Label)[] options, T current, Action<T> set)
    {
        var wrap = new WrapPanel();
        string group = Guid.NewGuid().ToString("N");
        foreach (var (v, l) in options)
        {
            var r = new RadioButton { Style = Ui.S("ChipRadio"), Content = l, GroupName = group, IsChecked = Equals(v, current) };
            var value = v;
            r.Checked += (_, _) => set(value);
            wrap.Children.Add(r);
        }
        return wrap;
    }

    private static CheckBox Toggle(string label, bool value, Action<bool> set)
    {
        var c = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0, 4, 0, 6) };
        c.Checked += (_, _) => set(true);
        c.Unchecked += (_, _) => set(false);
        return c;
    }

    private static ComboBox Combo<T>((T Value, string Label)[] options, T current, Action<T> set)
    {
        var c = new ComboBox { MinWidth = 170 };
        foreach (var (v, l) in options) c.Items.Add(new ComboBoxItem { Content = l, Tag = v });
        c.SelectedIndex = Math.Max(0, Array.FindIndex(options, o => Equals(o.Value, current)));
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem { Tag: T v }) set(v); };
        return c;
    }

    private static Button MakeButton(string glyph, string text)
    {
        var b = new Button { Style = Ui.S("GhostButton") };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Ui.Icon(glyph, 14).Also(i => i.Margin = new Thickness(0, 0, 8, 0)));
        row.Children.Add(new TextBlock { Text = text });
        b.Content = row;
        return b;
    }
}
