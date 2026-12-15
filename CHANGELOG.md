# Changelog

## 1.3.0 — December 2026

- **AssetHawk Server (optional)**: Settings → AssetHawk Server → Connect. Every admin works on one shared asset list; changes reach the other PCs within seconds, and each PC keeps its own copy so AssetHawk still works when the server is off.
- First connection: an empty server gets this PC's list; otherwise choose to add this PC's assets to the server's list or use the server's list (this PC's is backed up first).
- Recovery keys only go to the server sealed with the master password (AssetHawk asks you to set one first). A new master password set on another PC locks the keys here until it's entered.
- When two PCs change the same asset, the first save wins and the other PC gets that version.
- View-only server accounts can look but not change anything.
- The sidebar shows whether the list is synced.

## 1.2.0 — December 2026

- **Master password** for recovery keys (Settings → Recovery key protection): set, change or remove it. With a master password, keys are encrypted with it (PBKDF2-SHA256 + AES-256 + HMAC), so other admins and other PCs can read them with the password. Keys stay locked until it's entered; "Remember on this PC" unlocks automatically for your Windows account. Lock and unlock from the sidebar too.
- Keys saved by this Windows account before the master password existed move over to it automatically.

## 1.1.0 — December 2026

- **Status** for every asset: In use, Deployed, In stock, On hold, In repair, Retired and Lost or stolen, plus your own statuses ("+ New status…" in the editor, or Settings → Statuses, where you can also rename and remove them). Custom statuses are saved with the asset list.
- Status column, status filters and "Sort by status" on the Assets page, "Set status" in each asset's menu, and a "By status" card on Overview.
- **Disk encryption** for laptops and desktops: BitLocker, FileVault or Other, the recovery key and BitLocker's key ID. Keys are saved encrypted for your Windows account (DPAPI), hidden until you click the eye, and can be copied. BitLocker keys are checked (48 digits) and FileVault personal recovery keys tidied.
- CSV: new Status, Encryption and Recovery key ID columns; recovery keys are only exported when you tick "Include recovery keys". Import reads Status and BitLocker/FileVault key columns too.

## 1.0.0 — December 2026

First release.

- Assets with first and last name, email, type, manufacturer, model and serial; laptops also have RAM, CPU, graphics, SSD and asset tag.
- Assets page with search, type and "Unassigned" filters, sorting, and edit, duplicate, copy and delete actions.
- People page (who has what) and Overview page (totals, by type, recently updated).
- CSV import (flexible column names, skips serials already saved) and export, plus a blank template.
- Duplicate serial and asset tag checks, email check.
- Hawkline design with light and dark mode.
