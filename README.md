# NNote

**NNote** is a minimalist, open-source sticky note application for Windows. Designed to be lightweight and user-friendly, NNote allows you to create simple sticky notes that stay on top of your other windows, with a dark theme that's easy on the eyes. This project started as a two-hour quick fix for the limitations of the default Windows sticky notes.

## Features

- **Auto-save**: Everything you type is saved automatically, within a second or two. There's no save button.
- **Remembers your notes between startups**: Open notes come back exactly as you left them: position, size, pinned state, collapsed state and active tab.
- **Named notes**: Give each note a name (double-click its title or press `F2`). Unnamed notes show their first line.
- **Colours**: Each note has an accent colour (dot, tab underline, caret, pin), picked from the `…` menu or by right-clicking the tab.
- **Tabs (drag to merge)**: Drag a note by its title bar onto another note's title bar to combine them into one tabbed note. Drag a tab out of the strip to give it its own window again, or drag it sideways to reorder.
- **Collapse**: Double-click the title bar to roll a note up to just its header; double-click again to expand.
- **Always on Top**: Pin notes to stay on top of other windows with a single toggle.
- **Safe delete**: The ✕ button deletes the note. If it has content, NNote asks first, and `Ctrl+Shift+T` brings back recently deleted notes.
- **Start with Windows** (optional): Turn it on from the `…` menu so your notes come back after a restart.
- **Dark, borderless design**: Rounded corners on Windows 11, resizable from any edge.
- **Open Source**: Fully open-source and customizable to fit your needs.

## Using NNote

| Action | How |
| --- | --- |
| New note | `+` button or `Ctrl+N` |
| New tab in this note | `Ctrl+T` or `…` → New tab |
| Rename | Double-click the tab, or `F2` |
| Merge notes into tabs | Drag a note's title bar onto another note's title bar |
| Split a tab out | Drag the tab down or out of the tab strip (or right-click → Move to new window) |
| Switch tabs | Click, or `Ctrl+Tab` / `Ctrl+Shift+Tab` |
| Collapse / expand | Double-click the title bar |
| Delete note | `✕` on the tab or window, or `Ctrl+W` (`Esc` dismisses the confirmation) |
| Reopen deleted note | `Ctrl+Shift+T` |
| Close NNote but keep notes | `…` → Quit NNote |

Launching NNote while it is already running brings your notes to the front and opens a fresh note.

### Where notes are stored

Notes are kept in `%APPDATA%\NNote\notes.json` (with the previous version in `notes.json.bak`). `…` → *Open notes folder* takes you there.
To keep notes somewhere else (e.g. a portable copy on a USB stick), start NNote with `--data "<folder>"`.

## Getting Started

### Prerequisites

- **Windows OS**: NNote is built for Windows using WPF (Windows Presentation Foundation).
- **.NET Desktop Runtime 6 or newer** (x64). The installer tells you if it is missing.

### Installation

1. Download the latest release from the [Releases](https://nixonsresume.online/index.php/2024/11/14/nnote-2-hous-project-to-fix-windows-sticky-note/) page.
2. Run the installer and follow the installation instructions. No administrator rights are needed.
3. Once installed, launch NNote and start creating notes!

**Upgrading from NNote 1.x:** just run the new installer. NNote 1.x never saved notes, so Setup copies the notes that are open in it into NNote 2 (text, position, size and pin) before closing it.

Alternatively, you can clone this repository and build the project yourself:

```bash
git clone https://github.com/blindxfish/NNote.git
cd NNote
dotnet build -c Release
```

### Building the installer

Requires [Inno Setup 6](https://jrsoftware.org/isdl.php) (`winget install JRSoftware.InnoSetup`).

```powershell
powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1
```

This publishes the app into `installer\publish` and writes `installer\Output\NNote-<version>-setup.exe`. The version comes from `NNote.csproj`.
