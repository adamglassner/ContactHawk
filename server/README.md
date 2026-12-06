# ContactHawk Server

Your own contacts server for [ContactHawk](../README.md). It keeps your address book the same on every PC, gives each person in the house an account, lets you share address books (like Family), and speaks **CardDAV** so phones, Macs and other apps can sync with it too. A web panel runs it.

## Install

| Where | How |
|---|---|
| **Windows** (easiest) | In the Bytehawk Studio Launcher, open **Bytehawk Servers** and install ContactHawk Server. Or run `ContactHawkServer-<version>-Setup.exe` from [Releases](https://github.com/adamglassner/ContactHawk/releases). It runs as a Windows service and starts with Windows. Data: `C:\ProgramData\ContactHawk Server`. |
| **Linux / Raspberry Pi** | Download `ContactHawkServer-<version>-linux-x64.tar.gz` (or `linux-arm64`), unpack, `sudo ./install.sh`. Data: `/var/lib/contacthawk-server`. Uninstall with `sudo contacthawk-server-uninstall` (add `--delete-data` to remove the data). |
| **Docker** | `docker run -d --name contacthawk -p 8592:8592 -v contacthawk-data:/data --restart unless-stopped ghcr.io/adamglassner/contacthawk-server` (or `docker compose up -d` with [docker-compose.yml](docker-compose.yml)). |
| **Just try it** | Unzip the Windows or Linux download and run `Start-ContactHawk-Server.cmd` / `start-here.sh`. |

Then open **http://&lt;server&gt;:8592** and create the first account (an admin).

## Use it

- **ContactHawk app:** Devices & sync › enter the server address (like `http://192.168.1.20:8592`), your username and password. Choose whether to upload the contacts already on that PC.
- **People:** in the web panel, add an account for each person. Everyone gets their own address book (“My contacts”).
- **Shared address books:** make one (like Family) and tick who can use it and who can edit. In the app it shows up as an address book you can put contacts in.
- **Phones and other apps (CardDAV):** server `http://<server>:8592/dav/`, your username and password.
  - iPhone / iPad / Mac: Settings › Contacts › Accounts › Add account › Other › Add CardDAV account.
  - Android: install DAVx⁵, add an account “with URL and username”.
  - Thunderbird: Address book › New address book › CardDAV.
  Passwords travel as plain text over http: for phones away from home, use HTTPS (a reverse proxy like Caddy or nginx, or `CH_HTTPS_PORT` + `CH_HTTPS_CERT`).

## Settings

Environment variables (or `appsettings.json` next to the program, section `ContactHawk`):

| Variable | Default | |
|---|---|---|
| `CH_PORT` | 8592 | Web panel, sync and CardDAV |
| `CH_DATA` | `data` next to the program (`/data` in Docker) | Where `contacthawk.db` is kept |
| `CH_HTTPS_PORT`, `CH_HTTPS_CERT`, `CH_HTTPS_CERT_PASSWORD` | | Serve HTTPS too, with a .pfx certificate |
| `CH_ADMIN_USERNAME`, `CH_ADMIN_PASSWORD` | | Create the first admin without the setup page |

## How sync works

Each contact and group is stored as the app's own JSON with a revision number. Apps send what changed since they last synced and get back everything that changed for them. If two devices change the same contact, the newer edit wins and the other device is sent the winning version. Deleted contacts are passed on so they disappear everywhere. The API is described in [Protocol.cs](../src/ContactHawk.Core/Sync/Protocol.cs).

## Backups

Web panel › Server › **Download backup** gives a copy of everything. To restore, stop the server and put the file in the data folder as `contacthawk.db`. SafeHawk can back up the data folder too.

© 2026 Bytehawk Studio
