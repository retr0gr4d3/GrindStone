# GrindStone

GrindStone is the desktop client for [SwordShine](https://swordshine.online), made for its players by a SwordShine developer. It runs the game, lets you play several accounts side by side, and can automate the grind with scripts.

**[Download the latest release](https://github.com/retr0gr4d3/GrindStone/releases)** for Windows or Linux.

> **SwordShine only.** The game, login, maps and server list all come from `swordshine.online`. GrindStone does not connect to the official AdventureQuest Worlds, so use your SwordShine account. If you bring over accounts saved for AQW, remove them: logging in would send that name and password to SwordShine.

## Contents

- [Install](#install)
- [First steps](#first-steps)
- [Features](#features)
- [Scripts](#scripts)
- [Making scripts with Omniscope](#making-scripts-with-omniscope)
- [Class skill sets](#class-skill-sets)
- [Remote control](#remote-control)
- [Where your files are](#where-your-files-are)
- [Building from source](#building-from-source)
- [Terms, licences and credits](#terms-licences-and-credits)

## Install

### Windows (10 or 11, 64-bit)

| File | What it is |
| :--- | :--- |
| `GrindStone-win-Setup.exe` | The installer (recommended). Adds shortcuts and keeps itself up to date. |
| `GrindStone-win-Portable.zip` | No installation. Extract it anywhere and run `GrindStone.Manager.exe`. |

Both need the **[.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0)**. Flash is not needed: the game runs in the player that comes with GrindStone. ARM PCs run the same x64 files.

### Linux (beta, 64-bit)

Download `GrindStone-<version>-linux-x64.tar.gz`, extract it and run `./GrindStone`. It needs a distribution from about 2022 or later with ICU (`libicu`), and Vulkan or OpenGL. On Wayland it uses XWayland. Omniscope is only in the Windows version for now.

## First steps

1. Open **GrindStone Manager** and add your SwordShine account in **Accounts**.
2. Launch it. Each account opens as a tab in one window.
3. To run a script, open **Scripts > Script Loader**, load a `.cs` file and start it.

Quests whose requirements are met are handed in for you while no script is running, except quests that let you choose a reward. You can turn this off in **Options > Game > Gameplay & Character**.

## Features

**Several accounts at once**
- Every account is a tab. Drag a tab out for its own window, or view all of them in a grid.
- Quick Launch (`Ctrl+Shift+L`) starts saved accounts or whole groups.
- Army controls start, stop or load scripts, log in, travel and change server for every tab together.
- The ButlerV5 plugin makes your other accounts follow and fight beside a main one.

**Automation**
- Script queue, army queue and a Task Scheduler for timed runs.
- Named option profiles, so one script can have different settings per account.
- Pause and resume, automatic relogin, and a watchdog that recovers stuck scripts.
- Discord webhook messages for script starts, stops, crashes, relogs and chosen drops.

**Playing**
- Loadouts that equip a full set and apply its enhancements.
- Fast travel, drop and junk item lists, live statistics, inventory goals and a calendar of resets.
- Daily & Weekly Tracker and Cosmetics plugins.
- Themes, and a hotkey for nearly every action.

**Lighter on your PC**
- Headless mode and hidden tabs lower the frame rate and quality to save processor and graphics work.
- Streamer Mode hides names, guilds, room numbers and chat.

## Scripts

GrindStone comes without ready-made farming scripts and never downloads any. You make your own with Omniscope, write them, or add files you got elsewhere.

- Put `.cs` files in `%AppData%\GrindStone\Scripts`, or choose a custom folder in **Search Scripts**.
- **Search Scripts** lists them with search, categories, pins and sorting.
- Scripts are programs that run on your PC with your rights. Only run ones from people you trust.
- Scripts written for Skua often ask for a newer Skua version in their header and are refused. They were also written for AQW, so expect to adapt them.

A few support files are included because Omniscope's generators, the scripts they write and Loadouts need them: `CoreBots.cs`, `CoreFarms.cs`, `CoreAdvanced.cs`, `CoreStory.cs` and `Tools/ForDevelopers`. GrindStone puts them in your Scripts folder. If an update replaces one that you changed, your copy is kept beside it as `.old`.

## Making scripts with Omniscope

Omniscope is a plugin that shows what the game knows: monsters, drops, quests, shops, items and map data. It can turn that into scripts, using data read from SwordShine while you are logged in.

1. Log in, join the map and open **Omniscope** from the **Plugins** menu.
2. In the map section, use one of these:
   - **Generate Current Map Quests** or **Generate Map Quests** writes a script for the map's quest chain.
   - **Scan Current Map Shops**, then **Generate Merge Shop**, writes a script that farms and buys from a merge shop.
3. The result is saved in `Scripts\WIP`.

Check a generated script before you rely on it. Where the generator could not work out how to get an item, it leaves a comment starting with `FILL_` for you to complete.

## Class skill sets

Skill sets for 269 classes are included. Change them or add your own in **Combat > Skills**. Yours are saved separately and go on top, so updates never overwrite them, and **Reset** brings back the included ones.

## Remote control

You can control your accounts from a phone. It is off by default:

1. Turn on **Remote Control Server Enabled** in **Options > Application**, then restart GrindStone and the Manager.
2. On the phone, open `http://<your PC's address>:8088` in a browser, or use the Android app [`skua-remote.apk`](skua-remote.apk).

> **There is no password.** While it is on, anyone on the same network can control your accounts. Leave it off on shared or public networks, and never forward its port to the internet.

## Where your files are

Everything is in `%AppData%\GrindStone` on Windows and `~/.config/GrindStone` on Linux.

| Path | Contents |
| :--- | :--- |
| `Scripts` | Your scripts and the included support files |
| `UserAdvancedSkills.json` | Your changes to the class skill sets |
| `plugins`, `themes`, `options` | Plugins, themes and script options |
| `Skua.settings.json` | Settings and saved accounts |

## Building from source

You need Windows, git and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The first build also builds the game player, which takes long and needs Rust and Java. [`BuildTools/README.md`](BuildTools/README.md) lists the exact versions.

| Command | Result |
| :--- | :--- |
| `SpeedBuildProject.bat` | Builds your working copy into `Build` |
| `BuildProject.bat` | On `main`, pulls the latest changes first; then builds and starts GrindStone |
| `Publish-Release.bat` | Creates the installer and portable zip in `Build\Releases` |
| `./package-linux.sh` | Creates the Linux package (run it on Linux) |
| `dotnet test Skua.Tests` | Runs the tests |

Pushing a tag such as `v1.0.0` makes GitHub Actions build and publish the release.

The projects are still named `Skua.*` inside, because scripts and plugins refer to those names.

| Folder | Contents |
| :--- | :--- |
| `Skua.App.Avalonia` | The game client |
| `Skua.Manager.Avalonia` | GrindStone Manager |
| `Skua.Core*`, `Skua.Shared.Avalonia` | Script engine, game interface and shared windows |
| `Skua.Plugin.*` | ButlerV5, Cosmetics, Daily Tracker and Omniscope |
| `Scripts` | The support files that come with GrindStone |
| `Mugetsu` | The game player's source |
| `Skua.App.Android` | The Android remote control app |

## Terms, licences and credits

**Using GrindStone on SwordShine is allowed.** It is a client provided for SwordShine by one of its developers, and using it, scripts included, does not break SwordShine's terms of service. This applies to SwordShine only. The software is provided as is, without warranty.

**Licences.** GrindStone is based on [Skua](https://github.com/auqw/skua) and is under the MIT License. Two programs that come with it have their own licence:
- The game player is a build of [Mugetsu](https://github.com/mugetsu-aqw/mugetsu), based on [Ruffle](https://ruffle.rs), under the GPL-3.0. Its source is in [`Mugetsu`](Mugetsu) and its licence texts are in `player\LICENSES`.
- [FFDec](https://github.com/jindrapetrik/jpexs-decompiler), which Omniscope uses to read game files, is under the GPL-3.0 and its library under the LGPL-3.0. Licence texts are in `FFDec\lib`.

**Credits**
- [Retr0gr4d3](https://github.com/Retr0gr4d3): GrindStone
- [Skua](https://github.com/auqw/skua) and its [Scripts](https://github.com/auqw/Scripts) contributors: the original client, the Core scripts, the script generators and the class skill sets
- [ArrowDev](https://github.com/ArrowDev123/Skua): the early Avalonia port
- l0newolf12: ButlerV5
- Lord Exelot: Cosmetics, with Retr0gr4d3
- stinxts: much of the 2.1.7 work

GrindStone is developed with the help of AI tools.
