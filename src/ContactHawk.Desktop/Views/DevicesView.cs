using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using ContactHawk.Models;
using ContactHawk.Services;
using ContactHawk.Sync;

namespace ContactHawk.Views;

/// <summary>Devices & sync: connect to your own ContactHawk Server (or see how to get one), then sync status, address
/// books, signed-in devices, CardDAV for phones, and changing your password.</summary>
public sealed class DevicesView : UserControl
{
    private readonly StackPanel _devices = new();

    public DevicesView()
    {
        var root = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 22) };
        var tile = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 16, 0) };
        tile.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
        tile.Child = Ui.Icon(Ic.CloudSync, 24, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center);
        header.Children.Add(tile);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = "Devices & sync", Style = Ui.S("PageTitle") });
        titles.Children.Add(new TextBlock { Text = "Keep contacts on this PC, or sync them with your own ContactHawk Server.", Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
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

        if (SyncService.IsConnected) Connected(left, right);
        else NotConnected(left, right);
        Content = root;
    }

    private static Border Card(StackPanel sp) => Ui.Card(sp).Also(c => c.Margin = new Thickness(0, 0, 0, 16));

    private static FrameworkElement Field(string label, UIElement input, string? hint = null)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        sp.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        sp.Children.Add(input);
        if (hint != null) sp.Children.Add(Ui.Wrap(hint, muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 5, 0, 0)));
        return sp;
    }

    // ----- Not connected -----

    private static void NotConnected(StackPanel left, StackPanel right)
    {
        var s = App.Settings;
        var form = new StackPanel();
        form.Children.Add(Ui.CardHeader(Ic.PlugConnected, "Connect to your server"));
        var url = new TextBox { Text = s.ServerUrl ?? "" };
        var user = new TextBox { Text = s.ServerUser ?? "" };
        var pass = new PasswordBox();
        System.Windows.Automation.AutomationProperties.SetName(url, "Server address");
        System.Windows.Automation.AutomationProperties.SetName(user, "Username");
        System.Windows.Automation.AutomationProperties.SetName(pass, "Password");
        int here = AddressBook.Contacts.Count;
        var upload = new CheckBox { Content = $"Also sync the {here} contact{(here == 1 ? "" : "s")} already on this PC", IsChecked = true, Margin = new Thickness(0, 2, 0, 12) };
        form.Children.Add(Field("Server address", url, "Like 192.168.1.20 or myserver:8592 (the server's web panel shows it)."));
        form.Children.Add(Field("Username", user));
        form.Children.Add(Field("Password", pass));
        if (here > 0) form.Children.Add(upload);
        var error = Ui.Wrap("", size: 12.5).Also(t => { t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Danger"); t.Margin = new Thickness(0, 0, 0, 10); t.Visibility = Visibility.Collapsed; });
        form.Children.Add(error);
        Button? connect = null;
        connect = Ui.MakeButton(Ic.CloudSync, "Connect", primary: true, async () =>
        {
            if (url.Text.Trim().Length == 0 || user.Text.Trim().Length == 0 || pass.Password.Length == 0) { Show(error, "Fill in the server address, your username and your password."); return; }
            connect!.IsEnabled = false;
            ((TextBlock)((StackPanel)connect.Content).Children[1]).Text = "Connecting…";
            string? problem = await SyncService.ConnectAsync(url.Text, user.Text.Trim(), pass.Password, upload.IsChecked == true || here == 0);
            if (problem != null && !SyncService.IsConnected)
            {
                Show(error, problem);
                connect.IsEnabled = true;
                ((TextBlock)((StackPanel)connect.Content).Children[1]).Text = "Connect";
                return;
            }
            Toaster.Show(problem == null ? "Connected. Your contacts are syncing." : $"Connected, but the first sync didn't finish: {problem}");
            MainWindow.Instance?.GoTo("devices", force: true);
        });
        connect.HorizontalAlignment = HorizontalAlignment.Left;
        form.Children.Add(connect);
        left.Children.Add(Card(form));

        var local = new StackPanel();
        local.Children.Add(Ui.CardHeader(Ic.Laptop, "Right now: on this PC only"));
        local.Children.Add(Ui.Wrap($"Your {here} contacts are saved in a file on this PC and nothing leaves it. Connect a server to have them on your other PCs too, and on your phone through CardDAV. You can disconnect any time and keep everything here.", muted: true, lineHeight: 20));
        left.Children.Add(Card(local));

        var get = new StackPanel();
        get.Children.Add(Ui.CardHeader(Ic.Server, "Don't have a server yet?"));
        get.Children.Add(Ui.Wrap("ContactHawk Server is free and runs on a PC that stays on, a NAS, a Raspberry Pi or anything with Docker. One server is enough for the whole family: everyone gets an account, and you can share address books like Family.", lineHeight: 20).Also(t => t.Margin = new Thickness(0, 0, 0, 12)));
        foreach (var (how, what) in new[]
        {
            ("Windows", "Bytehawk Studio Launcher › Bytehawk Servers › ContactHawk Server › Install"),
            ("Linux / Pi", "Download from GitHub Releases, then sudo ./install.sh"),
            ("Docker", "docker run -d -p 8592:8592 -v contacthawk-data:/data ghcr.io/adamglassner/contacthawk-server"),
        })
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            row.Children.Add(Ui.Text(how, size: 12.5, weight: FontWeights.SemiBold).Also(t => { t.Width = 90; DockPanel.SetDock(t, Dock.Left); }));
            if (how == "Docker")
            {
                var copy = new Button { Style = Ui.S("BaseButton"), Padding = new Thickness(6), MinHeight = 28, ToolTip = "Copy", Content = Ui.Icon(Ic.Copy, 13, "Brush.TextMuted") };
                copy.Click += (_, _) => Copier.Copy(what, "Docker command");
                DockPanel.SetDock(copy, Dock.Right);
                row.Children.Add(copy);
            }
            row.Children.Add(Ui.Wrap(what, muted: true, size: 12.5));
            get.Children.Add(row);
        }
        get.Children.Add(Ui.Wrap("Then open the server's web panel (http://<server>:8592) to create your account.", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 10, 0, 10)));
        get.Children.Add(Ui.MakeButton(Ic.Open, "Server guide", primary: false, () => Open("https://github.com/adamglassner/ContactHawk/blob/main/server/README.md")).Also(b => b.HorizontalAlignment = HorizontalAlignment.Left));
        right.Children.Add(Card(get));
    }

    private static void Show(TextBlock t, string message)
    {
        t.Text = message;
        t.Visibility = Visibility.Visible;
    }

    private static void Open(string url)
    {
        if (SelfTest.IsRunning || Screenshots.IsRunning) return;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    // ----- Connected -----

    private void Connected(StackPanel left, StackPanel right)
    {
        var s = App.Settings;
        var status = new StackPanel();
        bool ok = SyncService.LastError == null;
        status.Children.Add(Ui.CardHeader(Ic.CloudSync, "Syncing", null,
            Ui.Badge(SyncService.StatusText, ok ? "Brush.Positive" : "Brush.Warn", ok ? "Brush.PositiveSoft" : "Brush.WarnSoft", ok ? Ic.CheckCircle : Ic.Warning)));
        status.Children.Add(Ui.Text(s.ServerUrl ?? "", size: 13.5, weight: FontWeights.SemiBold));
        status.Children.Add(Ui.Text($"Signed in as {s.ServerUser} on {Environment.MachineName}", muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, 2, 0, 12)));
        var buttons = new WrapPanel();
        Button? now = null;
        now = Ui.MakeButton(Ic.Sync, "Sync now", primary: true, async () =>
        {
            now!.IsEnabled = false;
            bool done = await SyncService.SyncNowAsync();
            Toaster.Show(done ? "Synced." : SyncService.LastError ?? "Couldn't sync.");
            MainWindow.Instance?.GoTo("devices", force: true);
        });
        now.Margin = new Thickness(0, 0, 8, 8);
        buttons.Children.Add(now);
        buttons.Children.Add(Ui.MakeButton(Ic.PlugDisconnected, "Disconnect…", primary: false, async () =>
        {
            if (!Prompts.Confirm("Disconnect from the server?", "This PC signs out and stops syncing. Every contact stays here (on this PC only), including the ones from shared address books, and nothing is deleted from the server.", "Disconnect", danger: false)) return;
            await SyncService.DisconnectAsync();
            Toaster.Show("Disconnected. Your contacts are on this PC only now.");
            MainWindow.Instance?.GoTo("devices", force: true);
        }).Also(b => b.Margin = new Thickness(0, 0, 8, 8)));
        buttons.Children.Add(Ui.MakeButton(Ic.Open, "Web panel", primary: false, () => Open(s.ServerUrl!)).Also(b => b.Margin = new Thickness(0, 0, 8, 8)));
        status.Children.Add(buttons);
        int localOnly = AddressBook.Contacts.Count(c => c.BookId == null);
        if (localOnly > 0)
        {
            status.Children.Add(Ui.Wrap($"{localOnly} contact{(localOnly == 1 ? " is" : "s are")} kept on this PC only and don't sync.", muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, 6, 0, 6)));
            status.Children.Add(Ui.MakeButton(Ic.CloudSync, "Sync them too", primary: false, () =>
            {
                var them = AddressBook.Contacts.Where(c => c.BookId == null).ToList();
                foreach (var c in them) c.BookId = SyncService.PersonalBook;
                AddressBook.Commit([.. them]);
                Toaster.Show($"{them.Count} contacts will sync.");
                MainWindow.Instance?.GoTo("devices", force: true);
            }).Also(b => b.HorizontalAlignment = HorizontalAlignment.Left));
        }
        left.Children.Add(Card(status));

        // Address books
        var books = new StackPanel();
        books.Children.Add(Ui.CardHeader(Ic.ContactGroup, "Address books"));
        foreach (var b in SyncService.Books)
        {
            int n = AddressBook.Contacts.Count(c => c.BookId == b.Id);
            var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
            row.Children.Add(Ui.Text($"{n} contact{(n == 1 ? "" : "s")}", muted: true, size: 12.5).Also(t => DockPanel.SetDock(t, Dock.Right)));
            row.Children.Add(Ui.Icon(b.Personal ? Ic.Person : Ic.People, 15, "Brush.Accent").Also(i => { i.Width = 26; DockPanel.SetDock(i, Dock.Left); }));
            var texts = new StackPanel();
            texts.Children.Add(Ui.Text(b.Name, size: 13.5, weight: FontWeights.SemiBold));
            texts.Children.Add(Ui.Text(b.Personal ? "Yours. Syncs to your PCs and phone." : $"Shared with {b.Members - 1} other{(b.Members == 2 ? "" : "s")}{(b.CanEdit ? "" : " · view only")}", muted: true, size: 12));
            row.Children.Add(texts);
            books.Children.Add(row);
        }
        books.Children.Add(Ui.Wrap("Pick a contact's address book in its editor. The server's admin makes shared address books in the web panel.", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 8, 0, 0)));
        left.Children.Add(Card(books));

        // Devices
        var dev = new StackPanel();
        dev.Children.Add(Ui.CardHeader(Ic.Devices, "Your devices"));
        dev.Children.Add(_devices);
        _devices.Children.Add(Ui.Text("Loading…", muted: true));
        right.Children.Add(Card(dev));
        Loaded += async (_, _) => await LoadDevices();

        // CardDAV
        var dav = new StackPanel();
        dav.Children.Add(Ui.CardHeader(Ic.Phone, "Phones and other apps (CardDAV)"));
        dav.Children.Add(Ui.Wrap("Add a CardDAV account on your phone with this address and your ContactHawk Server username and password. iPhone: Settings › Contacts › Accounts › Add account › Other. Android: DAVx⁵. Thunderbird: New CardDAV address book.", lineHeight: 20).Also(t => t.Margin = new Thickness(0, 0, 0, 10)));
        var urlRow = new DockPanel();
        var copy = new Button { Style = Ui.S("BaseButton"), Padding = new Thickness(8), MinHeight = 32, ToolTip = "Copy", Content = Ui.Icon(Ic.Copy, 14, "Brush.TextMuted") };
        copy.Click += (_, _) => Copier.Copy(SyncService.CardDavUrl ?? "", "CardDAV address");
        DockPanel.SetDock(copy, Dock.Right);
        urlRow.Children.Add(copy);
        urlRow.Children.Add(Ui.Text(SyncService.CardDavUrl ?? "", size: 13.5, weight: FontWeights.SemiBold));
        dav.Children.Add(urlRow);
        right.Children.Add(Card(dav));

        // Password
        var pw = new StackPanel();
        pw.Children.Add(Ui.CardHeader(Ic.Key, "Change your server password"));
        var oldPw = new PasswordBox();
        var newPw = new PasswordBox();
        var again = new PasswordBox();
        pw.Children.Add(Field("Current password", oldPw));
        pw.Children.Add(Field("New password", newPw, "At least 8 characters. Your phones need the new one too."));
        pw.Children.Add(Field("New password again", again));
        Button? change = null;
        change = Ui.MakeButton(Ic.Key, "Change password", primary: false, async () =>
        {
            if (newPw.Password != again.Password) { Toaster.Show("The new passwords don't match."); return; }
            if (newPw.Password.Length < 8) { Toaster.Show("Use at least 8 characters."); return; }
            change!.IsEnabled = false;
            try
            {
                await SyncService.ChangePasswordAsync(oldPw.Password, newPw.Password);
                Toaster.Show("Password changed.");
                oldPw.Clear(); newPw.Clear(); again.Clear();
            }
            catch (Exception ex) { Toaster.Show(ex.Message); }
            finally { change.IsEnabled = true; }
        });
        change.HorizontalAlignment = HorizontalAlignment.Left;
        pw.Children.Add(change);
        right.Children.Add(Card(pw));
    }

    private async Task LoadDevices()
    {
        List<DeviceInfo> list;
        try { list = await SyncService.DevicesAsync(); }
        catch (Exception ex)
        {
            _devices.Children.Clear();
            _devices.Children.Add(Ui.Wrap("Couldn't load the list: " + ex.Message, muted: true));
            return;
        }
        _devices.Children.Clear();
        foreach (var d in list.OrderByDescending(d => d.ThisDevice).ThenByDescending(d => d.LastSeen))
        {
            var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
            if (d.ThisDevice) row.Children.Add(Ui.Badge("This PC", "Brush.Accent", "Brush.AccentSoft").Also(b => DockPanel.SetDock(b, Dock.Right)));
            else
            {
                var device = d;
                var signOut = Ui.MakeButton(Ic.PlugDisconnected, "Sign out", primary: false, async () =>
                {
                    if (!Prompts.Confirm($"Sign out {device.Name}?", "It stops syncing until someone signs in on it again. Its contacts stay on it.", "Sign out", danger: false)) return;
                    try { await SyncService.SignOutDeviceAsync(device.Id); await LoadDevices(); }
                    catch (Exception ex) { Toaster.Show(ex.Message); }
                });
                DockPanel.SetDock(signOut, Dock.Right);
                row.Children.Add(signOut);
            }
            row.Children.Add(Ui.Icon(Ic.Laptop, 15, "Brush.Accent").Also(i => { i.Width = 26; DockPanel.SetDock(i, Dock.Left); }));
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(Ui.Text(d.Name, size: 13.5, weight: FontWeights.SemiBold));
            texts.Children.Add(Ui.Text($"{d.Platform} · ContactHawk {d.AppVersion} · last seen {When.Ago(d.LastSeen.ToLocalTime()).ToLowerInvariant()}", muted: true, size: 12));
            row.Children.Add(texts);
            _devices.Children.Add(row);
        }
        Devices = list.Count;
    }

    /// <summary>How many devices the list showed (self-test).</summary>
    public int Devices { get; private set; } = -1;
}
