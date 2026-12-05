# Changelog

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
