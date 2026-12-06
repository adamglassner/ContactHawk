using System.Windows;
using System.Windows.Controls;
using ContactHawk.Models;
using ContactHawk.Services;

namespace ContactHawk.Views;

/// <summary>My card: your own contact card. Make one or pick yourself from your contacts, then edit it, show it as a
/// QR code for someone's phone, save it as a .vcf to send, or open it in Contacts.</summary>
public sealed class MyCardView : UserControl
{
    public MyCardView()
    {
        var root = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 22) };
        var tile = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 16, 0) };
        tile.SetResourceReference(Border.BackgroundProperty, "Brush.AccentSoft");
        tile.Child = Ui.Icon(Ic.PersonCircle, 24, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center);
        header.Children.Add(tile);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = "My card", Style = Ui.S("PageTitle") });
        titles.Children.Add(new TextBlock { Text = ModuleCatalog.MyCard.Tagline, Style = Ui.S("Muted"), FontSize = 14, Margin = new Thickness(0, 4, 0, 0) });
        header.Children.Add(titles);
        root.Children.Add(header);

        if (AddressBook.Me is Contact me) root.Children.Add(Card(me));
        else root.Children.Add(Empty());
        Content = root;
    }

    private static FrameworkElement Empty()
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 20), MaxWidth = 460 };
        sp.Children.Add(Ui.Icon(Ic.PersonCircle, 44, "Brush.Accent").Also(i => i.HorizontalAlignment = HorizontalAlignment.Center));
        sp.Children.Add(Ui.Text("You don't have a card yet", size: 17, weight: FontWeights.SemiBold).Also(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 14, 0, 6); }));
        sp.Children.Add(Ui.Wrap("Put your own phone numbers, emails, address and birthday on a card. Share it with a QR code or a .vcf file, and Home greets you by name.", muted: true, lineHeight: 20)
            .Also(t => { t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 0, 0, 18); }));
        sp.Children.Add(Ui.MakeButton(Ic.PersonAdd, "Make my card", primary: true, () => ContactActions.CreateMyCard()).Also(b => { b.HorizontalAlignment = HorizontalAlignment.Stretch; b.Margin = new Thickness(0, 0, 0, 8); }));
        var choose = Ui.MakeButton(Ic.People, "I'm already in my contacts…", primary: false, () => ContactActions.ChooseMyCard());
        choose.HorizontalAlignment = HorizontalAlignment.Stretch;
        choose.IsEnabled = AddressBook.Contacts.Count > 0;
        sp.Children.Add(choose);
        return Ui.Card(sp, new Thickness(28, 24, 28, 24));
    }

    private static FrameworkElement Card(Contact me)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        // The card itself
        var sp = new StackPanel();
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        top.Children.Add(Ui.Avatar(me, 84).Also(a => { a.Margin = new Thickness(0, 0, 20, 0); DockPanel.SetDock(a, Dock.Left); }));
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(new TextBlock { Text = me.FullName, Style = Ui.S("PageTitle"), FontSize = 26, TextTrimming = TextTrimming.CharacterEllipsis });
        string line = string.Join(" · ", new[] { me.JobTitle, me.Company }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (line.Length > 0) names.Children.Add(Ui.Text(line, muted: true, size: 14).Also(t => t.Margin = new Thickness(0, 3, 0, 0)));
        names.Children.Add(Ui.Badge("Me", "Brush.Accent", "Brush.AccentSoft", Ic.PersonCircle).Also(b => b.Margin = new Thickness(0, 8, 0, 0)));
        top.Children.Add(names);
        sp.Children.Add(top);
        void Line(string glyph, string label, string value)
        {
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
            var copy = new Button { Style = Ui.S("BaseButton"), Padding = new Thickness(7), MinHeight = 30, MinWidth = 30, ToolTip = "Copy", Content = Ui.Icon(Ic.Copy, 14, "Brush.TextMuted") };
            copy.Click += (_, _) => Copier.Copy(value, label);
            DockPanel.SetDock(copy, Dock.Right);
            row.Children.Add(copy);
            row.Children.Add(Ui.Icon(glyph, 15, "Brush.Accent").Also(i => { i.Width = 28; i.VerticalAlignment = VerticalAlignment.Top; i.Margin = new Thickness(0, 2, 0, 0); DockPanel.SetDock(i, Dock.Left); }));
            var t = new StackPanel();
            t.Children.Add(Ui.Text(label, muted: true, size: 12));
            t.Children.Add(Ui.Wrap(value, size: 14));
            row.Children.Add(t);
            sp.Children.Add(row);
        }
        foreach (var p in me.Phones) Line(Ic.Call, $"{p.Label} phone", p.Value);
        foreach (var e in me.Emails) Line(Ic.Mail, $"{e.Label} email", e.Value);
        foreach (var a in me.Addresses) Line(Ic.Location, $"{a.Label} address", a.Value);
        foreach (var w in me.Websites) Line(Ic.Globe, "Website", w);
        if (me.Birthday is DateTime b) Line(Ic.Cake, "Birthday", Dates.Pretty(b));
        if (me.Phones.Count + me.Emails.Count + me.Addresses.Count == 0)
            sp.Children.Add(Ui.Wrap("Add your phone number and email so the card is worth sharing.", muted: true).Also(t => t.Margin = new Thickness(0, 6, 0, 0)));
        grid.Children.Add(Ui.Card(sp, new Thickness(24, 22, 24, 18)).At(0));

        // What to do with it
        var acts = new StackPanel();
        acts.Children.Add(Ui.CardHeader(Ic.Share, "Share it"));
        var qr = new Image { Width = 180, Height = 180, Margin = new Thickness(0, 0, 0, 10), HorizontalAlignment = HorizontalAlignment.Left };
        try { qr.Source = QrCodes.Image(QrCodes.ContactText(me)); } catch { }
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(qr, System.Windows.Media.BitmapScalingMode.NearestNeighbor);
        acts.Children.Add(new Border { Background = System.Windows.Media.Brushes.White, CornerRadius = new CornerRadius(12), Padding = new Thickness(8), HorizontalAlignment = HorizontalAlignment.Left, Child = qr, Margin = new Thickness(0, 0, 0, 8) });
        acts.Children.Add(Ui.Wrap("Someone points their phone's camera at this to add you.", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 0, 0, 14)));
        void Act(string glyph, string text, bool primary, Action click) =>
            acts.Children.Add(Ui.MakeButton(glyph, text, primary, click).Also(x => { x.HorizontalAlignment = HorizontalAlignment.Stretch; x.Margin = new Thickness(0, 0, 0, 8); }));
        Act(Ic.Pencil, "Edit my card", true, () => ContactActions.Edit(me));
        Act(Ic.QrCode, "Show the QR code bigger", false, () => new QrDialog(me).ShowDialog());
        Act(Ic.Share, "Save as a .vcf file…", false, () => ContactActions.SaveCard(me));
        Act(Ic.Copy, "Copy my details", false, () => Copier.Copy(TextCard(me), "Your details"));
        Act(Ic.ContactCard, "Open in Contacts", false, () => MainWindow.Instance?.OpenContact(me));
        acts.Children.Add(new Button { Style = Ui.S("LinkButton"), Content = "This isn't me", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) }
            .Also(x => x.Click += (_, _) => { AddressBook.SetMe(null); Toaster.Show("You don't have a card now. The contact is still in your contacts."); }));
        grid.Children.Add(Ui.Card(acts).At(2));
        return grid;
    }

    /// <summary>Your details as plain text, for pasting into a message.</summary>
    public static string TextCard(Contact me)
    {
        var lines = new List<string> { me.FullName };
        string job = string.Join(", ", new[] { me.JobTitle, me.Company }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (job.Length > 0 && !me.IsBusiness) lines.Add(job);
        lines.AddRange(me.Phones.Select(p => $"{p.Label}: {p.Value}"));
        lines.AddRange(me.Emails.Select(e => $"{e.Label} email: {e.Value}"));
        lines.AddRange(me.Addresses.Select(a => $"{a.Label}: {a.Value.Replace("\n", ", ")}"));
        lines.AddRange(me.Websites);
        return string.Join(Environment.NewLine, lines);
    }
}
