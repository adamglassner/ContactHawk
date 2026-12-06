using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ContactHawk.Models;
using ContactHawk.Services;

namespace ContactHawk.Views;

/// <summary>Home: greeting with quick actions, favorites, birthdays coming up, recently added people, groups and
/// what's coming next.</summary>
public sealed class HomeView : UserControl
{
    public HomeView()
    {
        var root = new StackPanel();
        root.Children.Add(Hero());

        root.Children.Add(SectionHeader("Favorites", "All favorites", () => MainWindow.Instance?.OpenGroup("favorites")));
        var favs = AddressBook.InGroup("favorites").Take(5).ToList();
        var cards = new UniformGrid { Columns = 5, Margin = new Thickness(0, 0, -14, 22) };
        foreach (var f in favs) cards.Children.Add(FavoriteCard(f).Also(c => c.Margin = new Thickness(0, 0, 14, 0)));
        if (favs.Count == 0) cards.Children.Add(Ui.Card(Ui.Text("Star people in Contacts to keep them here.", muted: true)).Also(c => c.Margin = new Thickness(0, 0, 14, 0)));
        root.Children.Add(cards);

        var mid = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        mid.ColumnDefinitions.Add(new ColumnDefinition());
        mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        mid.ColumnDefinitions.Add(new ColumnDefinition());
        mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        mid.ColumnDefinitions.Add(new ColumnDefinition());
        mid.Children.Add(BirthdaysCard().At(0));
        mid.Children.Add(RecentCard().At(2));
        mid.Children.Add(GroupsCard().At(4));
        root.Children.Add(mid);

        if (ModuleCatalog.Sidebar.Any(m => m.IsComingSoon)) root.Children.Add(NextCard());
        Content = root;
    }

    private static FrameworkElement Hero()
    {
        var hero = new Border { CornerRadius = new CornerRadius(18), Padding = new Thickness(30, 26, 30, 26), Margin = new Thickness(0, 0, 0, 26) };
        hero.SetResourceReference(Border.BackgroundProperty, "Brush.Hero");
        var dock = new DockPanel();

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.Add(HeroAction(Ic.PersonAdd, "New contact", () => ContactActions.New()));
        actions.Children.Add(HeroAction(Ic.Search, "Find someone", () => MainWindow.Instance?.FocusSearch()));
        actions.Children.Add(HeroAction(Ic.Cake, "Birthdays", () => MainWindow.Instance?.GoTo("birthdays")));
        actions.Children.Add(HeroAction(Ic.Import, "Import", () => MainWindow.Instance?.GoTo("import")));
        DockPanel.SetDock(actions, Dock.Right);
        dock.Children.Add(actions);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        int hour = DateTime.Now.Hour;
        string greeting = hour < 12 ? "Good morning" : hour < 17 ? "Good afternoon" : "Good evening";
        string name = AddressBook.Me is Contact me && !me.IsBusiness ? (me.Nickname ?? me.First) : App.Settings.YourName?.Trim() ?? "";
        var title = new TextBlock { Text = name.Length > 0 ? $"{greeting}, {name.Split(' ')[0]}" : greeting, FontSize = 30, FontWeight = FontWeights.Bold };
        title.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        title.SetResourceReference(TextBlock.ForegroundProperty, "Brush.HeroText");
        text.Children.Add(title);
        text.Children.Add(Ui.Text($"{DateTime.Now:dddd, MMMM d}", size: 14, brushKey: "Brush.HeroMuted").Also(t => t.Margin = new Thickness(0, 6, 0, 0)));
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        line.Children.Add(Ui.Icon(Ic.People, 13, "Brush.Highlight").Also(i => i.Margin = new Thickness(0, 0, 7, 0)));
        int soon = Dates.Upcoming(AddressBook.Contacts, 30).Count;
        line.Children.Add(Ui.Text($"{AddressBook.Contacts.Count} contacts {AddressBooks.ThisPc.ToLowerInvariant()} · {soon} birthday{(soon == 1 ? "" : "s")} and anniversar{(soon == 1 ? "y" : "ies")} in the next 30 days", size: 13, brushKey: "Brush.HeroMuted"));
        text.Children.Add(line);
        dock.Children.Add(text);
        hero.Child = dock;
        return hero;
    }

    private static Button HeroAction(string glyph, string label, Action click)
    {
        var b = new Button { Style = Ui.S("BaseButton"), Width = 104, Padding = new Thickness(8, 12, 8, 10), Margin = new Thickness(8, 0, 0, 0) };
        b.SetResourceReference(BackgroundProperty, "Brush.SidebarCard");
        var sp = new StackPanel();
        sp.Children.Add(Ui.Icon(glyph, 22, "Brush.Highlight").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center));
        sp.Children.Add(Ui.Wrap(label, size: 12.5).Also(t => { t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.HeroText"); t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 7, 0, 0); }));
        b.Content = sp;
        b.Click += (_, _) => click();
        System.Windows.Automation.AutomationProperties.SetName(b, label);
        return b;
    }

    private static DockPanel SectionHeader(string title, string? link, Action? onLink)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        if (link != null)
        {
            var b = new Button { Style = Ui.S("LinkButton"), Content = link };
            b.Click += (_, _) => onLink?.Invoke();
            DockPanel.SetDock(b, Dock.Right);
            dock.Children.Add(b);
        }
        dock.Children.Add(new TextBlock { Text = title, Style = Ui.S("CardTitle"), VerticalAlignment = VerticalAlignment.Center });
        return dock;
    }

    private static Button FavoriteCard(Contact c)
    {
        var sp = new StackPanel();
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        top.Children.Add(Ui.Icon(Ic.Star, 14, "Brush.Gold", filled: true).Also(i => { i.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(i, Dock.Right); }));
        top.Children.Add(Ui.Avatar(c, 46).Also(a => a.HorizontalAlignment = HorizontalAlignment.Left));
        sp.Children.Add(top);
        sp.Children.Add(Ui.Text(c.Name, size: 14.5, weight: FontWeights.SemiBold));
        sp.Children.Add(Ui.Text(c.Nickname ?? c.PrimaryPhone ?? c.Subtitle, muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 2, 0, 0)));
        var card = Ui.Card(sp, new Thickness(18, 16, 18, 16));
        var b = new Button { Style = Ui.S("CardButton"), Content = card };
        System.Windows.Automation.AutomationProperties.SetName(b, c.Name);
        b.Click += (_, _) => MainWindow.Instance?.OpenContact(c);
        return b;
    }

    private static Button Row(UIElement lead, string title, string subtitle, string right, Action click)
    {
        var b = new Button { Style = Ui.S("BaseButton"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(-10, 0, -10, 0) };
        var row = new DockPanel();
        if (lead is FrameworkElement fe) fe.Margin = new Thickness(0, 0, 11, 0);
        DockPanel.SetDock(lead, Dock.Left);
        row.Children.Add(lead);
        row.Children.Add(Ui.Text(right, muted: true, size: 12).Also(x => { x.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(x, Dock.Right); }));
        var texts = new StackPanel();
        texts.Children.Add(Ui.Text(title, size: 13.5));
        texts.Children.Add(Ui.Text(subtitle, muted: true, size: 11.5));
        row.Children.Add(texts);
        b.Content = row;
        b.Click += (_, _) => click();
        System.Windows.Automation.AutomationProperties.SetName(b, title);
        return b;
    }

    private static FrameworkElement BirthdaysCard()
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(Ic.Cake, "Coming up", null, new Button { Style = Ui.S("LinkButton"), Content = "All dates" }
            .Also(b => b.Click += (_, _) => MainWindow.Instance?.GoTo("birthdays"))));
        foreach (var u in Dates.Upcoming(AddressBook.Contacts).Take(6))
        {
            var target = u.Contact;
            sp.Children.Add(Row(Ui.Avatar(u.Contact, 28), u.Contact.Name, u.What, u.WhenText, () => MainWindow.Instance?.OpenContact(target)));
        }
        return Ui.Card(sp);
    }

    private static FrameworkElement RecentCard()
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(Ic.History, "Recently added"));
        foreach (var c in AddressBook.Contacts.OrderByDescending(x => x.Created).Take(6))
        {
            var target = c;
            sp.Children.Add(Row(Ui.Avatar(c, 28), c.Name, c.Subtitle, When.Ago(c.Created), () => MainWindow.Instance?.OpenContact(target)));
        }
        return Ui.Card(sp);
    }

    private static FrameworkElement GroupsCard()
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(Ic.ContactGroup, "Groups", null, new Button { Style = Ui.S("LinkButton"), Content = "Everyone" }
            .Also(b => b.Click += (_, _) => MainWindow.Instance?.OpenGroup("all"))));
        foreach (var g in Groups.All.Skip(2))
        {
            int n = AddressBook.Count(g.Key);
            if (n == 0) continue;
            var key = g.Key;
            var names = string.Join(", ", AddressBook.InGroup(g.Key).Take(2).Select(c => c.IsBusiness ? c.Name : c.First));
            sp.Children.Add(Row(Ui.Icon(g.Glyph, 16, "Brush.Accent").Also(i => i.Width = 22), g.Title, names, n.ToString(), () => MainWindow.Instance?.OpenGroup(key)));
        }
        return Ui.Card(sp);
    }

    private static FrameworkElement NextCard()
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(Ic.Sparkle, "Coming to ContactHawk", "ROADMAP"));
        var grid = new UniformGrid { Columns = 2 };
        foreach (var m in ModuleCatalog.Sidebar.Where(m => m.IsComingSoon))
        {
            var key = m.Key;
            grid.Children.Add(Row(Ui.Icon(m.Glyph, 16, "Brush.Accent").Also(i => i.Width = 22), m.Title, m.Tagline, "", () => MainWindow.Instance?.GoTo(key)).Also(b => b.Margin = new Thickness(-10, 0, 8, 0)));
        }
        sp.Children.Add(grid);
        return Ui.Card(sp);
    }
}
