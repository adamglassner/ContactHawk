namespace ContactHawk.Models;

/// <summary>
/// Every section of ContactHawk. Home, Contacts and Birthdays have their own pages; everything else uses the generic
/// ComingSoonView built from this data. Add a module here and it appears in the sidebar automatically.
/// </summary>
public static class ModuleCatalog
{
    public static readonly ModuleInfo Home = new()
    {
        Key = "home", Title = "Home", Glyph = Ic.Home, IsComingSoon = false,
        Tagline = "Favorites, birthdays coming up and recently added people at a glance.",
    };

    public static readonly ModuleInfo MyCard = new()
    {
        Key = "me", Title = "My card", Glyph = Ic.PersonCircle, IsComingSoon = false,
        Tagline = "Your own contact card, to keep your details in one place and share them.",
    };

    public static readonly ModuleInfo ContactsPage = new()
    {
        Key = "contacts", Title = "Contacts", Glyph = Ic.ContactCard, IsComingSoon = false,
        Tagline = "Everyone in your address book, with their phones, emails, addresses and notes.",
    };

    public static readonly ModuleInfo Birthdays = new()
    {
        Key = "birthdays", Title = "Birthdays", Glyph = Ic.Cake, IsComingSoon = false,
        Tagline = "Birthdays and anniversaries coming up over the next year.",
    };

    public static readonly IReadOnlyList<ModuleInfo> Sidebar =
    [
        Home,
        MyCard,
        ContactsPage,
        Birthdays,
        new()
        {
            Key = "groups", Title = "Groups", Glyph = Ic.ContactGroup, IsComingSoon = false,
            Tagline = "Make your own groups and smart groups that fill themselves.",
            Description = "The sample already sorts people into Family, Friends, Work, Neighbors, School and Services. Soon you'll be able to make, rename, color and delete your own groups, drag people into them, and set up smart groups that fill themselves (everyone at a company, everyone in a town, everyone with a birthday this month). Email or message a whole group at once through InboxHawk and RingHawk.",
            PrimaryAction = "New group",
            Kpis = ["Groups", "Smart groups", "People in a group"],
            Columns = ["Group", "People", "Type", "Updated"],
            Features =
            [
                "Create, rename, color and delete groups",
                "Drag and drop people into groups",
                "Smart groups with rules (company, town, tag, birthday month)",
                "Email a group with InboxHawk",
                "Message or call a group with RingHawk",
                "Share a group with your family through ContactHawk Server",
            ],
        },
        new()
        {
            Key = "links", Title = "Bytehawk links", Glyph = Ic.PeopleLink, IsComingSoon = false,
            Tagline = "Use your contacts in InboxHawk, RingHawk, DayHawk and the other Bytehawk apps.",
            Description = "Linking is optional and off until you turn it on for each app. Once it's on, ContactHawk becomes the one address book for the Bytehawk apps: InboxHawk fills in addresses as you type and shows a contact's emails, RingHawk calls and messages them, DayHawk shows their birthdays and invites them to events, VaultHawk can share a login with someone in your family, LedgerHawk uses them as payees and TaskHawk can assign them tasks. Each contact's page shows everything linked to them.",
            PrimaryAction = "Link an app",
            Kpis = ["Linked apps", "Contacts used", "Last synced"],
            Columns = ["App", "What it uses", "Status", "Linked"],
            Features =
            [
                "InboxHawk: address autocomplete and a contact's email history",
                "RingHawk: call, video call and message from a contact",
                "DayHawk: birthdays and anniversaries on your calendar",
                "VaultHawk: share logins with family contacts",
                "LedgerHawk: payees and who owes who",
                "TaskHawk: assign tasks to people",
                "Turn each link on or off separately",
                "Works with or without ContactHawk Server",
            ],
        },
        new()
        {
            Key = "import", Title = "Import & export", Glyph = Ic.Import, IsComingSoon = false,
            Tagline = "Bring contacts in from your phone, Google, Outlook or a file, and back them up.",
            Description = "Import contacts from vCard (.vcf) files, CSV, Google Contacts, Outlook and iCloud exports, with a preview first and duplicates matched up before anything is added. Export everyone or a group to vCard or CSV, or print an address list or mailing labels (with PrintHawk).",
            PrimaryAction = "Import contacts",
            Kpis = ["Last import", "Last export", "Backups"],
            Columns = ["File", "Contacts", "Format", "Date"],
            Features =
            [
                "vCard 2.1, 3.0 and 4.0 (.vcf)",
                "CSV from Google, Outlook and other apps",
                "Preview and match duplicates before importing",
                "Export everyone or a group to vCard or CSV",
                "Contact photos",
                "Printable address list and mailing labels",
            ],
        },
        new()
        {
            Key = "cleanup", Title = "Merge & clean up", Glyph = Ic.Merge, IsComingSoon = false,
            Tagline = "Find duplicates and fix messy numbers and missing details.",
            Description = "ContactHawk will spot people who are in your address book twice (same name, phone or email) and merge them in one click, keeping every detail. It also tidies phone number formats, finds contacts with no way to reach them, and lists details that look out of date.",
            PrimaryAction = "Scan now",
            Kpis = ["Possible duplicates", "Incomplete", "Fixed"],
            Columns = ["Contact", "Problem", "Suggestion", "Found"],
            Features =
            [
                "Find duplicates by name, phone and email",
                "Merge two or more contacts, keeping every detail",
                "Undo a merge",
                "Tidy phone number formats",
                "Contacts with no phone or email",
                "Old details to check",
            ],
        },
        new()
        {
            Key = "devices", Title = "Devices & sync", Glyph = Ic.CloudSync, IsComingSoon = false,
            Tagline = "Keep contacts on this PC, or sync them through your own ContactHawk Server.",
            Description = "Your contacts are yours: by default they stay in a file on this PC and nothing leaves it. If you'd like them on every device, connect to a ContactHawk Server you host yourself (Windows, Linux or Docker, like the other Bytehawk servers) and they sync both ways, work offline and catch up later. CardDAV support means phones and other apps can sync with it too, and shared address books let the family keep one list.",
            PrimaryAction = "Connect to a server",
            Kpis = ["Address books", "Devices", "Last sync"],
            Columns = ["Device", "App", "Last seen", "Address book"],
            Features =
            [
                "Store contacts on this PC only (the default)",
                "ContactHawk Server for Windows, Linux and Docker",
                "Two-way sync that works offline",
                "CardDAV for phones and other apps",
                "Shared family address books",
                "See and sign out devices",
            ],
        },
        new()
        {
            Key = "trash", Title = "Trash", Glyph = Ic.Delete, IsComingSoon = false,
            Tagline = "Deleted contacts, kept for 30 days.",
            Description = "Contacts you delete stay in the Trash for 30 days so you can bring them back, with everything they were linked to. Empty it yourself any time.",
            PrimaryAction = "Empty trash",
            Kpis = ["Contacts", "Oldest", "Clears in"],
            Columns = ["Contact", "Group", "Deleted", "Clears"],
            Features =
            [
                "Restore deleted contacts",
                "Automatically cleared after 30 days",
                "Delete forever",
                "Undo right after deleting",
            ],
        },
    ];

    public static readonly ModuleInfo Settings = new()
    {
        Key = "settings", Title = "Settings", Glyph = Ic.Settings, IsComingSoon = false,
        Tagline = "Where contacts are stored, name format, linked apps, appearance and more.",
        Description = "Choose where contacts are kept (this PC, a ContactHawk Server or both), how names are shown and sorted (first or last name first), the default phone number country and format, which Bytehawk apps can use your contacts, birthday reminders, light or dark mode, and keyboard shortcuts.",
        PrimaryAction = "Save",
        Columns = ["Setting", "Value"],
        Features =
        [
            "Store on this PC, on a server, or both",
            "Show and sort by first or last name",
            "Phone number country and format",
            "Linked Bytehawk apps",
            "Birthday and anniversary reminders",
            "Light, dark or match Windows",
            "Back up the address book file",
            "Keyboard shortcuts",
        ],
    };

    public static IEnumerable<ModuleInfo> All => Sidebar.Append(Settings);

    public static ModuleInfo? Find(string key) => All.FirstOrDefault(m => m.Key == key);
}
