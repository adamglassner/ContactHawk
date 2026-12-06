using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ContactHawk.Models;
using ContactHawk.Services;

namespace ContactHawk.Views;

/// <summary>Birthdays: every birthday and anniversary over the next year, month by month, with who's turning what.
/// Clicking someone opens their card. Reminders and showing them in DayHawk are coming soon.</summary>
public sealed class BirthdaysView : UserControl
{
    public IReadOnlyList<UpcomingDate> Upcoming { get; }

    public BirthdaysView()
    {
        Upcoming = Dates.Upcoming(AddressBook.Contacts);
        var root = new StackPanel();

        // Title
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 22) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(Ui.MakeButton(Ic.Alert, "Reminders", primary: false, () => MainWindow.Instance?.GoTo("settings")).Also(b => { b.Margin = new Thickness(0, 0, 8, 0); b.ToolTip = "Reminder settings"; }));
        buttons.Children.Add(Ui.MakeButton(Ic.CalendarStar, BytehawkLinks.Uses("dayhawk") ? "Show in DayHawk" : "Add all to my calendar", primary: true, AddAllToCalendar));
        DockPanel.SetDock(buttons, Dock.Right);
        header.Children.Add(buttons);
        var tile = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 16, 0) };
        tile.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
        tile.Child = Ui.Icon(Ic.Cake, 24, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center);
        header.Children.Add(tile);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = "Birthdays", Style = Ui.S("PageTitle") });
        titles.Children.Add(new TextBlock { Text = ModuleCatalog.Birthdays.Tagline, Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        header.Children.Add(titles);
        root.Children.Add(header);

        // Summary tiles
        var tiles = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -14, 20) };
        tiles.Children.Add(Tile("Next 7 days", Upcoming.Count(u => u.DaysAway < 7).ToString(), Ic.Clock));
        tiles.Children.Add(Tile("Next 30 days", Upcoming.Count(u => u.DaysAway < 30).ToString(), Ic.Calendar));
        tiles.Children.Add(Tile("Birthdays this year", Upcoming.Count(u => u.Kind == "Birthday").ToString(), Ic.Cake));
        tiles.Children.Add(Tile("Anniversaries", Upcoming.Count(u => u.Kind == "Anniversary").ToString(), Ic.Heart));
        root.Children.Add(tiles);

        if (Upcoming.Count == 0)
        {
            root.Children.Add(Ui.Card(Ui.Text("Add a birthday to someone's card and it shows here.", muted: true)));
        }

        // Month by month
        foreach (var month in Upcoming.GroupBy(u => new DateTime(u.Next.Year, u.Next.Month, 1)))
        {
            var sp = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            head.Children.Add(Ui.Text($"{month.Count()}", muted: true, size: 12.5).Also(t => DockPanel.SetDock(t, Dock.Right)));
            head.Children.Add(new TextBlock { Text = month.Key.ToString(month.Key.Year == DateTime.Today.Year ? "MMMM" : "MMMM yyyy"), Style = Ui.S("CardTitle") });
            sp.Children.Add(head);
            foreach (var u in month) sp.Children.Add(Row(u));
            root.Children.Add(Ui.Card(sp).Also(c => c.Margin = new Thickness(0, 0, 0, 14)));
        }

        Content = root;
    }

    /// <summary>Every birthday and anniversary as a yearly calendar (DayHawk subscribes to the shared feed; otherwise
    /// an .ics file opens in Windows' calendar app).</summary>
    private static void AddAllToCalendar()
    {
        if (BytehawkLinks.Uses("dayhawk")) { BytehawkLinks.WriteShared(); BytehawkLinks.Open("dayhawk"); return; }
        var dlg = new Microsoft.Win32.SaveFileDialog { Title = "Save the birthdays calendar", FileName = "Birthdays", Filter = "Calendar (*.ics)|*.ics" };
        if (dlg.ShowDialog() != true) return;
        System.IO.File.WriteAllText(dlg.FileName, CalendarFiles.Feed(AddressBook.Contacts), new System.Text.UTF8Encoding(false));
        Toaster.Show("Saved. Open the file to add every birthday and anniversary to your calendar.");
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dlg.FileName) { UseShellExecute = true }); } catch { }
    }

    private static Border Tile(string label, string value, string glyph)
    {
        var sp = new StackPanel();
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        top.Children.Add(Ui.Icon(glyph, 14, "Brush.Accent").Also(i => i.Margin = new Thickness(0, 0, 8, 0)));
        top.Children.Add(new TextBlock { Text = label, Style = Ui.S("Muted"), FontSize = 13 });
        sp.Children.Add(top);
        sp.Children.Add(new TextBlock { Text = value, Style = Ui.S("BigNumber") });
        return Ui.Card(sp).Also(c => c.Margin = new Thickness(0, 0, 14, 0));
    }

    private static Button Row(UpcomingDate u)
    {
        var b = new Button { Style = Ui.S("BaseButton"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(-10, 0, -10, 0) };
        var row = new DockPanel();
        row.Children.Add(Ui.Avatar(u.Contact, 36).Also(a => { a.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(a, Dock.Left); }));

        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MinWidth = 120 };
        right.Children.Add(Ui.Text(u.WhenText, size: 13.5, weight: FontWeights.SemiBold, brushKey: u.DaysAway < 7 ? "Brush.Accent" : null).Also(t => t.HorizontalAlignment = HorizontalAlignment.Right));
        right.Children.Add(Ui.Text(u.DaysAway switch { 0 => "today", 1 => "in 1 day", var d => $"in {d} days" }, muted: true, size: 12).Also(t => t.HorizontalAlignment = HorizontalAlignment.Right));
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(right);

        var badge = u.Kind == "Birthday"
            ? Ui.Badge(u.What, "Brush.Accent", "Brush.AccentSoft", Ic.Cake)
            : Ui.Badge(u.What, "Brush.Gold", "Brush.GoldSoft", Ic.Heart);
        badge.Margin = new Thickness(12, 0, 12, 0);
        DockPanel.SetDock(badge, Dock.Right);
        row.Children.Add(badge);

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Ui.Text(u.Contact.Name, size: 14, weight: FontWeights.SemiBold));
        texts.Children.Add(Ui.Text(u.Contact.Subtitle, muted: true, size: 12));
        row.Children.Add(texts);

        b.Content = row;
        System.Windows.Automation.AutomationProperties.SetName(b, $"{u.Contact.Name}: {u.What}, {u.WhenText}");
        b.Click += (_, _) => MainWindow.Instance?.OpenContact(u.Contact);
        return b;
    }
}
