# Pluperfect.Installer

[![Build](https://github.com/mnwachukwu/Pluperfect.Installer/actions/workflows/build.yml/badge.svg)](https://github.com/mnwachukwu/Pluperfect.Installer/actions/workflows/build.yml)
[![Release](https://github.com/mnwachukwu/Pluperfect.Installer/actions/workflows/release.yml/badge.svg)](https://github.com/mnwachukwu/Pluperfect.Installer/actions/workflows/release.yml)

Offline installers for apps on Windows, Linux, and macOS. Each installer is one setup program with the whole
app after it, so nothing is downloaded and no administrator is needed. **Pluperfect Installer**, the app,
sets one up and makes it; `pluperfect-installer`, its command line, makes it on a build server.

| | |
|---|---|
| `src/Pluperfect.Installer` | The project file, making installers, and installing, updating, repairing, and uninstalling |
| `src/Pluperfect.Installer.Setup` | The setup window and what it does, shared by the setup program and the app's preview |
| `src/Pluperfect.Installer.SetupApp` | The setup program at the front of every installer |
| `src/Pluperfect.Installer.Authoring` | Pluperfect Installer, the app |
| `src/Pluperfect.Installer.Cli` | `pluperfect-installer`, the command line |
| `build/Dist.proj` | Publishes the setup programs, the app, and the app's own installers |
| `build/Icons.targets` | Makes a program's `.ico` from `art/icon.png` |
| `tests/Pluperfect.Installer.Tests` | NUnit tests |

## Pluperfect Installer

Open it, fill in the sections on the left, and save. The preview on the right is the setup window as it looks
on this computer, page by page; it changes as the project does. **Build** lists anything to fix, and makes the
installers.

| Section | What it sets |
|---|---|
| App | The name, publisher, version, ID, and macOS identifier |
| Look | The icon, the accent color, and the light or dark theme |
| Files | Which platforms get an installer, the files and folders each carries, and the program that starts the app |
| Parts | Pieces of the app the person installing can leave out |
| Shortcuts | Each shortcut's name, its program, and whether it goes in the menu, on the desktop, or both |
| File types | Extensions that open in the app |
| Options | The license, opening the app when the install finishes, installing with no window, the Linux menu categories, and where the installers go |
| Build | The setup programs' folder, what to fix, and making the installers |

## The project file

A `.installer` file is JSON. Paths are from the project file's folder, with forward slashes.

```json
{
  "app": { "id": "myapp", "name": "My App", "publisher": "Me", "identifier": "com.example.myapp", "version": "1.0.0" },
  "look": { "icon": "art/icon.png", "accent": "#4FC3F7", "theme": "Dark" },
  "license": "LICENSE",
  "openWhenFinished": true,
  "quietInstall": true,
  "linuxCategories": "Utility;",
  "files": [ { "from": "docs", "to": "docs", "part": "docs" } ],
  "platforms": {
    "win-x64": { "program": "MyApp", "files": [ { "from": "artifacts/win-x64", "to": "", "part": "" } ] },
    "osx-x64": { "program": "MyApp", "files": [ { "from": "artifacts/osx-x64", "to": "", "part": "" } ] },
    "linux-x64": { "program": "MyApp", "files": [ { "from": "artifacts/linux-x64", "to": "", "part": "" } ] }
  },
  "parts": [ { "id": "docs", "name": "Documentation", "description": "The manual, as HTML", "selected": true } ],
  "shortcuts": [ { "name": "My App", "program": "MyApp", "menu": true, "desktop": true } ],
  "fileTypes": [ { "extension": ".myapp", "description": "My App project", "mimeType": "" } ],
  "output": { "folder": "dist", "fileName": "" }
}
```

| Field | Meaning |
|---|---|
| `app.id` | Lowercase letters, digits, and hyphens. Names the install's records, the Windows uninstall entry, and the Linux install folder |
| `app.name` | The name people see, and the install folder on Windows and macOS |
| `app.publisher` | Shown in the setup window and in Windows' list of installed apps |
| `app.identifier` | A reverse-domain name for macOS |
| `app.version` | The version; `--version` on the command line replaces it |
| `look.icon` | A 256 by 256 PNG of at most 512 KB, for the setup program, the shortcuts, and the file types |
| `look.accent` | A color such as `#4FC3F7` for the main button and the checkboxes, or empty for the computer's own |
| `look.theme` | `Computer`, `Light`, or `Dark` |
| `license` | A text file a first install shows before anything else |
| `openWhenFinished` | Offers to open the app when the install finishes |
| `quietInstall` | Allows installing and uninstalling with no window, from a command line |
| `linuxCategories` | The Linux applications menu's categories, separated by semicolons |
| `files` | What every platform's installer carries |
| `platforms` | `win-x64`, `osx-x64`, and `linux-x64`, each with its own `files` and the `program` that starts the app |
| `parts` | Each part's `id`, `name`, `description`, and whether it starts `selected` |
| `shortcuts` | Each shortcut's `name`, `program`, and whether it goes in the `menu` and on the `desktop` |
| `fileTypes` | Each type's `extension`, `description`, and `mimeType`, or an empty one for a type made up for the app |
| `output.folder` | Where the installers go |
| `output.fileName` | The start of each installer's name; empty for `app.id` |

A file source copies the file into its `to` folder in the app's folder; a folder source copies its contents.
A source with a `part` is installed only when that part is chosen. A program or shortcut is a path in the app's
folder, and on Windows `.exe` can be left off, so one name serves every platform.

On macOS, a source can be a whole `.app`, which then goes in no folder and names its own program. Otherwise
the files go in a `.app` the installer makes, with the program at its top and the app's icon and file types.

## The command line

```bash
pluperfect-installer build D:\Repos\MyApp\MyApp.installer --version 1.0.0
```

| Option | Meaning |
|---|---|
| `--version <version>` | The version to make, in place of the project's |
| `--platform <platform>` | `win-x64`, `osx-x64`, or `linux-x64`; repeat it for more. Every platform in the project when left out |
| `--setup <folder>` | The setup programs, in a folder for each platform. `setup` beside the command line when left out |
| `--out <folder>` | Where the installers go, in place of the project's |

| Platform | Installer |
|---|---|
| Windows | `<fileName>-<version>-win-x64-Setup.exe` |
| Linux | `<fileName>-<version>-linux-x64-Setup.tar.gz`, holding `<fileName>-Setup` |
| macOS | `<fileName>-<version>-osx-x64-Setup.tar.gz`, holding `<name> Setup.app` |

The app and the command line make installers for every platform on any of them. The setup programs they start
from are published on Windows, the only place the SDK can put an icon in a Windows program.

## What it does on a computer

| Platform | The app | The install's records | Shortcuts |
|---|---|---|---|
| Windows | `%LocalAppData%\Programs\<name>\app` | `%LocalAppData%\Programs\<name>` | Start menu and desktop, and an entry in Installed apps |
| macOS | `~/Applications/<name>.app` | `~/Library/Application Support/<name>` | The app itself, and a small `.app` in `~/Applications` for any other program |
| Linux | `$XDG_DATA_HOME/<id>/app`, or `~/.local/share/<id>/app` | `$XDG_DATA_HOME/<id>` | The applications menu |

The records' folder holds `setup` (what was installed), the uninstaller, and `Kept Files` once a file someone
saved has been in the way of an update. An update replaces only what changed. An uninstall deletes only what an
install put there. File types open in the app unless the computer already opens them with another.

## Unsigned installers

Nothing here signs an installer yet, so Windows and macOS warn before opening one. An app's README can give
its users these steps:

| Computer | Opening an unsigned installer |
|---|---|
| Windows | When Windows says it protected your PC, choose **More info**, then **Run anyway**. If the browser holds the download, choose **Keep**. |
| macOS 15 and later | Open the app. When macOS says it cannot check it, choose **Done**, then open **System Settings → Privacy & Security** and choose **Open Anyway** beside its name. |
| macOS 14 and earlier | Control-click the app and choose **Open**. |
| Linux | No warning. |

## Installing from the command line

With `quietInstall` on, the setup program installs with no window:

```powershell
Start-Process -Wait -PassThru "MyApp-1.0.0-win-x64-Setup.exe" "--quiet"
```

| Option | Meaning |
|---|---|
| `--quiet` | No window |
| `--folder <path>` | Install in a folder of the app's own inside `<path>`. Not on macOS, where apps go in Applications |
| `--parts <ids>` | The parts to install, separated by commas, in place of the ones that start chosen |
| `--no-menu-shortcut` | No Start menu, Applications, or applications menu shortcut |
| `--no-desktop-shortcut` | No desktop shortcut |
| `--no-file-types` | The app's file types do not open in it |
| `--open` | Open the app afterward |
| `--uninstall` | Uninstall; the uninstaller in the install's folder takes this too |

| Exit code | Meaning |
|---|---|
| 0 | Done |
| 1 | It failed; the reason is on standard error |
| 2 | It was refused: an unknown option or part, nothing to do, or the app does not allow it |

## Languages

English, Spanish, French, and Portuguese, in `src/Pluperfect.Installer.Setup/lang`. The window starts in the
computer's language and has a picker. Every file has the same keys in the same order.

## Building

```bash
dotnet build D:\Repos\Pluperfect.Installer\Pluperfect.Installer.slnx
```

## Releasing

A tag such as `v1.0.0` runs `release.yml` on Windows, which publishes everything with `build/Dist.proj`, makes
Pluperfect Installer's own installers from `Pluperfect.Installer.installer`, and attaches them to a GitHub
release. To make them here:

```bash
dotnet msbuild D:\Repos\Pluperfect.Installer\build\Dist.proj -t:Installers -p:Version=1.0.0
```

| Folder | What is in it |
|---|---|
| `artifacts\setup\<platform>` | The setup programs, which an app's release CI can publish alone with `-t:Setups` |
| `artifacts\<platform>\app` | Pluperfect Installer and `pluperfect-installer`, with the setup programs in `setup` |
| `artifacts\dist` | Pluperfect Installer's installers |

## Licenses

MIT, in [`LICENSE`](LICENSE). It takes in these packages directly:

| Package | License |
|---|---|
| [Avalonia](https://github.com/AvaloniaUI/Avalonia), with `Avalonia.Desktop`, `Avalonia.Themes.Fluent`, and `Avalonia.Fonts.Inter` | MIT |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | MIT |
| NUnit, NUnit3TestAdapter, and NUnit.Analyzers, in the tests | MIT |
| Microsoft.NET.Test.Sdk, in the tests | MIT |
