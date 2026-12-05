<p align="center"><img src="assets/contacthawk-256.png" width="128" alt="ContactHawk icon"></p>

# ContactHawk

A free contacts app for Windows from **Bytehawk Studio**, part of the Hawk suite. It keeps the people in your life (family, friends, coworkers, neighbors, the dentist and the plumber) in one address book with their phones, emails, addresses, birthdays, anniversaries, related people and notes. Contacts stay **on this PC** by default, can **sync with your own ContactHawk Server**, and can optionally **link with the other Bytehawk apps** (InboxHawk, RingHawk, DayHawk, VaultHawk, LedgerHawk, TaskHawk). It uses Bytehawk's Hawkline look (the same left sidebar as GuardHawk, LedgerHawk, NoteHawk, VaultHawk and the other Hawk apps).

> **Preview (0.1.0): this is the shell.** It opens a made-up sample address book kept in memory only. **Nothing is saved yet**, so don't type real contacts into it. Adding and editing, saving, server sync, importing and the links with other Bytehawk apps are marked **coming soon**.

## What works in the shell

- **Contacts:** everyone in a group (All contacts, Favorites, Family, Friends, Work, Neighbors, School, Services), A–Z by last name, with live search across names, nicknames, companies, phone numbers (in any format), emails, addresses, groups and notes. Up/Down moves through the list.
- **Contact cards:** phones, emails, addresses, websites, nickname, birthday (with age and how long until it), anniversary, related people (click one who's in your contacts to open them), notes, groups and where the contact is stored. Copy any detail.
- **Favorites:** star and unstar people (for this session).
- **Birthdays:** every birthday and anniversary over the next year, month by month, with who's turning what.
- **Home:** favorites, dates coming up, recently added people, groups and what's coming.
- **Bytehawk links preview:** each card lists what InboxHawk, RingHawk, DayHawk, VaultHawk, LedgerHawk and TaskHawk will do with that person once linking is built. Email, Call, Message, Video and Meet buttons are in place for the same reason.
- A "coming soon" page for every planned section, listing what it will do.
- Light and dark mode.

### Shortcuts

| Key | Does |
|---|---|
| Ctrl+F | Search contacts |
| Ctrl+Shift+E | Copy the selected contact's email |
| Ctrl+Shift+P | Copy their phone number |
| Ctrl+B | Birthdays |
| Ctrl+N | New contact (coming soon) |
| Ctrl+, | Settings |

## Sample address book

28 contacts for a made-up person, Jordan Ellis: family, friends, coworkers at an invented company, neighbors, a teacher and a coach, and local services (two of them businesses with no person's name). Every name, address and email is invented; phone numbers use the fictional 555-01xx range and emails use example.com.

## Planned

- Adding, editing and deleting contacts, with photos, custom fields and labels
- Saving to an address book file on this PC (the default; nothing leaves your PC)
- **ContactHawk Server** (self-hosted on Windows, Linux or Docker) for two-way sync that works offline, CardDAV for phones and other apps, and shared family address books
- **Bytehawk links**, off until you turn each one on: InboxHawk (address autocomplete and email history), RingHawk (call, video and message), DayHawk (birthdays and invites), VaultHawk (share logins with family), LedgerHawk (payees) and TaskHawk (assign tasks)
- Your own groups and smart groups
- Import from vCard (.vcf), CSV, Google, Outlook and iCloud; export to vCard and CSV; printable address lists and labels
- Merge duplicates and clean up messy details
- Birthday and anniversary reminders
- The Trash (30 days)

## Run it

- **Installer:** `ContactHawk-<version>-Setup.exe` from Releases (or through the Bytehawk Studio Launcher).
- **From source:** install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), then double-click `run.bat`.
- **Build the exe, zip and installer:** `.\build.ps1` (needs Inno Setup 6: `winget install JRSoftware.InnoSetup`).

## Project layout

| Path | What |
|---|---|
| `src/ContactHawk.Desktop` | WPF (.NET 8) app |
| `src/ContactHawk.Desktop/Models` | Contacts and groups, the sample address book, sidebar sections, icon names |
| `src/ContactHawk.Desktop/Services/AddressBook.cs` | The open address book, birthday and anniversary dates, and copying |
| `src/ContactHawk.Desktop/Views` | Home, Contacts, Birthdays and "coming soon" pages |
| `src/ContactHawk.Desktop/Services` | Also settings, theme, self-test and screenshots (used by CI) |
| `installer/ContactHawk.iss` | Inno Setup installer |
| `tools/` | Icon, icon-font and installer-image generators |

## Releasing

Change `<Version>` in `src/ContactHawk.Desktop/ContactHawk.Desktop.csproj` and push to `main`. GitHub Actions builds the app, runs the self-test and the installer test, takes screenshots, and publishes GitHub Release `v<version>` with the Setup .exe and a portable zip. The Bytehawk Studio Launcher installs and updates ContactHawk from that release.

© 2026 Bytehawk Studio
