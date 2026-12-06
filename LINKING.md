# Linking with ContactHawk

ContactHawk can be the one address book for every Bytehawk Studio app. Linking is **off** until the person turns it on for an app on ContactHawk's **Bytehawk links** page. This file is for anyone building a Bytehawk app (or any other app) that wants to use it.

## The shared address book

While at least one app is linked, ContactHawk keeps these files up to date (a couple of seconds after every change) in:

```
%AppData%\BytehawkStudio\Shared\Contacts\
```

| File | What |
|---|---|
| `manifest.json` | `format`, `updated` (UTC), `count`, and `linkedApps`: the launcher ids of the apps the person allowed. **Only read the other files if your app's id is in `linkedApps`.** |
| `contacts.json` | Every contact (not the Trash): `id`, `name`, `first`, `last`, `nickname`, `company`, `jobTitle`, `isBusiness`, `favorite`, `emails[]` and `addresses[]` (`label`, `value`), `phones[]` (`label`, `value`, and `dial`: the number with its country code, like `+16145550130`), `websites[]`, `birthday` and `anniversary` (`yyyy-MM-dd`, or `--MM-dd` when the year isn't known), `groups[]` (names), `related[]` (`label`, `name`), `hasPhoto`, `modified` (UTC). |
| `contacts.vcf` | The same contacts as vCard 3.0, photos included. |
| `birthdays.ics` | An iCalendar feed: every birthday and anniversary as a yearly all-day event (`UID` is `<contact id>-birthday@contacthawk` or `-anniversary@contacthawk`). Calendars can subscribe to it. |

Files are replaced in one step (written to `.tmp`, then moved), so a reader never sees half a file. When the person unlinks every app, the files are deleted.

Launcher ids: `inboxhawk` (InboxHawk), `waylo` (RingHawk), `dayhawk` (DayHawk), `vaulthawk` (VaultHawk), `coinpilot` (LedgerHawk), `taskflare` (TaskHawk), `globehawk` (GlobeHawk).

## Opening a contact in ContactHawk

```
ContactHawk.exe --open <contact id | email address | phone number>
```

If ContactHawk is already running, the request is passed to it and its window comes to the front.

## What ContactHawk asks linked apps to do

ContactHawk finds apps through the Bytehawk Studio Launcher's `installed.json` (or `%LocalAppData%\Programs\<App>\<App>.exe`) and starts them with these arguments. An app that doesn't handle one should at least start normally. When an app isn't linked or installed, ContactHawk uses Windows' own handler instead (shown in brackets).

| App | Arguments | (Fallback) |
|---|---|---|
| InboxHawk | `--compose "mailto:<address>" --to-name "<name>"` | `mailto:` |
| RingHawk | `--call "tel:<digits>" --name "<name>"`, `--message "sms:<digits>" --name …`, `--video "<email or tel:…>" --name …` | `tel:`, `sms:` |
| DayHawk | `--new-event --with "<email>" --name "<name>"`, `--subscribe "<path to birthdays.ics>" --show "<contact id>"` | an `.ics` file |
| GlobeHawk | `--search "<address on one line>" --label "<name>"` | OpenStreetMap in the browser |
| TaskHawk | `--new-task "<title>" --contact "<contact id>"` | — |
| VaultHawk, LedgerHawk | (started normally) | — |
