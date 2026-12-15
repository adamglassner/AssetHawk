# AssetHawk Server

An optional server that gives everyone who uses AssetHawk **one shared asset list**. Each PC keeps its own copy and syncs changes every few seconds, so AssetHawk keeps working when the server is off or out of reach.

- **Accounts**: admins (can also use the web panel), people who can edit, and view-only accounts.
- **Recovery keys stay private**: BitLocker and FileVault keys reach the server already encrypted with your AssetHawk master password. The server never gets the password, so neither it nor anyone who copies its data can read the keys. AssetHawk asks you to set a master password before it connects if you have keys saved.
- **Web panel** (http://server:8594): accounts, signed-in PCs, a read-only look at the asset list, activity, logs, pause/resume and backups.

## Install

- **Windows**: run `AssetHawkServer-<version>-Setup.exe` from the [server releases](https://github.com/adamglassner/AssetHawk/releases?q=server-v), or get it from the Bytehawk Studio Launcher (Bytehawk Servers, after unlocking admin apps). It runs as a Windows service; data goes in `C:\ProgramData\AssetHawk Server`.
- **Linux / Raspberry Pi**: unpack `AssetHawkServer-<version>-linux-x64.tar.gz` (or `-linux-arm64`) and run `sudo ./install.sh` (systemd service, data in `/var/lib/assethawk-server`). `sudo assethawk-server-uninstall` removes it (add `--delete-data` to remove the data too).
- **Docker**: `docker run -d --name assethawk -p 8594:8594 -v assethawk-data:/data ghcr.io/adamglassner/assethawk-server` (or `docker compose up -d` with `docker-compose.yml`).

Open the web panel, create the first admin, add accounts for the other people, then in AssetHawk go to **Settings → AssetHawk Server** and connect.

## Settings (environment variables or appsettings.json, need a restart)

`AH_PORT` (default 8594), `AH_DATA` (data folder), `AH_HTTPS_PORT` + `AH_HTTPS_CERT` + `AH_HTTPS_CERT_PASSWORD` (HTTPS), `AH_ADMIN_USERNAME` + `AH_ADMIN_PASSWORD` (create the first admin without the setup page).

Passwords travel as plain text over http, so use HTTPS (or a VPN) if people connect from outside your network.
