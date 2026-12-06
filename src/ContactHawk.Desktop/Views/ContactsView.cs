using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ContactHawk.Models;
using ContactHawk.Services;

namespace ContactHawk.Views;

/// <summary>
/// The Contacts page: the people in one group (A–Z, with live search) on the left and the selected contact's card on
/// the right. Searching, favorites, copying any detail and jumping to related people work; adding, editing, and
/// emailing or calling through the other Bytehawk apps are coming soon.
/// </summary>
public sealed class ContactsView : UserControl
{
    private readonly TextBox _search;
    private readonly StackPanel _list = new();
    private readonly ContentControl _detailHost = new() { Focusable = false };
    private readonly TextBlock _countText;
    private readonly Dictionary<string, Button> _rows = [];

    public string Group { get; }
    public IReadOnlyList<Contact> Shown { get; private set; } = [];
    public Contact? Selected { get; private set; }

    /// <summary>The Bytehawk apps listed on the selected contact's card (self-test).</summary>
    public IReadOnlyList<string> LinkedApps { get; private set; } = [];

    public ContactsView(string group, string? selectedId)
    {
        Group = group;
        Focusable = false;

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // ===== Left: list =====
        var left = new DockPanel();
        var leftBg = new Border { BorderThickness = new Thickness(0, 0, 1, 0), Child = left };
        leftBg.SetResourceReference(Border.BackgroundProperty, "Brush.Surface");
        leftBg.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");

        var head = new StackPanel { Margin = new Thickness(22, 24, 22, 12) };
        var titleRow = new DockPanel();
        var add = new Button { Style = Ui.S("IconButton"), ToolTip = "New contact (Ctrl+N)", Content = Ui.Icon(Ic.PersonAdd, 15) };
        System.Windows.Automation.AutomationProperties.SetName(add, "New contact");
        add.Click += (_, _) => ContactActions.New(Group);
        DockPanel.SetDock(add, Dock.Right);
        titleRow.Children.Add(add);
        var sort = new Button { Style = Ui.S("IconButton"), ToolTip = "Sort", Content = Ui.Icon(Ic.Sort, 15) };
        System.Windows.Automation.AutomationProperties.SetName(sort, "Sort");
        sort.Click += (_, _) => SortMenu(sort);
        sort.Margin = new Thickness(0, 0, 6, 0);
        DockPanel.SetDock(sort, Dock.Right);
        titleRow.Children.Add(sort);
        var titleStack = new StackPanel();
        titleStack.Children.Add(new TextBlock { Text = Groups.Title(group), Style = Ui.S("PageTitle"), FontSize = 23 });
        _countText = Ui.Text("", muted: true, size: 12.5);
        titleStack.Children.Add(_countText);
        titleRow.Children.Add(titleStack);
        head.Children.Add(titleRow);

        var searchGrid = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        _search = new TextBox { Padding = new Thickness(34, 7, 10, 7) };
        System.Windows.Automation.AutomationProperties.SetName(_search, "Search contacts");
        var placeholder = Ui.Text("Search names, numbers, emails, companies…", muted: true).Also(t => { t.Margin = new Thickness(36, 0, 0, 0); t.IsHitTestVisible = false; });
        _search.TextChanged += (_, _) =>
        {
            placeholder.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Refresh(keepSelection: true);
        };
        _search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && _search.Text.Length > 0) { _search.Clear(); e.Handled = true; }
            else if (e.Key is Key.Down or Key.Up) { Move(e.Key == Key.Down ? 1 : -1); e.Handled = true; }
        };
        searchGrid.Children.Add(_search);
        searchGrid.Children.Add(placeholder);
        searchGrid.Children.Add(Ui.Icon(Ic.Search, 14, "Brush.TextMuted").Also(i => { i.HorizontalAlignment = HorizontalAlignment.Left; i.Margin = new Thickness(12, 0, 0, 0); i.IsHitTestVisible = false; }));
        head.Children.Add(searchGrid);
        DockPanel.SetDock(head, Dock.Top);
        left.Children.Add(head);

        left.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Padding = new Thickness(10, 0, 10, 16), Content = _list });
        root.Children.Add(leftBg.At(0));

        // ===== Right: contact card =====
        var right = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Padding = new Thickness(36, 28, 36, 36),
            Content = new ContentControl { MaxWidth = 820, Content = _detailHost, Focusable = false, HorizontalAlignment = HorizontalAlignment.Stretch },
        };
        root.Children.Add(right.At(1));
        Content = root;

        AddressBook.Changed += OnChanged;
        Unloaded += (_, _) => AddressBook.Changed -= OnChanged;

        Refresh(keepSelection: false, selectId: selectedId);
    }

    private void OnChanged(object? sender, EventArgs e) => Refresh(keepSelection: true);

    public void FocusSearch()
    {
        _search.Focus();
        _search.SelectAll();
    }

    public void SetSearch(string text) => _search.Text = text;

    // ----- List -----

    private void Refresh(bool keepSelection, string? selectId = null)
    {
        Shown = AddressBook.InGroup(Group).Where(c => c.Matches(_search.Text)).ToList();
        int total = AddressBook.Count(Group);
        _countText.Text = _search.Text.Length > 0
            ? $"{Shown.Count} of {total} match"
            : $"{Shown.Count} {(Shown.Count == 1 ? "person" : "people")}";

        _list.Children.Clear();
        _rows.Clear();
        char? letter = null;
        foreach (var c in Shown)
        {
            char first = char.ToUpperInvariant(c.SortKey.FirstOrDefault('#'));
            if (!char.IsLetter(first)) first = '#';
            if (first != letter)
            {
                letter = first;
                _list.Children.Add(new TextBlock { Text = first.ToString(), Style = Ui.S("SectionLabel"), Margin = new Thickness(14, 12, 0, 4) });
            }
            var row = ListRow(c);
            _rows[c.Id] = row;
            _list.Children.Add(row);
        }
        if (Shown.Count == 0) _list.Children.Add(EmptyList());

        var want = selectId != null ? Shown.FirstOrDefault(c => c.Id == selectId)
            : keepSelection && Selected != null && Shown.Contains(Selected) ? Selected
            : null;
        Select(want ?? Shown.FirstOrDefault(), scroll: selectId != null);
    }

    private Button ListRow(Contact c)
    {
        var dock = new DockPanel();
        dock.Children.Add(Ui.Avatar(c, 38).Also(a => { a.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(a, Dock.Left); }));
        if (c.Favorite)
            dock.Children.Add(Ui.Icon(Ic.Star, 13, "Brush.Gold", filled: true).Also(i => { i.Margin = new Thickness(6, 0, 0, 0); i.ToolTip = "Favorite"; DockPanel.SetDock(i, Dock.Right); }));
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Ui.Text(AddressBook.IsMe(c) ? $"{c.Name} (me)" : c.Name, size: 14, weight: FontWeights.SemiBold));
        texts.Children.Add(Ui.Text(c.Subtitle, muted: true, size: 12));
        dock.Children.Add(texts);

        var b = new Button { Style = Ui.S("BaseButton"), Content = dock, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 1, 0, 1) };
        System.Windows.Automation.AutomationProperties.SetName(b, c.Name);
        var target = c;
        b.Click += (_, _) => Select(target);
        return b;
    }

    private FrameworkElement EmptyList()
    {
        var sp = new StackPanel { Margin = new Thickness(20, 50, 20, 0), HorizontalAlignment = HorizontalAlignment.Center };
        bool searching = _search.Text.Length > 0;
        if (!searching && AddressBook.Contacts.Count == 0)
        {
            sp.Children.Add(Ui.Icon(Ic.ContactCard, 30, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center));
            sp.Children.Add(Ui.Text("Your address book is empty", size: 15, weight: FontWeights.SemiBold).Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 10, 0, 4); }));
            sp.Children.Add(Ui.Wrap("Add someone, bring your contacts in from your phone, Google or Outlook, or try the sample contacts.", muted: true).Also(t => { t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 0, 0, 14); }));
            void Btn(string glyph, string text, bool primary, Action click)
            {
                var b = new Button { Style = Ui.S(primary ? "PrimaryButton" : "GhostButton"), Margin = new Thickness(0, 0, 0, 8), HorizontalAlignment = HorizontalAlignment.Stretch };
                var r = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                r.Children.Add(Ui.Icon(glyph, 14).Also(i => i.Margin = new Thickness(0, 0, 8, 0)));
                r.Children.Add(new TextBlock { Text = text });
                b.Content = r;
                b.Click += (_, _) => click();
                sp.Children.Add(b);
            }
            Btn(Ic.PersonAdd, "Add a contact", true, () => ContactActions.New(Group));
            Btn(Ic.Import, "Import contacts", false, () => MainWindow.Instance?.GoTo("import"));
            Btn(Ic.People, "Try the sample contacts", false, () => { int n = AddressBook.AddSample(); Toaster.Show($"{n} sample contacts added. Delete them any time."); });
            return sp;
        }
        sp.Children.Add(Ui.Icon(searching ? Ic.Search : Groups.Glyph(Group), 28, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center));
        sp.Children.Add(Ui.Text(searching ? "No matches" : "Nobody here yet", size: 15, weight: FontWeights.SemiBold).Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 10, 0, 4); }));
        sp.Children.Add(Ui.Wrap(searching ? $"Nobody in {Groups.Title(Group).ToLowerInvariant()} matches \"{_search.Text}\"."
            : Group == "favorites" ? "Star a contact to keep them here." : "People you add to this group will show here.", muted: true)
            .Also(t => t.TextAlignment = TextAlignment.Center));
        return sp;
    }

    private void Move(int step)
    {
        if (Shown.Count == 0) return;
        int i = Selected == null ? -1 : Shown.ToList().IndexOf(Selected);
        Select(Shown[Math.Clamp(i + step, 0, Shown.Count - 1)], scroll: true);
    }

    public void Select(Contact? c, bool scroll = false)
    {
        Selected = c;
        foreach (var (id, row) in _rows)
        {
            if (id == c?.Id) row.SetResourceReference(BackgroundProperty, "Brush.RowSelected");
            else row.ClearValue(BackgroundProperty);
        }
        if (scroll && c != null && _rows.TryGetValue(c.Id, out var r)) r.BringIntoView();
        MainWindow.Instance?.Remember(Group, c?.Id);
        ShowDetail();
    }

    // ----- Contact card -----

    private void ShowDetail()
    {
        if (Selected is not Contact c)
        {
            LinkedApps = [];
            _detailHost.Content = NoSelection();
            return;
        }

        var sp = new StackPanel();
        sp.Children.Add(Header(c));
        sp.Children.Add(QuickActions(c));

        var fields = new StackPanel();
        foreach (var p in c.Phones)
            fields.Children.Add(Row($"{p.Label} phone", Value(p.Value),
                ActionButton(Ic.Call, BytehawkLinks.Uses("waylo") ? "Call with RingHawk" : "Call", () => BytehawkLinks.Call(c, p.Value)),
                ActionButton(Ic.Copy, "Copy phone number", () => Copier.Copy(p.Value, "Phone number"))));
        foreach (var e in c.Emails)
            fields.Children.Add(Row($"{e.Label} email", Value(e.Value, accent: true),
                ActionButton(Ic.Mail, BytehawkLinks.Uses("inboxhawk") ? "Email with InboxHawk" : "Email", () => BytehawkLinks.Email(c, e.Value)),
                ActionButton(Ic.Copy, "Copy email address", () => Copier.Copy(e.Value, "Email address"))));
        foreach (var a in c.Addresses)
            fields.Children.Add(Row($"{a.Label} address", Value(a.Value),
                ActionButton(Ic.Map, BytehawkLinks.Uses("globehawk") ? "Show in GlobeHawk" : "Show on a map", () => BytehawkLinks.Map(c, a.Value)),
                ActionButton(Ic.Copy, "Copy address", () => Copier.Copy(a.Value, "Address"))));
        foreach (var w in c.Websites)
            fields.Children.Add(Row("Website", Value(w, accent: true),
                ActionButton(Ic.Open, "Open website", () => BytehawkLinks.Website(w)),
                ActionButton(Ic.Copy, "Copy website", () => Copier.Copy(w, "Website"))));
        if (c.Nickname is string nick)
            fields.Children.Add(Row("Nickname", Value(nick), ActionButton(Ic.Copy, "Copy nickname", () => Copier.Copy(nick, "Nickname"))));
        if (c.Birthday is DateTime b)
            fields.Children.Add(Row("Birthday", DateValue(b, "Birthday", c),
                ActionButton(Ic.CalendarStar, BytehawkLinks.Uses("dayhawk") ? "Show in DayHawk" : "Add to my calendar", () => BytehawkLinks.AddDateToCalendar(c, "Birthday"))));
        if (c.Anniversary is DateTime an)
            fields.Children.Add(Row("Anniversary", DateValue(an, "Anniversary", c),
                ActionButton(Ic.CalendarStar, BytehawkLinks.Uses("dayhawk") ? "Show in DayHawk" : "Add to my calendar", () => BytehawkLinks.AddDateToCalendar(c, "Anniversary"))));
        foreach (var r in c.Related)
            fields.Children.Add(RelatedRow(r));
        if (fields.Children.Count == 0)
            fields.Children.Add(Row("Details", Value("No phone, email or address yet."), ActionButton(Ic.Pencil, "Add details", () => ContactActions.Edit(c))));
        if (fields.Children[0] is Border first) first.BorderThickness = new Thickness(0);
        sp.Children.Add(Ui.Card(fields, new Thickness(22, 6, 22, 6)).Also(card => card.Margin = new Thickness(0, 0, 0, 16)));

        if (c.Notes.Length > 0)
        {
            var notes = new StackPanel();
            notes.Children.Add(new TextBlock { Text = "NOTES", Style = Ui.S("SectionLabel") });
            notes.Children.Add(Ui.Wrap(c.Notes, lineHeight: 21));
            sp.Children.Add(Ui.Card(notes).Also(card => card.Margin = new Thickness(0, 0, 0, 16)));
        }

        sp.Children.Add(LinksCard(c).Also(card => card.Margin = new Thickness(0, 0, 0, 16)));
        sp.Children.Add(Details(c));
        _detailHost.Content = sp;
    }

    private static FrameworkElement NoSelection()
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 120, 0, 0) };
        sp.Children.Add(Ui.Icon(Ic.ContactCard, 40, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center));
        sp.Children.Add(Ui.Text("Pick someone to see their details", size: 16, weight: FontWeights.SemiBold).Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 14, 0, 4); }));
        sp.Children.Add(Ui.Text("Phones, emails, addresses, birthdays and notes show here.", muted: true).Also(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        return sp;
    }

    private FrameworkElement Header(Contact c)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        var fav = new Button { Style = Ui.S("IconButton"), ToolTip = c.Favorite ? "Remove from favorites" : "Add to favorites", Margin = new Thickness(0, 0, 8, 0) };
        fav.Content = Ui.Icon(Ic.Star, 16, c.Favorite ? "Brush.Gold" : "Brush.TextMuted", filled: c.Favorite);
        System.Windows.Automation.AutomationProperties.SetName(fav, "Favorite");
        fav.Click += (_, _) =>
        {
            AddressBook.ToggleFavorite(c);
            Toaster.Show(c.Favorite ? $"{c.Name} added to favorites." : $"{c.Name} removed from favorites.");
        };
        actions.Children.Add(fav);
        var edit = new Button { Style = Ui.S("GhostButton"), ToolTip = "Edit (Ctrl+E)", Margin = new Thickness(0, 0, 8, 0) };
        var er = new StackPanel { Orientation = Orientation.Horizontal };
        er.Children.Add(Ui.Icon(Ic.Pencil, 15).Also(i => i.Margin = new Thickness(0, 0, 7, 0)));
        er.Children.Add(new TextBlock { Text = "Edit", VerticalAlignment = VerticalAlignment.Center });
        edit.Content = er;
        System.Windows.Automation.AutomationProperties.SetName(edit, "Edit");
        edit.Click += (_, _) => ContactActions.Edit(c);
        actions.Children.Add(edit);
        var more = new Button { Style = Ui.S("IconButton"), ToolTip = "More", Content = Ui.Icon(Ic.More, 16) };
        System.Windows.Automation.AutomationProperties.SetName(more, "More");
        more.Click += (_, _) => MoreMenu(more, c);
        actions.Children.Add(more);
        DockPanel.SetDock(actions, Dock.Right);
        dock.Children.Add(actions);

        dock.Children.Add(Ui.Avatar(c, 72).Also(a => { a.Margin = new Thickness(0, 0, 20, 0); DockPanel.SetDock(a, Dock.Left); }));
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = c.Name, Style = Ui.S("PageTitle"), FontSize = 27, TextTrimming = TextTrimming.CharacterEllipsis });
        string line = c.IsBusiness
            ? string.Join(" · ", new[] { "Business", c.PersonName.Length > 0 ? c.PersonName : null, c.PersonName.Length > 0 ? c.JobTitle : null }.Where(s => !string.IsNullOrEmpty(s)))
            : string.Join(" · ", new[] { c.JobTitle, c.Company }.Where(s => s != null));
        if (line.Length > 0) texts.Children.Add(Ui.Text(line, muted: true, size: 14).Also(t => t.Margin = new Thickness(0, 3, 0, 0)));
        var chips = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
        if (AddressBook.IsMe(c)) chips.Children.Add(Ui.Badge("Me", "Brush.Accent", "Brush.AccentSoft", Ic.PersonCircle).Also(b => b.Margin = new Thickness(0, 0, 6, 0)));
        foreach (var g in c.Groups)
            chips.Children.Add(Ui.Chip(Groups.Title(g), Groups.Glyph(g)).Also(ch => ch.Margin = new Thickness(0, 0, 6, 0)));
        chips.Children.Add(Ui.Chip(c.AddressBook, c.BookId == null ? Ic.Laptop : Ic.CloudSync).Also(ch => { ch.Margin = new Thickness(0, 0, 6, 0); ch.ToolTip = c.BookId == null ? "Kept on this PC only." : "Syncs with your ContactHawk Server."; }));
        texts.Children.Add(chips);
        dock.Children.Add(texts);
        return dock;
    }

    private static void MoreMenu(Button anchor, Contact c)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Add(string glyph, string header, Action click)
        {
            var mi = new MenuItem { Header = Ui.MenuHeader(glyph, header) };
            mi.Click += (_, _) => click();
            menu.Items.Add(mi);
        }
        Add(Ic.ContactGroup, "Groups…", () => ContactActions.EditGroups(c));
        Add(c.Favorite ? Ic.Star : Ic.Star, c.Favorite ? "Remove from favorites" : "Add to favorites", () => AddressBook.ToggleFavorite(c));
        Add(Ic.Copy, "Duplicate", () => ContactActions.Duplicate(c));
        Add(Ic.Building, c.IsBusiness ? "Mark as a person" : "Mark as a business", () => ContactActions.ToggleBusiness(c));
        Add(Ic.PersonCircle, AddressBook.IsMe(c) ? "This isn't me" : "This is me (my card)", () =>
        {
            bool mine = AddressBook.IsMe(c);
            AddressBook.SetMe(mine ? null : c);
            Toaster.Show(mine ? "That's no longer your card." : $"{c.Name} is now your card.");
        });
        Add(Ic.Share, "Save contact card (.vcf)…", () => ContactActions.SaveCard(c));
        Add(Ic.QrCode, "Show QR code", () => new QrDialog(c).ShowDialog());
        Add(Ic.Merge, "Merge with…", () => ContactActions.MergeWith(c));
        menu.Items.Add(new Separator());
        Add(Ic.Delete, "Move to Trash   Del", () => ContactActions.Trash(c));
        menu.IsOpen = true;
    }

    private static void SortMenu(Button anchor)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (key, label) in new[] { ("last", "Last name"), ("first", "First name"), ("company", "Company") })
        {
            var mi = new MenuItem { Header = ContactActions.CheckHeader(NameFormat.SortBy == key, "Sort by " + label.ToLowerInvariant()) };
            var k = key;
            mi.Click += (_, _) => { App.Settings.SortBy = k; App.Settings.Save(); NameFormat.SortBy = k; AddressBook.Refresh(); };
            menu.Items.Add(mi);
        }
        menu.Items.Add(new Separator());
        var order = new MenuItem { Header = ContactActions.CheckHeader(NameFormat.LastFirst, "Show last name first") };
        order.Click += (_, _) => { bool v = !NameFormat.LastFirst; App.Settings.LastNameFirst = v; App.Settings.Save(); NameFormat.LastFirst = v; AddressBook.Refresh(); };
        menu.Items.Add(order);
        menu.IsOpen = true;
    }

    /// <summary>Email, call, message, video and meet buttons under the name, for whichever details the contact has.
    /// They use the linked Bytehawk apps, or Windows' own apps.</summary>
    private static FrameworkElement QuickActions(Contact c)
    {
        var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 18) };
        void Add(string glyph, string label, bool enabled, string tip, Action click)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(Ui.Icon(glyph, 15, "Brush.Accent").Also(i => i.Margin = new Thickness(0, 0, 8, 0)));
            sp.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Style = Ui.S("GhostButton"), Content = sp, Margin = new Thickness(0, 0, 8, 8), IsEnabled = enabled, ToolTip = tip };
            ToolTipService.SetShowOnDisabled(b, true);
            System.Windows.Automation.AutomationProperties.SetName(b, label);
            b.Click += (_, _) => click();
            wrap.Children.Add(b);
        }
        bool email = c.Emails.Count > 0, phone = c.Phones.Count > 0;
        bool inbox = BytehawkLinks.Uses("inboxhawk"), ring = BytehawkLinks.Uses("waylo"), day = BytehawkLinks.Uses("dayhawk");
        Add(Ic.Mail, "Email", email, email ? $"Email {c.PrimaryEmail}{(inbox ? " with InboxHawk" : "")}" : "No email address", () => BytehawkLinks.Email(c));
        Add(Ic.Call, "Call", phone, phone ? $"Call {c.PrimaryPhone}{(ring ? " with RingHawk" : "")}" : "No phone number", () => BytehawkLinks.Call(c));
        Add(Ic.Chat, "Message", phone, phone ? $"Text {c.PrimaryPhone}{(ring ? " with RingHawk" : "")}" : "No phone number", () => BytehawkLinks.Message(c));
        Add(Ic.Video, "Video", ring && (phone || email), ring ? "Video call with RingHawk" : "Video calls need RingHawk (link it in Bytehawk links)", () => BytehawkLinks.Video(c));
        Add(Ic.CalendarPerson, "Meet", email, email ? (day ? "Invite them to an event in DayHawk" : "Make a meeting invite for your calendar") : "No email address", () => BytehawkLinks.Invite(c));
        return wrap;
    }

    // Field rows: label above the value, actions on the right.
    private static Border Row(string label, UIElement value, params UIElement[] actions)
    {
        var dock = new DockPanel();
        var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var a in actions) acts.Children.Add(a);
        DockPanel.SetDock(acts, Dock.Right);
        dock.Children.Add(acts);
        var sp = new StackPanel();
        sp.Children.Add(Ui.Text(label, muted: true, size: 12));
        sp.Children.Add(value);
        dock.Children.Add(sp);
        var b = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 12, 0, 12), Child = dock };
        b.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        return b;
    }

    private static TextBlock Value(string text, bool accent = false)
    {
        var t = Ui.Wrap(text, size: 14.5);
        t.Margin = new Thickness(0, 3, 0, 0);
        t.LineHeight = 21;
        if (accent) t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
        return t;
    }

    private static FrameworkElement DateValue(DateTime date, string kind, Contact c)
    {
        var sp = new StackPanel();
        sp.Children.Add(Value(Dates.Pretty(date)));
        var next = Dates.Upcoming([c]).FirstOrDefault(u => u.Kind == kind);
        if (next != null)
        {
            string extra = kind == "Birthday" && Dates.Age(date) is int age ? $"{age} years old · " : "";
            string when = next.DaysAway switch { 0 => "today", 1 => "tomorrow", var d => $"in {d} days" };
            sp.Children.Add(Ui.Text($"{extra}{next.What.ToLowerInvariant()} {when}", muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, 3, 0, 0)));
        }
        return sp;
    }

    private Border RelatedRow(Relation r)
    {
        var match = AddressBook.Contacts.FirstOrDefault(c => c.Name == r.Name);
        if (match == null)
            return Row(r.Label, Value(r.Name), ActionButton(Ic.Copy, "Copy name", () => Copier.Copy(r.Name, "Name")));
        return Row(r.Label, Value(r.Name, accent: true), ActionButton(Ic.ChevronRight, $"Open {r.Name}", () => OpenRelated(match)));
    }

    private void OpenRelated(Contact c)
    {
        if (Shown.Contains(c)) Select(c, scroll: true);
        else MainWindow.Instance?.OpenContact(c);
    }

    private static Button ActionButton(string glyph, string tooltip, Action click)
    {
        var b = new Button { Style = Ui.S("BaseButton"), Padding = new Thickness(8), MinHeight = 34, MinWidth = 34, ToolTip = tooltip, Margin = new Thickness(4, 0, 0, 0) };
        b.Content = Ui.Icon(glyph, 16, "Brush.TextMuted");
        System.Windows.Automation.AutomationProperties.SetName(b, tooltip);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>What each Bytehawk app does with this contact, and whether it's linked.</summary>
    private Border LinksCard(Contact c)
    {
        var apps = new List<(string Id, string What, Action Go)>();
        if (c.Emails.Count > 0) apps.Add(("inboxhawk", "Email " + (c.IsBusiness ? "them" : c.First), () => BytehawkLinks.Email(c)));
        if (c.Phones.Count > 0) apps.Add(("waylo", "Call, message or video call", () => BytehawkLinks.Call(c)));
        if (c.Birthday != null || c.Anniversary != null || c.Emails.Count > 0) apps.Add(("dayhawk", c.Birthday != null || c.Anniversary != null ? "Birthdays and anniversaries on your calendar" : "Invite them to an event", () => { if (c.Birthday != null) BytehawkLinks.AddDateToCalendar(c, "Birthday"); else if (c.Anniversary != null) BytehawkLinks.AddDateToCalendar(c, "Anniversary"); else BytehawkLinks.Invite(c); }));
        if (c.Addresses.Count > 0) apps.Add(("globehawk", "Their address on the map", () => BytehawkLinks.Map(c, c.Addresses[0].Value)));
        if (c.Groups.Any(id => Groups.Title(id) == "Family")) apps.Add(("vaulthawk", "Share logins with them", () => BytehawkLinks.Open("vaulthawk")));
        if (c.IsBusiness || c.Groups.Any(id => Groups.Title(id) == "Services")) apps.Add(("coinpilot", "Payments and bills", () => BytehawkLinks.Open("coinpilot")));
        apps.Add(("taskflare", "A task to get in touch with " + (c.IsBusiness ? "them" : c.First), () => BytehawkLinks.NewTask(c)));
        LinkedApps = apps.Select(a => BytehawkLinks.App(a.Id).Name).ToList();

        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(Ic.PeopleLink, "In your Bytehawk apps", null, new Button { Style = Ui.S("LinkButton"), Content = "Manage links" }
            .Also(b => b.Click += (_, _) => MainWindow.Instance?.GoTo("links"))));
        foreach (var (id, what, go) in apps)
        {
            var app = BytehawkLinks.App(id);
            bool installed = BytehawkLinks.IsInstalled(id), linked = BytehawkLinks.IsLinked(id);
            var b = new Button { Style = Ui.S("BaseButton"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(-10, 0, -10, 0) };
            var row = new DockPanel();
            string state = linked && installed ? "Linked" : installed ? "Not linked" : "Not installed";
            row.Children.Add(Ui.Text(state, muted: !(linked && installed), size: 12, brushKey: linked && installed ? "Brush.Positive" : null).Also(t => DockPanel.SetDock(t, Dock.Right)));
            var tile = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 12, 0) };
            tile.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
            tile.Child = Ui.Icon(app.Glyph, 15, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center);
            DockPanel.SetDock(tile, Dock.Left);
            row.Children.Add(tile);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(Ui.Text(app.Name, size: 13.5, weight: FontWeights.SemiBold));
            texts.Children.Add(Ui.Text(what, muted: true, size: 12));
            row.Children.Add(texts);
            b.Content = row;
            b.ToolTip = linked && installed ? $"Open in {app.Name}" : installed ? $"Link {app.Name} in Bytehawk links to use it from here" : $"Get {app.Name} from the Bytehawk Studio Launcher";
            b.Click += (_, _) => { if (linked && installed) go(); else MainWindow.Instance?.GoTo("links"); };
            System.Windows.Automation.AutomationProperties.SetName(b, app.Name);
            sp.Children.Add(b);
        }
        return Ui.Card(sp);
    }

    private static FrameworkElement Details(Contact c)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        void Cell(int col, string label, string value)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 16, 4) };
            sp.Children.Add(Ui.Text(label, muted: true, size: 12));
            sp.Children.Add(Ui.Text(value, size: 13.5).Also(t => t.Margin = new Thickness(0, 2, 0, 0)));
            grid.Children.Add(sp.At(col));
        }
        Cell(0, "Address book", c.AddressBook);
        Cell(1, "Added", When.Full(c.Created));
        Cell(2, "Last edited", When.Ago(c.Modified));

        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "DETAILS", Style = Ui.S("SectionLabel") });
        sp.Children.Add(grid);
        return Ui.Card(sp);
    }

    // ----- Shortcuts and the self-test -----

    /// <summary>Ctrl+Shift+E copies the selected contact's email and Ctrl+Shift+P their phone number.</summary>
    public bool HandleCopyShortcut(Key key)
    {
        if (Selected is not Contact c) return false;
        switch (key)
        {
            case Key.E when c.PrimaryEmail != null: Copier.Copy(c.PrimaryEmail, "Email address"); return true;
            case Key.P when c.PrimaryPhone != null: Copier.Copy(c.PrimaryPhone, "Phone number"); return true;
            default: return false;
        }
    }
}
