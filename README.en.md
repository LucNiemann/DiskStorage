# DiskStorage

[🇧🇷 Português](README.md) · 🇺🇸 English

Windows program that shows what is filling up your disk and helps you free space: largest folders and files, installed programs by size and a quick cleanup of the safe parts of the system.

**[⬇ Download the latest version](../../releases/latest/download/DiskStorage.exe)**

> The program is in English and Portuguese: it opens in your Windows language, and you can switch in the top corner of the window.

## What it does

- **Folders** — scans the disk and lists folders from largest to smallest. Double-click to go into a folder until you find what is taking up space. Folders with 10% or more are shown in red.
- **Largest files** — the 200 largest files on the disk, with options to show them in Explorer or delete them.
- **Programs** — installed programs sorted by size, with a button to open the uninstaller.
- **Quick cleanup** — measures and cleans:
  - user and Windows temporary files
  - Windows Update and Delivery Optimization cache
  - error reports and memory dumps
  - Recycle Bin
  - optional: browser caches, hibernation file, leftover update files (Windows.old) and Windows component cleanup (WinSxS)

Safeguards: it won't delete the drive root or essential system folders (Windows, Program Files, ProgramData, Users) and always asks for confirmation showing the size before deleting anything. Deleted items **do not go to the Recycle Bin**.

It needs to run as administrator (the program asks for it by itself).

## How the .exe is built

Every time the code in `src/` changes, GitHub Actions compiles `DiskStorage.exe` on a Windows machine and publishes a new version under **Releases**. The download link above always points to the latest one.

To compile on your own PC: go to `src/` and double-click `COMPILAR.bat`.

## Structure

```
src/                    program source code
  DiskStorage.cs
  app.manifest          requests administrator permission
  icone.ico             program icon
  versao.txt            published version
  COMPILAR.bat          compiles locally
docs/index.html         GitHub Pages site (Portuguese / English)
.github/workflows/      automatic build
```
