# Changelog

## 0.6.0 (2026-12-05)

- **My card:** make a contact card for yourself (or pick yourself from your contacts) on the new My card page. Edit it, show it as a QR code for someone's phone, save it as a .vcf, or copy your details as text. Your card has a "Me" badge, Home greets you by its first name, and linked Bytehawk apps know which card is you.
- **Businesses:** mark any contact as a business (in the editor, or More › Mark as a business). Businesses show by their company name, with the person you deal with there underneath, get a building avatar, and have their own built-in Businesses group. vCard exports keep it.
- Home no longer greets you with the sample owner's name.

## 0.5.0 (2026-12-05)

ContactHawk Server: sync between PCs, shared family address books and CardDAV for phones. Needs ContactHawk Server 1.0.0 (install it from Bytehawk Servers in the launcher, or see [server/](server/)).

- **Devices & sync:** sign in to your own ContactHawk Server and your address book syncs with every PC signed in to it: a few seconds after each change, every five minutes and at start. Works offline and catches up later; if two PCs change the same contact, the newer edit wins. Choose whether the contacts already on this PC sync too. See and sign out your other devices, change your server password, or disconnect (everything stays on this PC).
- **Address books:** each contact is in your own server address book, a shared one (like Family, made by the server's admin, with edit or view-only access), or kept on this PC only. Pick it in the contact editor.
- **Groups sync** with your own address book; groups with the same name on two PCs are joined up the first time.
- **Phones:** the server speaks CardDAV, so iPhone, Android (DAVx⁵), Mac and Thunderbird can sync with the same address books. The CardDAV address is on the Devices & sync page.
- **ContactHawk Server 1.0.0** (new, in server/): accounts for each person, shared address books, CardDAV, and a web panel for people, address books, devices, activity, logs, pausing and backups. Windows service installer, Linux and Raspberry Pi (systemd) and Docker.

## 0.4.0 (2026-12-05)

Bytehawk links: one address book for all your Bytehawk apps.

- **Bytehawk links page:** turn on, app by app, whether InboxHawk, RingHawk, DayHawk, VaultHawk, LedgerHawk, TaskHawk and GlobeHawk may use your contacts. ContactHawk finds the ones the Bytehawk Studio Launcher installed. Nothing is shared until you link an app.
- **Shared address book:** while an app is linked, ContactHawk keeps contacts.json, contacts.vcf and a birthdays.ics calendar feed in `%AppData%\BytehawkStudio\Shared\Contacts` for linked apps to read, updated a moment after every change and deleted when you unlink every app. See LINKING.md.
- **Email, Call, Message, Video and Meet now work:** they open the linked Bytehawk app (InboxHawk, RingHawk, DayHawk), or Windows' own apps when it isn't linked or installed (mailto:, tel:, sms:, a meeting invite for your calendar). The buttons next to each phone, email, address, website and date work too: maps open in GlobeHawk or in the browser, birthdays and anniversaries go on your calendar.
- **Birthdays:** add every birthday and anniversary to your calendar at once.
- **Other apps can open a contact:** `ContactHawk.exe --open <id, email or phone>`.
- Each contact's "In your Bytehawk apps" card shows which apps are linked and opens them.

## 0.3.0 (2026-12-05)

Import & export, merge & clean up, sharing and reminders.

- **Import** vCard (.vcf, versions 2.1, 3.0 and 4.0, from iPhone/iCloud, Google, Android and Outlook, photos included) and CSV (Google Contacts old and new, Outlook, and most other apps). A preview shows what's in the file and who you already have: merge them (adding any new details), skip them, or add them anyway. Put everyone in a group, and keep the file's own groups/labels. Drop contact files on the window to import them too.
- **Export** everyone, favorites or a group to vCard, CSV for Google or CSV for Outlook.
- **Print** an address list or 30-per-sheet mailing labels (opens in your browser; print or save as PDF).
- **Merge & clean up:** finds people who are in your address book twice (same name, or the same email or phone with a matching name), merges them in one click or all at once (the extra copies go to the Trash), tidies phone numbers into one style for your country, and lists people with no way to reach them and contacts nobody has updated in 3 years. Merge any two contacts by hand from the More menu.
- **Share a contact:** save their card as a .vcf, or show a QR code a phone's camera can scan.
- **Birthday reminders:** birthdays and anniversaries coming up are shown once a day when ContactHawk starts (turn off or change how far ahead in Settings).

## 0.2.0 (2026-12-05)

Your own address book.

- **Saved on this PC:** contacts and groups are saved as you go to `%AppData%\ContactHawk\addressbook.json` (written safely, with the previous version kept as `.bak`). Move it, back it up and restore a backup in Settings. A new address book starts empty with Family, Friends and Work groups; the sample contacts are one click away if you want to try things out.
- **Add, edit and delete contacts:** a full editor with a photo, names, company and job, as many phone numbers, emails, addresses and websites as you like (each with a label), birthday and anniversary (the year is optional), related people, groups, notes and favorite. Ctrl+N, Ctrl+E and Delete work on the Contacts page.
- **Trash:** deleted contacts stay for 30 days; restore them, delete them forever or empty the Trash.
- **Groups:** make, edit, color and delete your own groups, and **smart groups** that fill themselves from a rule (company, job title, town, email, notes, birthday month, birthdays this month, or no way to reach them). Right-click a group in the sidebar for shortcuts.
- **Sorting:** by last name, first name or company, and names shown as "Maya Chen" or "Chen, Maya".
- **Settings:** names, where contacts are kept, backups, birthday reminder options, your phone country, theme, shortcuts.
- Duplicate a contact; pick their groups from the More menu.

## 0.1.0 (2026-12-05)

First preview: the ContactHawk shell in Bytehawk's Hawkline style.

- Hawkline sidebar: New contact, search, Home, Contacts, Birthdays, Groups, Bytehawk links, Import & export, Merge & clean up, Devices & sync, Trash, groups with counts, where contacts are stored, light/dark mode and Settings.
- Contacts: groups A–Z with live search (names, nicknames, companies, phone numbers in any format, emails, addresses, groups, notes) and the selected person's card: phones, emails, addresses, websites, birthday with age, anniversary, related people you can jump to, notes and groups. Copy any detail; star favorites.
- Email, Call, Message, Video and Meet buttons, and an "In your Bytehawk apps" card showing what InboxHawk, RingHawk, DayHawk, VaultHawk, LedgerHawk and TaskHawk will do with each person (coming soon).
- Birthdays: every birthday and anniversary over the next year, month by month.
- Home: favorites, dates coming up, recently added, groups and the roadmap.
- A made-up sample address book with 28 contacts. Adding, editing, saving, server sync, importing and app links are coming soon.
