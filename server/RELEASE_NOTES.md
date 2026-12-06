ContactHawk Server: your own contacts server for ContactHawk, from Bytehawk Studio.

- **Sync** your address book between every PC running ContactHawk 0.5.0 or later (Devices & sync in the app). Works offline and catches up later; if two PCs change the same contact, the newer edit wins.
- **An account for each person**, each with their own address book, and **shared address books** (like Family) that several people can use, with edit or view-only access.
- **CardDAV** for phones, Macs and other apps: iPhone/Mac (Add CardDAV account), Android (DAVx⁵), Thunderbird.
- **Web panel** to set it up and run it: people, shared address books, devices, activity, logs, pause syncing, download a backup.

Downloads:
- **ContactHawkServer-<version>-Setup.exe**: Windows service installer (starts with Windows). Also installable from **Bytehawk Servers** in the Bytehawk Studio Launcher.
- **ContactHawkServer-<version>-win-x64.zip**: Windows, run it yourself or install as a service with Install-Service.ps1.
- **ContactHawkServer-<version>-linux-x64.tar.gz** / **linux-arm64** (Raspberry Pi 4/5): `sudo ./install.sh` sets it up as a systemd service.
- **Docker**: `docker run -d -p 8592:8592 -v contacthawk-data:/data ghcr.io/adamglassner/contacthawk-server`

Then open `http://<server>:8592` to create the first account.
