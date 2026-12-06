using System.Windows;
using System.Windows.Controls;
using ContactHawk.Models;
using ContactHawk.Services;

namespace ContactHawk.Views;

/// <summary>The things you can do to contacts from anywhere in the app (menus, buttons, shortcuts).</summary>
public static class ContactActions
{
    /// <summary>Opens the editor for a new contact (in <paramref name="group"/> when it's a normal group).</summary>
    public static Contact? New(string? group = null)
    {
        var dlg = new ContactEditor(null, group);
        if (dlg.ShowDialog() != true) return null;
        AddressBook.Add(dlg.Result, keepBookChoice: SyncService.IsConnected);
        Toaster.Show($"{dlg.Result.Name} added.");
        MainWindow.Instance?.OpenContact(dlg.Result);
        return dlg.Result;
    }

    public static void Edit(Contact c)
    {
        var dlg = new ContactEditor(c, null, isMyCard: AddressBook.IsMe(c));
        if (dlg.ShowDialog() != true) return;
        if (dlg.DeleteRequested) { Trash(c); return; }
        if (SyncService.IsConnected) c.BookId = dlg.Result.BookId;
        AddressBook.Update(c, dlg.Result);
        Toaster.Show($"{c.Name} saved.");
    }

    public static void Trash(Contact c)
    {
        AddressBook.MoveToTrash(c);
        Toaster.Show($"{c.Name} moved to the Trash. Restore them from Trash within {AddressBook.TrashDays} days.");
    }

    public static Contact Duplicate(Contact c)
    {
        var copy = c.Clone();
        copy.Id = Contact.NewId();
        copy.ServerRev = 0;
        copy.AddressBook = AddressBooks.ThisPc;
        if (!copy.IsBusiness) copy.First = copy.First.Length > 0 ? copy.First + " (copy)" : copy.First;
        else copy.Company += " (copy)";
        AddressBook.Add(copy);
        Toaster.Show($"Made a copy of {c.Name}.");
        MainWindow.Instance?.OpenContact(copy);
        return copy;
    }

    public static void EditGroups(Contact c)
    {
        var dlg = new PickGroupsDialog(c.Name, c.Groups);
        if (dlg.ShowDialog() != true) return;
        var keep = c.Groups.Where(id => Groups.Find(id) is null or { IsSmart: true });
        AddressBook.SetGroups(c, dlg.Chosen.Concat(keep));
        Toaster.Show($"Groups saved for {c.Name}.");
    }

    /// <summary>Marks a contact as a business (shown by its company name) or back as a person.</summary>
    public static void ToggleBusiness(Contact c)
    {
        if (!c.IsBusiness && string.IsNullOrWhiteSpace(c.Company))
        {
            Toaster.Show("Add the business's name in Company first.");
            Edit(c);
            return;
        }
        if (c.IsBusiness && c.PersonName.Length == 0)
        {
            Toaster.Show("Add a person's name first, so it has something to show instead of the company.");
            Edit(c);
            return;
        }
        c.Business = !c.IsBusiness;
        AddressBook.Commit(c);
        Toaster.Show(c.Business ? $"{c.Name} is marked as a business." : $"{c.Name} is marked as a person.");
    }

    /// <summary>Makes a new contact and sets it as your card.</summary>
    public static Contact? CreateMyCard()
    {
        var dlg = new ContactEditor(null, null, isMyCard: true);
        if (dlg.ShowDialog() != true) return null;
        AddressBook.Add(dlg.Result, keepBookChoice: SyncService.IsConnected);
        AddressBook.SetMe(dlg.Result);
        Toaster.Show("Your card is ready.");
        MainWindow.Instance?.GoTo("me", force: true);
        return dlg.Result;
    }

    /// <summary>Picks a contact who is you.</summary>
    public static void ChooseMyCard()
    {
        var anyone = new Contact { Id = "-" };
        var dlg = new PickContactDialog(anyone, "Which one is you?", "Pick yourself from your contacts.", "This is me");
        dlg.Title = "Which one is you?";
        if (dlg.ShowDialog() != true || dlg.Chosen is not Contact me) return;
        AddressBook.SetMe(me);
        Toaster.Show($"{me.Name} is now your card.");
        MainWindow.Instance?.GoTo("me", force: true);
    }

    /// <summary>Saves one contact as a .vcf file (to email, text or send to a phone).</summary>
    public static void SaveCard(Contact c)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Title = "Save contact card", FileName = c.FullName.Length > 0 ? c.FullName : "Contact", Filter = "vCard (*.vcf)|*.vcf" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            ImportExportView.ExportTo(dlg.FileName, [c], "vcf");
            Toaster.Show($"Saved {System.IO.Path.GetFileName(dlg.FileName)}.");
        }
        catch (Exception ex)
        {
            Prompts.Info("Couldn't save it", ex.Message, Ic.Warning);
        }
    }

    /// <summary>Merges another contact into this one (picked from a list); the other goes to the Trash.</summary>
    public static void MergeWith(Contact c)
    {
        var dlg = new PickContactDialog(c, $"Merge with {c.Name}", "Pick who to merge into them. Every detail is kept; the other contact goes to the Trash.", "Merge");
        if (dlg.ShowDialog() != true || dlg.Chosen is not Contact other) return;
        Cleanup.Merge([c, other], App.Settings.PhoneCountry);
        Toaster.Show($"Merged {other.Name} into {c.Name}.");
        MainWindow.Instance?.OpenContact(c);
    }

    /// <summary>A menu header with a check mark in front when <paramref name="on"/>.</summary>
    public static StackPanel CheckHeader(bool on, string text)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(Ui.Icon(on ? Ic.Check : "", 13, "Brush.Accent").Also(i => i.Width = 24));
        sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return sp;
    }
}
