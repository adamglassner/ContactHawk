using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ContactHawk.Models;
using ContactHawk.Services;

namespace ContactHawk.Views;

/// <summary>Groups: every group as a card with its people, plus new, edit and delete. Smart groups show their rule.</summary>
public sealed class GroupsView : UserControl
{
    public GroupsView()
    {
        var root = new StackPanel();

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 22) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(MakeButton(Ic.Sparkle, "New smart group", false, () => NewGroup(smart: true)).Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        buttons.Children.Add(MakeButton(Ic.Add, "New group", true, () => NewGroup(smart: false)));
        DockPanel.SetDock(buttons, Dock.Right);
        header.Children.Add(buttons);
        var tile = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 16, 0) };
        tile.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
        tile.Child = Ui.Icon(Ic.ContactGroup, 24, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center);
        header.Children.Add(tile);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = "Groups", Style = Ui.S("PageTitle") });
        titles.Children.Add(new TextBlock { Text = "Your own groups, and smart groups that fill themselves from a rule.", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        header.Children.Add(titles);
        root.Children.Add(header);

        var groups = AddressBook.AllGroups.OrderBy(g => g.IsSmart).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (groups.Count == 0)
            root.Children.Add(Ui.Card(Ui.Text("No groups yet. Make one for family, friends, coworkers, a team or a club.", muted: true)));

        var grid = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -14, 0) };
        foreach (var g in groups) grid.Children.Add(Card(g).Also(c => c.Margin = new Thickness(0, 0, 14, 14)));
        root.Children.Add(grid);
        Content = root;
        Cards = groups.Count;
    }

    /// <summary>How many group cards are showing (self-test).</summary>
    public int Cards { get; }

    private static Button MakeButton(string glyph, string text, bool primary, Action click)
    {
        var b = new Button { Style = Ui.S(primary ? "PrimaryButton" : "GhostButton") };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Ui.Icon(glyph, 14).Also(i => i.Margin = new Thickness(0, 0, 8, 0)));
        row.Children.Add(new TextBlock { Text = text });
        b.Content = row;
        b.Click += (_, _) => click();
        return b;
    }

    public static void NewGroup(bool smart)
    {
        var dlg = new GroupEditor(null, smart);
        if (dlg.ShowDialog() != true) return;
        AddressBook.AddGroup(dlg.Result);
        Toaster.Show($"{dlg.Result.Name} created.");
        MainWindow.Instance?.OpenGroup(dlg.Result.Id);
    }

    public static void Edit(ContactGroup g)
    {
        var dlg = new GroupEditor(g);
        if (dlg.ShowDialog() != true) return;
        if (dlg.DeleteRequested) { Delete(g, confirmed: true); return; }
        AddressBook.UpdateGroup(g);
        Toaster.Show($"{g.Name} saved.");
        MainWindow.Instance?.Refresh();
    }

    public static void Delete(ContactGroup g, bool confirmed = false)
    {
        if (!confirmed && !Prompts.Confirm($"Delete {g.Name}?", "The group goes, but everyone in it stays in your address book.", "Delete group")) return;
        AddressBook.DeleteGroup(g);
        Toaster.Show($"{g.Name} deleted.");
        if (MainWindow.Instance?.Group == g.Id) MainWindow.Instance.OpenGroup("all");
        else MainWindow.Instance?.Refresh();
    }

    private static FrameworkElement Card(ContactGroup g)
    {
        var members = AddressBook.InGroup(g.Id).ToList();
        var sp = new StackPanel();
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        var edit = new Button { Style = Ui.S("IconButton"), ToolTip = "Edit group", Content = Ui.Icon(Ic.Pencil, 14), Margin = new Thickness(0, 0, 4, 0) };
        System.Windows.Automation.AutomationProperties.SetName(edit, $"Edit {g.Name}");
        edit.Click += (_, _) => Edit(g);
        actions.Children.Add(edit);
        var del = new Button { Style = Ui.S("IconButton"), ToolTip = "Delete group", Content = Ui.Icon(Ic.Delete, 14) };
        System.Windows.Automation.AutomationProperties.SetName(del, $"Delete {g.Name}");
        del.Click += (_, _) => Delete(g);
        actions.Children.Add(del);
        DockPanel.SetDock(actions, Dock.Right);
        top.Children.Add(actions);
        var badge = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(12), Background = Ui.Hex(g.Color), HorizontalAlignment = HorizontalAlignment.Left };
        badge.Child = new TextBlock { Text = g.Glyph, Style = Ui.S("Icon"), FontSize = 19, Foreground = System.Windows.Media.Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
        top.Children.Add(badge);
        sp.Children.Add(top);

        sp.Children.Add(Ui.Text(g.Name, size: 15.5, weight: FontWeights.SemiBold));
        sp.Children.Add(Ui.Text(g.IsSmart ? g.RuleText : $"{members.Count} {(members.Count == 1 ? "person" : "people")}", muted: true, size: 12.5).Also(t => { t.Margin = new Thickness(0, 2, 0, 0); t.ToolTip = g.IsSmart ? g.RuleText : null; }));
        if (g.IsSmart) sp.Children.Add(Ui.Badge($"Smart · {members.Count} {(members.Count == 1 ? "person" : "people")}", "Brush.Accent", "Brush.AccentSoft", Ic.Sparkle).Also(b => b.Margin = new Thickness(0, 8, 0, 0)));

        var faces = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0), MinHeight = 30 };
        foreach (var c in members.Take(6)) faces.Children.Add(Ui.Avatar(c, 30).Also(a => { a.Margin = new Thickness(0, 0, -6, 0); a.BorderThickness = new Thickness(2); a.SetResourceReference(Border.BorderBrushProperty, "Brush.Surface"); a.ToolTip = c.Name; }));
        if (members.Count > 6) faces.Children.Add(Ui.Text($"+{members.Count - 6}", muted: true, size: 12).Also(t => t.Margin = new Thickness(12, 0, 0, 0)));
        if (members.Count == 0) faces.Children.Add(Ui.Text(g.IsSmart ? "Nobody matches yet." : "Nobody in it yet.", muted: true, size: 12));
        sp.Children.Add(faces);

        var card = Ui.Card(sp, new Thickness(18, 16, 18, 16));
        var b = new Button { Style = Ui.S("CardButton"), Content = card };
        System.Windows.Automation.AutomationProperties.SetName(b, g.Name);
        b.Click += (_, _) => MainWindow.Instance?.OpenGroup(g.Id);
        return b;
    }
}

/// <summary>Trash: deleted contacts for 30 days, with restore, delete forever and empty.</summary>
public sealed class TrashView : UserControl
{
    public TrashView()
    {
        var root = new StackPanel();
        var trash = AddressBook.Trash;

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 22) };
        var empty = new Button { Style = Ui.S("GhostButton"), IsEnabled = trash.Count > 0, VerticalAlignment = VerticalAlignment.Center };
        var er = new StackPanel { Orientation = Orientation.Horizontal };
        er.Children.Add(Ui.Icon(Ic.Delete, 14).Also(i => i.Margin = new Thickness(0, 0, 8, 0)));
        er.Children.Add(new TextBlock { Text = "Empty trash" });
        empty.Content = er;
        empty.SetResourceReference(ForegroundProperty, "Brush.Danger");
        empty.Click += (_, _) =>
        {
            int n = AddressBook.Trash.Count;
            if (!Prompts.Confirm("Empty the Trash?", $"{n} {(n == 1 ? "contact is" : "contacts are")} deleted for good. This can't be undone.", "Empty trash")) return;
            AddressBook.EmptyTrash();
            Toaster.Show("Trash emptied.");
            MainWindow.Instance?.GoTo("trash", force: true);
        };
        DockPanel.SetDock(empty, Dock.Right);
        header.Children.Add(empty);
        var tile = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 16, 0) };
        tile.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
        tile.Child = Ui.Icon(Ic.Delete, 24, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center);
        header.Children.Add(tile);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = "Trash", Style = Ui.S("PageTitle") });
        titles.Children.Add(new TextBlock { Text = $"Deleted contacts stay here for {AddressBook.TrashDays} days, then go for good.", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        header.Children.Add(titles);
        root.Children.Add(header);

        if (trash.Count == 0)
        {
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 30, 0, 30) };
            sp.Children.Add(Ui.Icon(Ic.Delete, 30, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center));
            sp.Children.Add(Ui.Text("The Trash is empty", size: 15, weight: FontWeights.SemiBold).Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 10, 0, 4); }));
            sp.Children.Add(Ui.Text("Contacts you delete show here, so you can bring them back.", muted: true).Also(t => t.HorizontalAlignment = HorizontalAlignment.Center));
            root.Children.Add(Ui.Card(sp));
        }
        else
        {
            var list = new StackPanel();
            foreach (var c in trash) list.Children.Add(Row(c));
            root.Children.Add(Ui.Card(list, new Thickness(20, 8, 20, 8)));
        }
        Content = root;
        Count = trash.Count;
    }

    public int Count { get; }

    private static FrameworkElement Row(Contact c)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 8, 0, 8) };
        var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var restore = new Button { Style = Ui.S("GhostButton"), Margin = new Thickness(0, 0, 8, 0) };
        var rr = new StackPanel { Orientation = Orientation.Horizontal };
        rr.Children.Add(Ui.Icon(Ic.History, 14).Also(i => i.Margin = new Thickness(0, 0, 8, 0)));
        rr.Children.Add(new TextBlock { Text = "Restore" });
        restore.Content = rr;
        restore.Click += (_, _) =>
        {
            AddressBook.Restore(c);
            Toaster.Show($"{c.Name} is back in your contacts.");
            MainWindow.Instance?.GoTo("trash", force: true);
        };
        acts.Children.Add(restore);
        var forever = new Button { Style = Ui.S("IconButton"), ToolTip = "Delete forever", Content = Ui.Icon(Ic.Dismiss, 13) };
        System.Windows.Automation.AutomationProperties.SetName(forever, $"Delete {c.Name} forever");
        forever.Click += (_, _) =>
        {
            if (!Prompts.Confirm($"Delete {c.Name} forever?", "This can't be undone.", "Delete forever")) return;
            AddressBook.DeleteForever(c);
            MainWindow.Instance?.GoTo("trash", force: true);
        };
        acts.Children.Add(forever);
        DockPanel.SetDock(acts, Dock.Right);
        dock.Children.Add(acts);

        int left = AddressBook.DaysLeft(c);
        dock.Children.Add(Ui.Text(left == 0 ? "Goes today" : $"Goes in {left} day{(left == 1 ? "" : "s")}", muted: true, size: 12.5)
            .Also(t => { t.Margin = new Thickness(0, 0, 18, 0); t.MinWidth = 110; DockPanel.SetDock(t, Dock.Right); }));
        dock.Children.Add(Ui.Avatar(c, 36).Also(a => { a.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(a, Dock.Left); }));
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Ui.Text(c.Name, size: 14, weight: FontWeights.SemiBold));
        texts.Children.Add(Ui.Text($"Deleted {When.Ago(c.Deleted ?? DateTime.Now).ToLowerInvariant()} · {c.Subtitle}", muted: true, size: 12));
        dock.Children.Add(texts);
        return dock;
    }
}
