using System.IO;
using ContactHawk.Models;

namespace ContactHawk.Services;

/// <summary>What to do with imported contacts who are already in the address book.</summary>
public enum DuplicateMode { Merge, Skip, AddAnyway }

public sealed record ImportResult(int Added, int Merged, int Skipped, int GroupsMade);

/// <summary>Reads contact files and adds what's in them to the address book.</summary>
public static class Importer
{
    public static readonly string[] Extensions = [".vcf", ".vcard", ".csv"];

    public static List<ImportedContact> Read(string path) =>
        Path.GetExtension(path).ToLowerInvariant() == ".csv" ? CsvContacts.ReadFile(path) : VCard.ReadFile(path);

    /// <summary>The existing contact each imported one matches, if any.</summary>
    public static Contact? Existing(Contact incoming, IReadOnlyList<Contact> existing, string country) =>
        existing.FirstOrDefault(e => Cleanup.Reason(e, incoming, country) != null);

    public static ImportResult Apply(IReadOnlyList<ImportedContact> items, DuplicateMode mode, string? groupId, bool makeGroups, string country = "1")
    {
        var existing = AddressBook.Contacts;
        int merged = 0, skipped = 0, groupsMade = 0;
        var add = new List<Contact>();
        var changed = new List<Contact>();
        var groupIds = new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var g in AddressBook.AllGroups.Where(g => !g.IsSmart)) groupIds[g.Name] = g.Id;

        foreach (var (c, names) in items)
        {
            if (groupId != null && !c.Groups.Contains(groupId)) c.Groups.Add(groupId);
            if (makeGroups)
            {
                foreach (var name in names)
                {
                    if (!groupIds.TryGetValue(name, out var id))
                    {
                        var g = new ContactGroup { Name = name, Color = ContactGroup.Colors[groupIds.Count % ContactGroup.Colors.Length] };
                        AddressBook.Data.Groups.Add(g);
                        groupIds[name] = id = g.Id;
                        groupsMade++;
                    }
                    if (!c.Groups.Contains(id)) c.Groups.Add(id);
                }
            }
            var match = mode == DuplicateMode.AddAnyway ? null : Existing(c, existing, country) ?? add.FirstOrDefault(a => Cleanup.Reason(a, c, country) != null);
            if (match == null) { add.Add(c); continue; }
            if (mode == DuplicateMode.Skip) { skipped++; continue; }
            Cleanup.MergeInto(match, c, country);
            if (!add.Contains(match) && !changed.Contains(match)) changed.Add(match);
            merged++;
        }
        if (add.Count > 0) AddressBook.AddMany(add);
        if (changed.Count > 0 || (add.Count == 0 && groupsMade > 0)) AddressBook.Commit([.. changed]);
        return new ImportResult(add.Count, merged, skipped, groupsMade);
    }
}
