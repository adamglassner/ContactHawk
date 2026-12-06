namespace ContactHawk.Models;

/// <summary>
/// The made-up sample address book: 28 people and businesses for an invented owner, Jordan Ellis. Every name,
/// number, address and email is made up (phone numbers use the fictional 555-01xx range, emails use example.com).
/// </summary>
public static class SampleContacts
{
    public const string Owner = "Jordan Ellis";

    private static DateTime Ago(int days, int hour = 10) => DateTime.Today.AddDays(-days).AddHours(hour);
    private static DateTime D(int year, int month, int day) => new(year, month, day);
    private static Labeled Mobile(string n) => new("Mobile", n);
    private static Labeled Home(string v) => new("Home", v);
    private static Labeled Work(string v) => new("Work", v);
    private static Labeled Personal(string v) => new("Personal", v);

    /// <summary>The sample's groups (ids match the contacts' group lists) and one smart group.</summary>
    public static List<ContactGroup> BuildGroups() =>
    [
        new() { Id = "family", Name = "Family", Glyph = Ic.HomePerson, Color = "#E8654F" },
        new() { Id = "friends", Name = "Friends", Glyph = Ic.PersonHeart, Color = "#D2477A" },
        new() { Id = "work", Name = "Work", Glyph = Ic.Briefcase, Color = "#2D7DD2" },
        new() { Id = "neighbors", Name = "Neighbors", Glyph = Ic.Home, Color = "#1F8A70" },
        new() { Id = "school", Name = "School", Glyph = Ic.Community, Color = "#C77A12" },
        new() { Id = "services", Name = "Services", Glyph = Ic.Building, Color = "#5F6B7A" },
        new() { Id = "harborline", Name = "Harborline coworkers", Glyph = Ic.Briefcase, Color = "#7B4FC9", RuleField = "company", RuleValue = "Harborline" },
    ];

    public static List<Contact> Build() =>
    [
        new()
        {
            Id = "sam-ellis", First = "Sam", Last = "Ellis", Favorite = true,
            Phones = [Mobile("(614) 555-0101"), Work("(614) 555-0177")],
            Emails = [Personal("sam.ellis@example.com"), Work("s.ellis@lumenpath.example.com")],
            Addresses = [Home("418 Juniper Lane\nLakeview, OH 43210")],
            Company = "Lumenpath Design", JobTitle = "UX Lead",
            Birthday = D(1989, 3, 14), Anniversary = D(2016, 9, 24),
            Related = [new("Spouse", "Jordan Ellis"), new("Child", "Riley Ellis")],
            Groups = ["family"], Notes = "Prefers texts over calls during the workday.",
            Created = Ago(900), Modified = Ago(30),
        },
        new()
        {
            Id = "riley-ellis", First = "Riley", Last = "Ellis", Favorite = true,
            Phones = [Mobile("(614) 555-0102")],
            Emails = [Personal("riley.e@example.com")],
            Addresses = [Home("418 Juniper Lane\nLakeview, OH 43210")],
            Birthday = D(2014, 7, 2), Related = [new("Parent", "Jordan Ellis"), new("Parent", "Sam Ellis")],
            Groups = ["family"], Notes = "Soccer practice Tuesdays and Thursdays.",
            Created = Ago(880), Modified = Ago(60),
        },
        new()
        {
            Id = "linda-ellis", First = "Linda", Last = "Ellis", Nickname = "Mom", Favorite = true,
            Phones = [Mobile("(330) 555-0110"), Home("(330) 555-0111")],
            Emails = [Personal("linda.ellis@example.com")],
            Addresses = [Home("72 Orchard Hill Road\nMillbrook, OH 44601")],
            Birthday = D(1958, 11, 9), Anniversary = D(1984, 6, 16),
            Related = [new("Spouse", "Robert Ellis"), new("Child", "Jordan Ellis")],
            Groups = ["family"], Notes = "Sunday dinner most weeks. Allergic to shellfish.",
            Created = Ago(1200), Modified = Ago(12),
        },
        new()
        {
            Id = "robert-ellis", First = "Robert", Last = "Ellis", Nickname = "Dad",
            Phones = [Mobile("(330) 555-0112"), Home("(330) 555-0111")],
            Emails = [Personal("bob.ellis@example.com")],
            Addresses = [Home("72 Orchard Hill Road\nMillbrook, OH 44601")],
            Birthday = D(1956, 2, 27), Anniversary = D(1984, 6, 16),
            Related = [new("Spouse", "Linda Ellis")],
            Groups = ["family"], Notes = "Ask him about the woodshop. Computer help: printer driver, again.",
            Created = Ago(1200), Modified = Ago(45),
        },
        new()
        {
            Id = "tessa-moreno", First = "Tessa", Last = "Moreno",
            Phones = [Mobile("(216) 555-0120")],
            Emails = [Personal("tessa.moreno@example.com")],
            Addresses = [Home("15 Harbor View Court, Apt 3B\nPortside, OH 44113")],
            Birthday = D(1987, 8, 30), Related = [new("Sibling", "Jordan Ellis")],
            Groups = ["family"],
            Created = Ago(1100), Modified = Ago(200),
        },
        new()
        {
            Id = "maya-chen", First = "Maya", Last = "Chen", Favorite = true,
            Phones = [Mobile("(614) 555-0130")],
            Emails = [Personal("maya.chen@example.com")],
            Addresses = [Home("9 Willow Bend\nLakeview, OH 43212")],
            Company = "Northfield General", JobTitle = "Pediatric Nurse",
            Birthday = D(1990, 1, 19), Groups = ["friends"],
            Notes = "Board game night every other Friday. Vegetarian.", Websites = ["https://mayachen.example.com"],
            Created = Ago(700), Modified = Ago(5),
        },
        new()
        {
            Id = "dev-patel", First = "Dev", Last = "Patel",
            Phones = [Mobile("(614) 555-0131")],
            Emails = [Personal("dev.patel@example.com")],
            Company = "Brightwater Brewing", JobTitle = "Head Brewer",
            Birthday = D(4, 5, 5), Groups = ["friends"],
            Notes = "Fantasy football league commissioner.",
            Created = Ago(640), Modified = Ago(90),
        },
        new()
        {
            Id = "aisha-okafor", First = "Aisha", Last = "Okafor", Favorite = true,
            Phones = [Mobile("(614) 555-0132")],
            Emails = [Personal("aisha.okafor@example.com")],
            Addresses = [Home("2210 Cobalt Street\nRiverside, OH 43215")],
            Birthday = D(1991, 10, 3), Anniversary = D(2021, 5, 22), Related = [new("Spouse", "Marcus Okafor")],
            Groups = ["friends"], Notes = "Met in college. Runs the trail 10K every spring.",
            Created = Ago(500), Modified = Ago(20),
        },
        new()
        {
            Id = "marcus-okafor", First = "Marcus", Last = "Okafor",
            Phones = [Mobile("(614) 555-0133")],
            Emails = [Personal("marcus.okafor@example.com")],
            Addresses = [Home("2210 Cobalt Street\nRiverside, OH 43215")],
            Company = "Riverside Fire Dept.", JobTitle = "Firefighter / EMT",
            Birthday = D(1989, 12, 11), Anniversary = D(2021, 5, 22), Related = [new("Spouse", "Aisha Okafor")],
            Groups = ["friends"],
            Created = Ago(500), Modified = Ago(150),
        },
        new()
        {
            Id = "chris-lindqvist", First = "Chris", Last = "Lindqvist",
            Phones = [Mobile("(614) 555-0134")],
            Emails = [Personal("chrisl@example.com")],
            Birthday = D(1988, 4, 21), Groups = ["friends"],
            Notes = "Borrowed the camping tent in October.",
            Created = Ago(9), Modified = Ago(9),
        },
        new()
        {
            Id = "nina-alvarez", First = "Nina", Last = "Alvarez", Favorite = true,
            Phones = [Work("(614) 555-0140"), Mobile("(614) 555-0141")],
            Emails = [Work("nina.alvarez@harborline.example.com")],
            Addresses = [Work("500 Commerce Parkway, Suite 1200\nLakeview, OH 43215")],
            Company = "Harborline Systems", JobTitle = "IT Manager",
            Birthday = D(4, 6, 8), Groups = ["work"], Notes = "My manager. Weekly 1:1 on Wednesdays.",
            Created = Ago(780), Modified = Ago(14),
        },
        new()
        {
            Id = "omar-haddad", First = "Omar", Last = "Haddad",
            Phones = [Work("(614) 555-0142")],
            Emails = [Work("omar.haddad@harborline.example.com")],
            Company = "Harborline Systems", JobTitle = "Network Engineer",
            Groups = ["work"], Notes = "Switch and firewall changes go through him.",
            Created = Ago(760), Modified = Ago(300),
        },
        new()
        {
            Id = "grace-kim", First = "Grace", Last = "Kim",
            Phones = [Work("(614) 555-0143"), Mobile("(614) 555-0144")],
            Emails = [Work("grace.kim@harborline.example.com")],
            Company = "Harborline Systems", JobTitle = "HR Coordinator",
            Groups = ["work"], Notes = "Send new-hire start dates here for laptop shipping.",
            Created = Ago(740), Modified = Ago(40),
        },
        new()
        {
            Id = "ben-foster", First = "Ben", Last = "Foster",
            Phones = [Work("(614) 555-0145")],
            Emails = [Work("ben.foster@harborline.example.com")],
            Company = "Harborline Systems", JobTitle = "Service Desk Analyst",
            Birthday = D(1997, 9, 17), Groups = ["work"],
            Created = Ago(3), Modified = Ago(3),
        },
        new()
        {
            Id = "priya-raman", First = "Priya", Last = "Raman",
            Phones = [Work("(312) 555-0146")],
            Emails = [Work("priya@cloudyard.example.com")],
            Company = "Cloudyard", JobTitle = "Account Manager",
            Groups = ["work"], Notes = "Vendor contact for laptop leasing. Renewal every March.",
            Websites = ["https://cloudyard.example.com"],
            Created = Ago(400), Modified = Ago(100),
        },
        new()
        {
            Id = "walt-jansen", First = "Walt", Last = "Jansen",
            Phones = [Home("(614) 555-0150")],
            Addresses = [Home("420 Juniper Lane\nLakeview, OH 43210")],
            Birthday = D(1949, 4, 4), Groups = ["neighbors"],
            Notes = "Next door. Has a spare key. Lends the snowblower.",
            Created = Ago(860), Modified = Ago(180),
        },
        new()
        {
            Id = "hana-sato", First = "Hana", Last = "Sato",
            Phones = [Mobile("(614) 555-0151")],
            Emails = [Personal("hana.sato@example.com")],
            Addresses = [Home("416 Juniper Lane\nLakeview, OH 43210")],
            Groups = ["neighbors"], Notes = "Waters the plants when we travel.",
            Created = Ago(600), Modified = Ago(220),
        },
        new()
        {
            Id = "lucas-brennan", First = "Lucas", Last = "Brennan",
            Phones = [Mobile("(614) 555-0152")],
            Emails = [Personal("lucas.brennan@example.com")],
            Addresses = [Home("431 Juniper Lane\nLakeview, OH 43210")],
            Birthday = D(1983, 7, 28), Groups = ["neighbors", "friends"],
            Created = Ago(25), Modified = Ago(25),
        },
        new()
        {
            Id = "ms-whitfield", First = "Erin", Last = "Whitfield",
            Phones = [Work("(614) 555-0160")],
            Emails = [Work("ewhitfield@lakeviewelementary.example.com")],
            Company = "Lakeview Elementary", JobTitle = "4th Grade Teacher",
            Groups = ["school"], Notes = "Riley's teacher. Conferences in October and March.",
            Created = Ago(95), Modified = Ago(95),
        },
        new()
        {
            Id = "coach-dunn", First = "Tyler", Last = "Dunn",
            Phones = [Mobile("(614) 555-0161")],
            Emails = [Personal("coachdunn@example.com")],
            Company = "Lakeview Youth Soccer", JobTitle = "Coach",
            Groups = ["school"], Notes = "Text if Riley will miss practice.",
            Created = Ago(80), Modified = Ago(80),
        },
        new()
        {
            Id = "jen-castillo", First = "Jen", Last = "Castillo",
            Phones = [Mobile("(614) 555-0162")],
            Emails = [Personal("jen.castillo@example.com")],
            Groups = ["school", "friends"], Notes = "Carpool on Thursdays (her son is Mateo).",
            Related = [new("Child", "Mateo Castillo")],
            Created = Ago(70), Modified = Ago(6),
        },
        new()
        {
            Id = "dr-adeyemi", First = "Kemi", Last = "Adeyemi",
            Phones = [Work("(614) 555-0170")],
            Addresses = [Work("88 Wellness Way, Suite 4\nLakeview, OH 43214")],
            Company = "Lakeview Family Medicine", JobTitle = "Family Physician",
            Groups = ["services"], Notes = "Office closes at noon on Fridays.",
            Websites = ["https://lakeviewfamilymed.example.com"],
            Created = Ago(1000), Modified = Ago(250),
        },
        new()
        {
            Id = "dr-novak", First = "Ivan", Last = "Novak",
            Phones = [Work("(614) 555-0171")],
            Company = "Brightsmile Dental", JobTitle = "Dentist",
            Groups = ["services"], Notes = "Cleanings every six months.",
            Created = Ago(990), Modified = Ago(160),
        },
        new()
        {
            Id = "ace-plumbing", Business = true, Company = "Ace & Sons Plumbing",
            Phones = [Work("(614) 555-0180")],
            Emails = [Work("service@aceandsons.example.com")],
            Websites = ["https://aceandsons.example.com"],
            Groups = ["services"], Notes = "Fixed the water heater in 2025. 24-hour emergency line.",
            Created = Ago(420), Modified = Ago(420),
        },
        new()
        {
            Id = "greenleaf-vet", Business = true, Company = "Greenleaf Animal Clinic",
            Phones = [Work("(614) 555-0181")],
            Emails = [Work("frontdesk@greenleafvet.example.com")],
            Addresses = [Work("1400 Meadow Road\nLakeview, OH 43211")],
            Groups = ["services"], Notes = "Biscuit's vet. Shots due every spring.",
            Created = Ago(560), Modified = Ago(35),
        },
        new()
        {
            Id = "rosa-mechanic", First = "Rosa", Last = "Delgado",
            Phones = [Work("(614) 555-0182")],
            Company = "Delgado Auto Care", JobTitle = "Owner",
            Groups = ["services"], Notes = "Oil change every 5,000 miles. Ask for Rosa.",
            Created = Ago(300), Modified = Ago(110),
        },
        new()
        {
            Id = "pizza", Business = true, Company = "Luigi's Corner Pizza",
            Phones = [Work("(614) 555-0190")],
            Websites = ["https://luigiscorner.example.com"],
            Groups = ["services"], Notes = "Friday pizza. Large half pepperoni, half veggie.",
            Created = Ago(2), Modified = Ago(2),
        },
        new()
        {
            Id = "zoe-whitman", First = "Zoe", Last = "Whitman",
            Phones = [Mobile("(614) 555-0135")],
            Emails = [Personal("zoe.whitman@example.com")],
            Birthday = D(1993, 12, 24), Groups = ["friends"],
            Created = Ago(14), Modified = Ago(14),
        },
    ];
}
