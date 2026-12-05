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
        AddressBook.Add(dlg.Result);
        Toaster.Show($"{dlg.Result.Name} added.");
        MainWindow.Instance?.OpenContact(dlg.Result);
        return dlg.Result;
    }

    public static void Edit(Contact c)
    {
        var dlg = new ContactEditor(c);
        if (dlg.ShowDialog() != true) return;
        if (dlg.DeleteRequested) { Trash(c); return; }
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

    /// <summary>A menu header with a check mark in front when <paramref name="on"/>.</summary>
    public static StackPanel CheckHeader(bool on, string text)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(Ui.Icon(on ? Ic.Check : "", 13, "Brush.Accent").Also(i => i.Width = 24));
        sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return sp;
    }
}
