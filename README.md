# NNote

**NNote** is a minimalist, open-source sticky note application for Windows. Designed to be lightweight and user-friendly, NNote allows you to create simple sticky notes that stay on top of your other windows, with a dark theme that's easy on the eyes. This project was created in just two hours as a quick fix for the limitations of the default Windows sticky notes ([write-up](https://nixonsresume.online/index.php/2024/11/14/nnote-2-hous-project-to-fix-windows-sticky-note/)).

## Features

- **Always on Top**: Pin notes to stay on top of other windows with a single toggle.
- **Draggable Interface**: Easily move notes around your screen to position them exactly where you want.
- **Dark Themed, Minimalist Design**: A clean, dark interface that reduces eye strain.
- **Resizable and Borderless Design**: Enjoy a modern look with resizable, borderless windows.
- **Open Source**: Fully open-source and customizable to fit your needs.

## Installation

Requires 64-bit Windows 10 or 11. Nothing else: the installer includes everything NNote needs, so you don't have to install .NET.

1. Download `NNote-<version>-setup-x64.exe` from the [latest release](https://github.com/blindxfish/NNote/releases/latest).
2. Run it. NNote installs for your user account by default, so no admin rights are needed. Pick **Install for all users** if you want it in Program Files.
3. Launch NNote from the Start menu and start creating notes!

> The installer isn't code-signed, so Windows SmartScreen may show "Windows protected your PC" the first time. Click **More info → Run anyway**.

To uninstall, go to **Settings → Apps → Installed apps → NNote → Uninstall**.

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```bash
git clone https://github.com/blindxfish/NNote.git
cd NNote
dotnet run
```

### Building the installer

Install [Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 or later, then run:

```powershell
./build-installer.ps1
```

This publishes a self-contained build to `publish/win-x64/` and writes the installer to `dist/`.

### Publishing a release

1. Bump `<Version>` in `NNote.csproj` and add a matching section to `CHANGELOG.md`.
2. Commit, then push a tag for the version:

   ```bash
   git tag v1.2.0
   git push origin v1.2.0
   ```

The [Build workflow](.github/workflows/build.yml) builds the installer and publishes a GitHub release, using the `CHANGELOG.md` section as the release notes. It also builds the installer on every push, so you can grab a test build from the run's artifacts.

## License

MIT. See [LICENSE](LICENSE).
