using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ContactHawk.Models;
using ContactHawk.Services;

namespace ContactHawk.Views;

/// <summary>Bytehawk links: turn on, for each Bytehawk app, whether it may use your contacts, see which are
/// installed, and where the shared address book is kept.</summary>
public sealed class LinksView : UserControl
{
    public int AppCards { get; }

    public LinksView()
    {
        var s = App.Settings;
        var root = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 22) };
        var tile = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 16, 0) };
        tile.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
        tile.Child = Ui.Icon(Ic.PeopleLink, 24, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center);
        header.Children.Add(tile);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = "Bytehawk links", Style = Ui.S("PageTitle") });
        titles.Children.Add(new TextBlock { Text = "One address book for all your Bytehawk apps. Nothing is shared until you turn it on for an app.", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        header.Children.Add(titles);
        root.Children.Add(header);

        // ----- Shared address book -----
        var shared = new StackPanel();
        int linked = s.LinkedApps.Count;
        shared.Children.Add(Ui.CardHeader(Ic.Share, "Shared address book", null,
            Ui.Badge(linked == 0 ? "Not shared" : $"Shared with {linked} app{(linked == 1 ? "" : "s")}", linked == 0 ? "Brush.TextMuted" : "Brush.Positive", linked == 0 ? "Brush.SurfaceAlt" : "Brush.PositiveSoft", linked == 0 ? Ic.Lock : Ic.CheckCircle)));
        shared.Children.Add(Ui.Wrap(linked == 0
            ? "When you link an app below, ContactHawk keeps a copy of your contacts (and a birthdays calendar) in a folder only your Windows account can open, for the linked apps to read. Unlink every app and the copy is deleted."
            : "Linked apps read your contacts from this folder. It's updated a couple of seconds after every change, and deleted if you unlink every app.", muted: true, lineHeight: 20).Also(t => t.Margin = new Thickness(0, 0, 0, 10)));
        shared.Children.Add(Ui.Text(BytehawkLinks.SharedFolder, size: 12.5).Also(t => t.Margin = new Thickness(0, 0, 0, 10)));
        var buttons = new WrapPanel();
        var open = Ui.MakeButton(Ic.FolderOpen, "Open folder", primary: false, () => { try { Process.Start("explorer.exe", $"\"{BytehawkLinks.SharedFolder}\""); } catch { } });
        open.IsEnabled = linked > 0 && Directory.Exists(BytehawkLinks.SharedFolder);
        open.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(open);
        var cal = Ui.MakeButton(Ic.CalendarStar, "Copy birthdays calendar path", primary: false, () => Copier.Copy(Path.Combine(BytehawkLinks.SharedFolder, "birthdays.ics"), "Calendar file path"));
        cal.IsEnabled = linked > 0;
        cal.ToolTip = "Subscribe to this file in DayHawk or another calendar app to see every birthday and anniversary.";
        buttons.Children.Add(cal);
        shared.Children.Add(buttons);
        root.Children.Add(Ui.Card(shared).Also(c => c.Margin = new Thickness(0, 0, 0, 18)));

        // ----- Apps -----
        var grid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -14, 0) };
        foreach (var app in BytehawkLinks.Apps) grid.Children.Add(AppCard(app).Also(c => c.Margin = new Thickness(0, 0, 14, 14)));
        AppCards = BytehawkLinks.Apps.Count;
        root.Children.Add(grid);

        var dev = new StackPanel();
        dev.Children.Add(Ui.CardHeader(Ic.Code, "For app builders"));
        dev.Children.Add(Ui.Wrap("Linked apps read contacts.json (or contacts.vcf) and birthdays.ics from the shared folder, and can open a contact with ContactHawk.exe --open <id or email>. ContactHawk opens linked apps with --compose, --call, --message, --video, --new-event, --search and --new-task. LINKING.md in the ContactHawk repository has the details.", muted: true, lineHeight: 20));
        root.Children.Add(Ui.Card(dev).Also(c => c.Margin = new Thickness(0, 4, 0, 0)));
        Content = root;
    }

    private static FrameworkElement AppCard(BytehawkApp app)
    {
        bool installed = BytehawkLinks.IsInstalled(app.Id), linked = BytehawkLinks.IsLinked(app.Id);
        var sp = new StackPanel();
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var badge = installed
            ? Ui.Badge(linked ? "Linked" : "Installed", linked ? "Brush.Positive" : "Brush.Accent", linked ? "Brush.PositiveSoft" : "Brush.AccentSoft", linked ? Ic.PlugConnected : Ic.CheckCircle)
            : Ui.Badge(linked ? "Linked · not installed" : "Not installed", "Brush.TextMuted", "Brush.SurfaceAlt", Ic.PlugDisconnected);
        badge.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(badge, Dock.Right);
        top.Children.Add(badge);
        var icon = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 12, 0) };
        icon.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
        icon.Child = Ui.Icon(app.Glyph, 19, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center);
        DockPanel.SetDock(icon, Dock.Left);
        top.Children.Add(icon);
        var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        name.Children.Add(Ui.Text(app.Name, size: 15.5, weight: FontWeights.SemiBold));
        name.Children.Add(Ui.Text("Uses: " + app.Uses, muted: true, size: 12));
        top.Children.Add(name);
        sp.Children.Add(top);
        sp.Children.Add(Ui.Wrap(app.Does, lineHeight: 19).Also(t => t.Margin = new Thickness(0, 0, 0, 12)));

        var row = new DockPanel();
        var openApp = Ui.MakeButton(Ic.Open, "Open", primary: false, () => BytehawkLinks.Open(app.Id));
        openApp.IsEnabled = installed;
        DockPanel.SetDock(openApp, Dock.Right);
        row.Children.Add(openApp);
        var toggle = new CheckBox { Content = $"Let {app.Name} use my contacts", IsChecked = linked, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(toggle, $"Link {app.Name}");
        toggle.Checked += (_, _) => { BytehawkLinks.SetLinked(app.Id, true); Toaster.Show($"{app.Name} linked."); MainWindow.Instance?.GoTo("links", force: true); };
        toggle.Unchecked += (_, _) => { BytehawkLinks.SetLinked(app.Id, false); Toaster.Show($"{app.Name} unlinked."); MainWindow.Instance?.GoTo("links", force: true); };
        row.Children.Add(toggle);
        sp.Children.Add(row);
        if (!installed) sp.Children.Add(Ui.Wrap("Install it from the Bytehawk Studio Launcher. Until then ContactHawk uses Windows' own apps where it can.", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 8, 0, 0)));
        return Ui.Card(sp, new Thickness(18, 16, 18, 16));
    }
}
