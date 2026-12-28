# Task board

What this repository still owes. A task is added when it is asked for and deleted once it is done.

## The queue

1. **A generic offline installer**, after Pluperfect.VGMusicEditor's first version, which is its first user. Matt, 28 Dec 2026: *"let's build an installer (separate project) to zip it in. We have large pieces of it done for pokestory already, so we can reuse a lot of that stuff. No online installs, just the offline installer, but a way to control the install experience."* and *"that installer comes after we build the tool, first."* Started 28 Dec 2026: *"Let's take 2 so the two non-pokestory projects can be in v1 and tested while we work on the rest of the game features and I gather music."*
2. **An authoring app, included with the installer**, where a person sets up an installer and builds it. Matt, 28 Dec 2026: *"Is it an application that someone can open, call out the install files (or directories) and otherwise set up the installer the way they want it to be so they can compile and distribute it? I'm thinking like NSIS or Inno Setup"* and *"the "authoring app" was supposed to be included with the installer. Like the installer puts files on computers but people need to be able to actually author the installer that actually does that."*
3. **Waiting on Matt: Pluperfect Installer's own options**, in `Pluperfect.Installer.installer`: *"whatever waits on me should be listed so I can get to it whenever I get a free moment"*
   - Its icon. `art/icon.png` is a placeholder, a blue square with a white arrow. The setup program, the authoring app, and the command line are all built with it.
   - A publisher name: `app.publisher`.
   - An accent color: `look.accent`.

## Decisions that still bind

- **Offline only**: no downloads, no update server, no release key. Built from the offline parts of PokéStory's `Mirage.Releases`. Binds the generic offline installer.
- **What an app can turn on**, on top of the install folder and the Start Menu and Desktop shortcuts PokéStory's installer has: its own branding (name, icon, publisher, and colors), a license page, an "Open when finished" checkbox, and an unattended install from the command line. Matt chose all four, 28 Dec 2026. Binds the generic offline installer.
- **Windows, Linux, and macOS**, the set PokéStory builds: `win-x64`, `linux-x64`, and `osx-x64`. Binds the generic offline installer.
- **The four languages PokéStory supports**: *"The installer needs language options, too, for the four languages PokeStory supports (more can come later)"*. English, Spanish, French, and Portuguese, chosen with a language picker in the setup window that starts on the computer's language. Binds the generic offline installer.
- **PokéStory keeps its own installer; this one is the general-purpose one** for tools such as the VG Music Editor: *"that also means pokestory needs to keep its installer, I guess and this one can be the general purpose one I use for other tools like VGM editor"*, 28 Dec 2026. Replaces *"Let's keep separate copies for now."* Binds the generic offline installer.
- **An author points an installer at any files and folders**, chosen for each platform, like Inno Setup. Matt chose it, 28 Dec 2026. Binds the authoring app.
- **The authoring app runs on Windows, macOS, and Linux, and each builds installers for all three.** Matt chose it, 28 Dec 2026. Binds the authoring app.
- **The first version also lets an author set shortcuts of their choosing, optional parts, file types, and see a live preview** of the setup window. Matt chose all four, 28 Dec 2026. Binds the authoring app.
- **On a Mac, an app installs as a `.app` in `~/Applications`.** The author gives a `.app`, or a plain folder and the program to start, which is wrapped in a `.app` with the app's name and icon; file types go in its own Info.plist. Matt chose it, 28 Dec 2026. Binds the authoring app and the setup program.
- **Built in five steps, handed over together**: settings in the attached data with one setup program per platform; the project file and a command-line builder; parts, shortcuts, and file types in the setup window; the authoring app with a live preview; then the VG Music Editor and the authoring app released with it. Matt: *"Yes, without stopping"*, 28 Dec 2026. Binds the authoring app.
- **One project file, built by the app or by a command line**, so a release CI builds from the file the app saves. It replaces the `Installer*` settings in an app's `Installers.proj`. Matt chose it, 28 Dec 2026. Binds the authoring app and the VG Music Editor's release CI.
- **The single-file analyzer stays off**, in the projects and in `Dist.proj`'s single-file publish, because it adds `Microsoft.NET.ILLink.Tasks` at the installed SDK's version to the lock files, and CI's SDK is newer than Matt's. Matt chose it over pinning the SDK and over dropping the lock files, 28 Dec 2026, after CI failed with NU1004. Binds every project and publish here.
- **Unsigned for now**: *"I'll consider signing my app later. Right now, we can move forward without it."* Binds the generic offline installer.
