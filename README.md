# AssetHawk

A lightweight asset manager for Windows 10/11 from **Bytehawk Studio**, in the Hawkline design shared by the other Hawk apps. Keep track of who has which laptop, desktop, phone or other device.

![AssetHawk](assets/assethawk-256.png)

## What it does

- **Assets**: every device in one list, with search (name, email, model, serial, tag, specs), filters by type, "Unassigned", and sorting by name, type, person or last change. Click a row to edit it; the ⋯ menu duplicates an asset, copies its serial or email, or deletes it.
- **Fields for every asset**: first and last name, email, type of asset, manufacturer, model and serial.
- **Laptop details**: when the type is **Laptop**, the editor also asks for RAM, CPU, graphics, SSD and asset tag. Other types don't keep these fields.
- **Status**: In use, Deployed, In stock, On hold, In repair, Retired, Lost or stolen, or your own statuses (add, rename and remove them in Settings).
- **Disk encryption** (laptops and desktops): BitLocker or FileVault, with the recovery key and key ID. Keys are saved encrypted for your Windows account (DPAPI), so a copy of `assets.json` doesn't reveal them; only the same Windows account on the same PC can read them. Exporting keys to CSV is opt-in.
- **Checks**: no duplicate serial numbers or asset tags, and email addresses and BitLocker recovery keys are checked.
- **People**: one card per person (grouped by email) showing everything they have, plus a card for spare and unassigned equipment. The + on a card adds another asset for that person.
- **AssetHawk Server (optional)**: share one asset list between admins and PCs (Settings → AssetHawk Server). See [server/README.md](server/README.md).
- **Overview**: totals, a breakdown by type, and recently changed assets.
- **Import & export**: CSV in and out (Excel, Google Sheets, GridHawk). Import matches columns by name, so most exports work as they are ("Serial number", "S/N", "Service tag", "Memory", "Processor", a single "Name" column…), and skips serial numbers that are already in AssetHawk. Drag a CSV onto the window to import it.
- Light and dark mode (or match Windows), keyboard shortcuts (Ctrl+N new, Ctrl+F search, Ctrl+E export, Ctrl+I import).

Everything is saved on your PC as you go, in `%AppData%\AssetHawk\assets.json` (the previous version is kept as `assets.json.bak`). You can move the file somewhere else, such as a network share, in Settings.

## Download

Get the latest release from [Releases](https://github.com/adamglassner/AssetHawk/releases/latest):

- `AssetHawk-<version>-Setup.exe`: installer (per user, no administrator needed)
- `AssetHawk-<version>-win-x64.zip`: portable, unzip and run `AssetHawk.exe`

AssetHawk is also in the **Bytehawk Studio Launcher** as an admin app: it's hidden there until you unlock admin apps with the admin password (Settings → Admin apps, or Ctrl+Shift+A).

## Build

Needs the .NET 8 SDK and Inno Setup 6 on Windows:

```powershell
.\build.ps1                 # dist\AssetHawk.exe, the portable zip and the installer
.\build.ps1 -SkipInstaller  # exe + zip only
```

Releasing: change `<Version>` in `src/AssetHawk/AssetHawk.csproj` and push to `main`. CI builds, runs the self-test (`AssetHawk.exe --self-test <file>`), tests the installer, takes screenshots and publishes GitHub Release `v<version>`.

## License

MIT © 2026 Bytehawk Studio. Icons: Microsoft Fluent UI System Icons (MIT).
