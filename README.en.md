# <img src="docs/images/logo.png" width="38" height="38" alt="" align="middle"> NiftyOpti

[Français](README.md) · [User guide in French](docs/GUIDE.md) · [Contributing](CONTRIBUTING.md) · [NDB website](https://niftydev.biz/)

**Choose which apps open when you sign in to Windows.** NiftyOpti explains what recognized programs do, asks you to confirm each change and saves your settings so you can restore them later.

**Version 1.0.0 in development** · Windows x64 · French interface · Portable executable

![NiftyOpti home screen showing five enabled startup apps and one recommendation](docs/images/niftyopti.png)

*The screenshot uses sample data. Your list and recommendations will depend on your PC.*

## Build and run

The [official source code](https://github.com/NiftyDevelopmentBusinessInc/NiftyOpti) is available on GitHub. The first signed public release is in preparation. Visit the publisher at [niftydev.biz](https://niftydev.biz/).

Use Windows 11 x64 or Windows 10 x64 version 2004 or later, .NET Framework 4.8 and PowerShell 7. Run these commands from the repository root.

```powershell
pwsh -NoProfile -File .\build.ps1 -Isolated
.\NiftyOpti.exe
```

The first command builds and tests an unsigned local copy using sample startup entries. The app runs without an installer, an online account or administrator privileges.

## Using the French interface

| Goal | Action |
| --- | --- |
| Understand an entry | Select its name to see a recommendation, file details and available signature information. |
| Reduce startup activity | **Optimiser mon PC** proposes a limited set of recognized game launchers. Review the list before confirming. |
| Choose apps yourself | **Choisir une par une** lets you disable selected entries. **Voir tout** also shows disabled entries. |
| Review uncertain entries | **Mode avancé → À examiner** lists uncertain identities, missing files and available alerts. |
| Undo a change | **Historique → Annuler** restores one setting. **Revenir à l’état initial** previews all eligible changes before restoring them. |

NiftyOpti changes supported startup permissions for the current account. Apps stay installed. Microsoft Store startup preferences are managed in Windows. Services, drivers and scheduled tasks are outside the scope of this tool.

## Privacy and limitations

- The [89-entry catalog](src/Knowledge.xml) and [analysis rules](src/Finding.cs) run locally. Unknown programs are excluded from automatic suggestions.
- The initial backup and history stay on your PC. Restoration skips entries that no longer match NiftyOpti’s last change.
- NiftyOpti can show existing Microsoft Defender alerts. It does not run an antivirus scan.
- Optional VirusTotal lookups share a file’s SHA-256 hash after confirmation. Checking niftydev.biz for updates is optional and requires a verified signature.

## Credits

Concept and development by **[Nifty Development Business Incorporation (NDB)](https://niftydev.biz/)**. AI assisted with design, programming, catalog entries, tests and documentation. No AI service receives your startup inventory.

[Changelog](CHANGELOG.md) · [Security reports](SECURITY.md) · [Build and contribution guide](CONTRIBUTING.md)

## License

© 2026 Nifty Development Business Incorporation. NiftyOpti is distributed under the [GNU General Public License, version 3 only](LICENSE) (`GPL-3.0-only`), without warranty. The [release guide](docs/RELEASE.md) explains how to distribute matching source code.
