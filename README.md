<p align="center"><img src="assets/contacthawk-256.png" width="128" alt="ContactHawk icon"></p>

# ContactHawk

A free contacts app for Windows from **Bytehawk Studio**, part of the Hawk suite. Your address book stays **on your PC** by default, can **sync through your own ContactHawk Server** (with shared family address books and CardDAV for phones), and can **link with the other Bytehawk apps**. It uses Bytehawk's Hawkline look (the same left sidebar as GuardHawk, LedgerHawk, NoteHawk, VaultHawk and the other Hawk apps).

## What it does

- **Contacts:** photo, names, company and job, as many labeled phone numbers, emails, addresses and websites as you like, birthday and anniversary (the year is optional), related people, groups, notes and favorites. Mark a contact as a **business** to show it by its company name. Search finds names, numbers in any format, emails, addresses, companies, groups and notes.
- **My card:** your own card. Share it as a QR code or a .vcf file; Home greets you by name.
- **Groups and smart groups:** your own groups (icon and color), plus groups that fill themselves from a rule (company, job title, town, email, notes, birthday month…). Built-in Favorites and Businesses.
- **Birthdays:** every birthday and anniversary over the next year, reminders when ContactHawk starts, and a calendar file with all of them.
- **Import & export:** vCard (.vcf, versions 2.1–4.0, from iPhone/iCloud, Google, Android, Outlook) and CSV (Google, Outlook), with a preview that matches people you already have. Export everyone or a group; print an address list or mailing labels.
- **Merge & clean up:** finds people who are in there twice and merges them, tidies phone numbers, lists contacts with no way to reach them or not updated in years.
- **Trash:** deleted contacts are kept for 30 days.
- **Bytehawk links:** turn on, app by app, whether InboxHawk, RingHawk, DayHawk, VaultHawk, LedgerHawk, TaskHawk and GlobeHawk can use your contacts. Email, call, message, video, meet, map and calendar buttons use the linked apps, or Windows' own apps. See [LINKING.md](LINKING.md).
- **Devices & sync:** connect to your own [ContactHawk Server](server/README.md) to keep the address book the same on every PC, use shared address books (like Family), and sync phones over CardDAV. Works offline; the newer edit wins.
- Light and dark mode; settings for name order, sorting, where the file is kept, backups and reminders.

Your address book is saved in `%AppData%\ContactHawk\addressbook.json` (the previous version is kept as `.bak`). Move it, back it up or restore a backup in Settings.

### Shortcuts

| Key | Does |
|---|---|
| Ctrl+N | New contact |
| Ctrl+E | Edit the selected contact |
| Delete | Move the selected contact to the Trash |
| Ctrl+F | Search |
| Ctrl+Shift+E / Ctrl+Shift+P | Copy their email / phone number |
| Ctrl+B | Birthdays |
| Ctrl+I | Import |
| Ctrl+, | Settings |

## Sample contacts

A new address book starts empty. **Settings › Add the sample contacts** (or "Try the sample contacts" on an empty Contacts page) adds 28 made-up people and businesses to try things out. Every name, address and email in them is invented; phone numbers use the fictional 555-01xx range.

## Run it

- **Installer:** `ContactHawk-<version>-Setup.exe` from Releases, or through the Bytehawk Studio Launcher (which also installs ContactHawk Server from Bytehawk Servers).
- **From source:** install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), then double-click `run.bat`.
- **Build the exe, zip and installer:** `.\build.ps1` (needs Inno Setup 6: `winget install JRSoftware.InnoSetup`).

## Project layout

| Path | What |
|---|---|
| `src/ContactHawk.Desktop` | The WPF (.NET 8) app: views, address book file, import/export, links, sync, self-test and screenshots |
| `src/ContactHawk.Core` | Shared with the server: contacts and groups, vCard, phone numbers, dates and the sync protocol |
| `server/` | ContactHawk Server (ASP.NET Core + SQLite): sync API, CardDAV, web panel, Docker, Windows and Linux installers |
| `installer/ContactHawk.iss` | Inno Setup installer for the app |
| `tools/` | Icon, icon-font and installer-image generators |

## Releasing

- **App:** change `<Version>` in `src/ContactHawk.Desktop/ContactHawk.Desktop.csproj` and push to `main`. CI builds it, runs the self-test (including syncing with a real test server), the installer test and screenshots, and publishes GitHub Release `v<version>`.
- **Server:** change `<Version>` in `server/ContactHawk.Server/ContactHawk.Server.csproj` and push. CI runs the server self-test, builds Windows/Linux/Raspberry Pi downloads and the Docker image, tests the installers, and publishes `server-v<version>` and `ghcr.io/adamglassner/contacthawk-server`.

© 2026 Bytehawk Studio
