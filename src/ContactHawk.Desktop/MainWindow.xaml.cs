using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ContactHawk.Models;
using ContactHawk.Services;
using ContactHawk.Views;

namespace ContactHawk;

public partial class MainWindow : Window
{
    public static MainWindow? Instance { get; private set; }

    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(2.8) };

    /// <summary>The group the Contacts page shows ("all", "favorites", "family"…).</summary>
    public string Group { get; private set; } = "all";

    /// <summary>The contact the Contacts page shows on the right.</summary>
    public string? SelectedContactId { get; private set; }

    public MainWindow()
    {
        InitializeComponent();
        Instance = this;
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); HideToast(); };

        NavList.ItemsSource = ModuleCatalog.Sidebar;
        BuildGroupList();

        App.ThemeChanged += OnThemeChanged;
        SyncService.StatusChanged += OnSyncStatus;
        AddressBook.Changed += OnAddressBookChanged;
        SourceInitialized += (_, _) => SystemTheme.ApplyTitleBar(this, App.IsDark);
        UpdateThemeButton();
        RestorePlacement();

        Loaded += async (_, _) =>
        {
            if (SelfTest.IsRunning) { Application.Current.Shutdown(await SelfTest.RunAsync(this)); return; }
            if (Screenshots.IsRunning) { Application.Current.Shutdown(await Screenshots.RunAsync(this)); return; }
            if (AddressBook.Problem != null) Prompts.Info("About your address book", AddressBook.Problem, Ic.Warning);
            if (App.OpenRequest != null) OpenRequested(App.OpenRequest);
            await Dispatcher.InvokeAsync(ShowReminders, DispatcherPriority.ApplicationIdle);
        };
        // Contact files dropped anywhere on the window are imported.
        AllowDrop = true;
        Drop += (_, e) =>
        {
            if (e.Handled || e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
            foreach (var f in files.Where(f => Importer.Extensions.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant()))) ImportExportView.ImportFile(f);
            e.Handled = true;
        };

        GoTo(App.StartPage ?? "home");
        UpdateStorageCard();
    }

    // ----- Navigation -----

    private string? _currentKey;
    private bool _selecting;

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (_selecting) return; // GoTo is choosing the page itself
        if (sender is FrameworkElement { DataContext: ModuleInfo module } && module.Key != _currentKey)
            Show(module);
    }

    /// <summary>Selects a sidebar section (or Settings) by key. <paramref name="force"/> rebuilds the page even if it's showing.</summary>
    public void GoTo(string key, bool force = false)
    {
        var module = ModuleCatalog.Find(key) ?? ModuleCatalog.Home;
        // Selecting the sidebar item raises Nav_Checked; don't let that build the page a second time.
        _selecting = true;
        try
        {
            if (module == ModuleCatalog.Settings)
                foreach (var m in ModuleCatalog.Sidebar) m.IsSelected = false;
            else
                module.IsSelected = true;
        }
        finally { _selecting = false; }
        if (force || _currentKey != module.Key) Show(module);
    }

    private void Show(ModuleInfo module)
    {
        _currentKey = module.Key;
        FrameworkElement page = module.Key switch
        {
            "home" => new HomeView(),
            "contacts" => new ContactsView(Group, SelectedContactId),
            "me" => new MyCardView(),
            "birthdays" => new BirthdaysView(),
            "groups" => new GroupsView(),
            "trash" => new TrashView(),
            "import" => new ImportExportView(),
            "cleanup" => new CleanupView(),
            "links" => new LinksView(),
            "devices" => new DevicesView(),
            "settings" => new SettingsView(),
            _ => new ComingSoonView(module),
        };
        SetPage(page);
        BuildGroupList();
    }

    /// <summary>Opens the Contacts page on a group, optionally with someone selected.</summary>
    public void OpenGroup(string group, string? contactId = null)
    {
        Group = group;
        SelectedContactId = contactId;
        GoTo("contacts", force: true);
    }

    /// <summary>Opens someone's card on the Contacts page (in "All contacts" unless their group is showing).</summary>
    public void OpenContact(Contact c)
    {
        if (!Groups.Contains(c, Group)) Group = "all";
        OpenGroup(Group, c.Id);
    }

    /// <summary>The Contacts page reports what it's showing, so going back to it keeps the same place.</summary>
    public void Remember(string group, string? contactId)
    {
        bool changed = Group != group;
        Group = group;
        SelectedContactId = contactId;
        if (changed) BuildGroupList();
    }

    public object? CurrentPage => PageHost.Content is ScrollViewer { Content: ContentControl { Content: var inner } } ? inner : PageHost.Content;

    private void SetPage(FrameworkElement page)
    {
        // The Contacts page fills the window (its list and card scroll on their own); every other page scrolls with
        // the usual Hawkline margins.
        FrameworkElement host = page is ContactsView
            ? page
            : new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(40, 32, 40, 36),
                Focusable = false,
                Content = new ContentControl { MaxWidth = 1240, Content = page, Focusable = false },
            };
        PageHost.Content = host;
        if (SelfTest.IsRunning || Screenshots.IsRunning) return;

        // A short fade-and-rise so page changes feel smooth.
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        host.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        PageShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
    }

    private void BuildGroupList()
    {
        GroupList.Children.Clear();
        foreach (var g in Groups.All)
        {
            int count = AddressBook.Count(g.Key);
            bool current = g.Key == Group && _currentKey == "contacts";
            var row = new DockPanel();
            var n = new TextBlock { Text = count.ToString(), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
            n.SetResourceReference(TextBlock.ForegroundProperty, "Brush.SidebarMuted");
            DockPanel.SetDock(n, Dock.Right);
            row.Children.Add(n);
            var icon = Ui.Icon(g.Glyph, 15, current ? "Brush.Highlight" : null, filled: current);
            icon.Width = 30;
            row.Children.Add(icon);
            row.Children.Add(new TextBlock
            {
                Text = g.Title, FontSize = 14, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal,
            });
            var b = new Button
            {
                Style = (Style)FindResource("SidebarButton"), Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(14, 8, 14, 8),
                ToolTip = g.Group is { IsSmart: true } sg ? $"{g.Title} (smart group: {sg.RuleText}): {count} {(count == 1 ? "person" : "people")}" : $"{g.Title}: {count} {(count == 1 ? "person" : "people")}",
            };
            if (g.Group != null)
            {
                var grp = g.Group;
                var menu = new ContextMenu();
                var open = new MenuItem { Header = Ui.MenuHeader(Ic.People, "Open") };
                open.Click += (_, _) => OpenGroup(grp.Id);
                var add = new MenuItem { Header = Ui.MenuHeader(Ic.PersonAdd, "New contact in this group"), IsEnabled = !grp.IsSmart };
                add.Click += (_, _) => ContactActions.New(grp.Id);
                var edit = new MenuItem { Header = Ui.MenuHeader(Ic.Pencil, "Edit group…") };
                edit.Click += (_, _) => GroupsView.Edit(grp);
                var del = new MenuItem { Header = Ui.MenuHeader(Ic.Delete, "Delete group…") };
                del.Click += (_, _) => GroupsView.Delete(grp);
                menu.Items.Add(open); menu.Items.Add(add); menu.Items.Add(edit); menu.Items.Add(new Separator()); menu.Items.Add(del);
                b.ContextMenu = menu;
            }
            if (current)
            {
                b.SetResourceReference(BackgroundProperty, "Brush.SidebarSelected");
                b.SetResourceReference(ForegroundProperty, "Brush.SidebarText");
            }
            System.Windows.Automation.AutomationProperties.SetName(b, g.Title);
            var target = g.Key;
            b.Click += (_, _) => OpenGroup(target);
            GroupList.Children.Add(b);
        }
    }

    private void OnAddressBookChanged(object? sender, EventArgs e)
    {
        BuildGroupList();
        UpdateStorageCard();
        // The Contacts page refreshes itself; other pages are rebuilt so they show the change.
        if (_currentKey != null && CurrentPage is not ContactsView && CurrentPage is not SettingsView && ModuleCatalog.Find(_currentKey) is ModuleInfo m) Show(m);
    }

    /// <summary>Rebuilds the current page and the sidebar (after settings that change how everything looks).</summary>
    public void Refresh()
    {
        BuildGroupList();
        if (_currentKey != null && ModuleCatalog.Find(_currentKey) is ModuleInfo m) Show(m);
    }

    private void OnSyncStatus(object? sender, EventArgs e) => UpdateStorageCard();

    /// <summary>The note at the bottom of the sidebar: where contacts are kept and when they last saved or synced.</summary>
    public void UpdateStorageCard()
    {
        int n = AddressBook.Contacts.Count;
        StorageTitle.Text = SyncService.IsConnected ? "Synced with your server" : AddressBook.InMemory ? "Sample address book" : "Stored on this PC";
        SyncDetail.Text = SyncService.IsConnected
            ? $"{n} contact{(n == 1 ? "" : "s")} · {SyncService.StatusText}"
            : AddressBook.InMemory ? "Made-up contacts in memory only." : $"{n} contact{(n == 1 ? "" : "s")} · saved automatically";
    }

    // ----- Sidebar buttons -----

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = OpenButton, Placement = PlacementMode.Bottom };
        void Add(string glyph, string header, Action click)
        {
            var item = new MenuItem { Header = Ui.MenuHeader(glyph, header) };
            item.Click += (_, _) => click();
            menu.Items.Add(item);
        }
        Add(Ic.PersonAdd, "New contact   Ctrl+N", () => ContactActions.New(_currentKey == "contacts" ? Group : null));
        Add(Ic.ContactGroup, "New group", () => GroupsView.NewGroup(smart: false));
        Add(Ic.Sparkle, "New smart group", () => GroupsView.NewGroup(smart: true));
        menu.Items.Add(new Separator());
        Add(Ic.Import, "Import contacts (vCard, CSV)…", () => GoTo("import"));
        Add(Ic.CloudSync, "Connect to ContactHawk Server…", () => GoTo("devices"));
        menu.IsOpen = true;
    }

    private void AllContacts_Click(object sender, RoutedEventArgs e) => OpenGroup("all");

    private void Search_Click(object sender, MouseButtonEventArgs e) => FocusSearch();

    /// <summary>Goes to the Contacts page and puts the cursor in its search box.</summary>
    public void FocusSearch()
    {
        if (CurrentPage is not ContactsView) OpenGroup(Group, SelectedContactId);
        if (CurrentPage is ContactsView v) Dispatcher.BeginInvoke(new Action(v.FocusSearch), DispatcherPriority.Input);
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => GoTo("settings");
    private void Theme_Click(object sender, RoutedEventArgs e) => App.SetThemePreference(App.IsDark ? AppTheme.Light : AppTheme.Dark);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.N: ContactActions.New(_currentKey == "contacts" ? Group : null); e.Handled = true; break;
                case Key.E when CurrentPage is ContactsView { Selected: Contact sel }: ContactActions.Edit(sel); e.Handled = true; break;
                case Key.I: GoTo("import"); e.Handled = true; break;
                case Key.F: FocusSearch(); e.Handled = true; break;
                case Key.B: GoTo("birthdays"); e.Handled = true; break;
                case Key.OemComma: GoTo("settings"); e.Handled = true; break;
            }
        }
        else if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && CurrentPage is ContactsView v && v.HandleCopyShortcut(e.Key))
        {
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.Delete && Keyboard.FocusedElement is not TextBox
                 && CurrentPage is ContactsView { Selected: Contact gone })
        {
            ContactActions.Trash(gone);
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        UpdateThemeButton();
        SystemTheme.ApplyTitleBar(this, App.IsDark);
        BuildGroupList();
    }

    private void UpdateThemeButton()
    {
        // Sun when dark (click for light), moon when light (click for dark).
        ThemeGlyph.Text = App.IsDark ? Ic.Sun : Ic.Moon;
        ThemeLabel.Text = App.IsDark ? "Light mode" : "Dark mode";
        ThemeButton.ToolTip = App.IsDark ? "Switch to light mode" : "Switch to dark mode";
    }

    /// <summary>Opens a contact by id, email address or phone number (from another Bytehawk app).</summary>
    public bool OpenRequested(string request)
    {
        request = request.Trim();
        if (request.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) request = request[7..];
        var c = AddressBook.Find(request) is { Deleted: null } byId ? byId
            : AddressBook.Contacts.FirstOrDefault(x => x.Emails.Any(e => e.Value.Equals(request, StringComparison.OrdinalIgnoreCase)))
            ?? (request.Count(char.IsDigit) >= 7 ? AddressBook.Contacts.FirstOrDefault(x => x.Phones.Any(p => PhoneFormat.Same(p.Value, request, App.Settings.PhoneCountry))) : null);
        if (c == null) { Toaster.Show($"No contact matches {request}."); return false; }
        OpenContact(c);
        return true;
    }

    private void ShowReminders()
    {
        var due = RemindersDialog.Due(App.Settings);
        if (due.Count == 0) return;
        App.Settings.RemindersShown = DateTime.Today;
        App.Settings.Save();
        new RemindersDialog(due).ShowDialog();
    }

    public void SetDimmed(bool on) => DimOverlay.Visibility = on ? Visibility.Visible : Visibility.Collapsed;

    // ----- Toast -----

    public void ShowToast(string message)
    {
        ToastText.Text = message;
        Toast.Visibility = Visibility.Visible;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Toast.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
        ToastShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void HideToast()
    {
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) => { if (Toast.Opacity == 0) Toast.Visibility = Visibility.Collapsed; };
        Toast.BeginAnimation(OpacityProperty, fade);
    }

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
    }

    // ----- Window placement -----

    private void RestorePlacement()
    {
        var s = App.Settings;
        if (s.WindowWidth is double w && s.WindowHeight is double h && s.WindowLeft is double l && s.WindowTop is double t)
        {
            // Only restore if it's still on screen
            if (l + 100 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth && t >= SystemParameters.VirtualScreenTop - 10 &&
                l + w > SystemParameters.VirtualScreenLeft + 100 && t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = l; Top = t; Width = Math.Max(w, MinWidth); Height = Math.Max(h, MinHeight);
            }
        }
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        var s = App.Settings;
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        s.WindowLeft = r.Left; s.WindowTop = r.Top; s.WindowWidth = r.Width; s.WindowHeight = r.Height;
        s.WindowMaximized = WindowState == WindowState.Maximized;
        s.Save();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        App.ThemeChanged -= OnThemeChanged;
        SyncService.StatusChanged -= OnSyncStatus;
        AddressBook.Changed -= OnAddressBookChanged;
        base.OnClosed(e);
        Application.Current.Shutdown();
    }
}
