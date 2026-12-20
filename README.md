# The Fortress Fixes

BepInEx 5 mod for [The Fortress](https://store.steampowered.com/app/3459150/) (Steam build 23872332, Unity 2022.3.20f1, Mono). It patches the game at runtime with Harmony and leaves the game files unchanged. It fixes some of the game's bugs, listed in [FIXES.md](FIXES.md), and by default also changes its balance, as described in [BALANCE.md](BALANCE.md).

The mod has been played on macOS and on the Windows build running under CrossOver.

## Install

There are two downloads, one for Windows and one for macOS. Each one contains the mod and BepInEx, the free mod loader that starts the mod together with the game. You do not need to install anything else.

### Windows

1. Download [TheFortressFixes-1.0.0-windows.zip](https://github.com/Xm4s/the-fortress-fixes/releases/download/v1.0.0/TheFortressFixes-1.0.0-windows.zip).
2. In Steam, open your Library, right-click **The Fortress** and choose **Manage > Browse local files**. A window opens on the game folder, the one that contains `The Fortress.exe`.
3. Double-click the zip file you downloaded. Windows shows what it contains, a folder named `BepInEx` and two files, `doorstop_config.ini` and `winhttp.dll`. Windows may show the two files without the `.ini` and `.dll` endings.
4. Select all three (Ctrl+A) and drag them into the game folder window.
5. Start the game from Steam as usual.

After the first start with the mod, the file `LogOutput.log` in the `BepInEx` folder of the game contains the line `The Fortress Fixes loaded`.

To play without the mod, delete `winhttp.dll` from the game folder. To play with it again, put the file back.

Under CrossOver or Wine, add a DLL override `winhttp` = `native,builtin` for `The Fortress.exe` in the bottle's Wine configuration, so that Wine loads BepInEx's `winhttp.dll` instead of its own. Under Proton (Linux, Steam Deck) the usual BepInEx launch options are `WINEDLLOVERRIDES="winhttp=n,b" %command%` (not tested with this mod).

**Note.** The Windows install has been tested only on a Mac, with the Windows version of the game running under CrossOver, and not on Windows itself.

### macOS

1. Download [TheFortressFixes-1.0.0-macos.zip](https://github.com/Xm4s/the-fortress-fixes/releases/download/v1.0.0/TheFortressFixes-1.0.0-macos.zip). Double-click it in your Downloads folder, and macOS unpacks it into a folder with the same name.
2. In Steam, open your Library, right-click **The Fortress** and choose **Manage > Browse local files**. A Finder window opens on the game folder, the one that contains `The Fortress_macOS`.
3. Open the unpacked folder. It contains a folder named `BepInEx` and two files, `libdoorstop.dylib` and `run_bepinex.sh`. Select all three (Cmd+A) and drag them into the game folder window.
4. In the game folder, hold the Option key, right-click `run_bepinex.sh` and choose **Copy "run_bepinex.sh" as Pathname**.
5. In Steam, right-click **The Fortress**, choose **Properties** and stay on **General**. Click in the **Launch Options** box and paste with Cmd+V. The path must be between quotes, single or double. Recent versions of macOS add single quotes when they copy the path. If yours did not, type a double quote `"` at the start and at the end. Then type a space and `%command%`. With your own user name, the box now looks like this.

   `'/Users/yourname/Library/Application Support/Steam/steamapps/common/The Fortress/run_bepinex.sh' %command%`

6. Close the window and start the game from Steam.

#### The first start

Here the install gets a bit messy. On the first start macOS shows the message "libdoorstop.dylib" Not Opened, several times in a row. Click **Done** each time, until the game closes.

`libdoorstop.dylib` is the part of BepInEx that loads the mod when the game starts. macOS blocks it because it was downloaded from the internet and it is not notarized by Apple, so macOS cannot check it. You can allow it in two steps.

1. Open **System Settings > Privacy & Security** and scroll down to **Security**. Next to the message about `libdoorstop.dylib`, click **Allow Anyway**.
2. Start the game again from Steam. When macOS asks about "libdoorstop.dylib", this time choose **Open Anyway**, and enter your password if it asks for it.

macOS remembers the choice, and from then on the game starts normally with the mod.

After the first start with the mod, the file `LogOutput.log` in the `BepInEx` folder of the game contains the line `The Fortress Fixes loaded`.

To play without the mod, empty the **Launch Options** box.

## Balance changes

Besides the bug fixes, the mod changes class dice and stats, dice luck, companions, fey key, poison, drops, special powers and special bar, as described in [BALANCE.md](BALANCE.md). To keep only the bug fixes and the original game's rules, change one setting.

1. Start the game once with the mod, then close it.
2. In the game folder, open `BepInEx`, then `config`, then the file `com.github.xm4s.thefortressfixes.cfg` with Notepad on Windows or TextEdit on macOS.
3. Change `BalanceChanges = true` to `BalanceChanges = false` and save.

The mod reads the setting when the game starts. Choose it at the start of a run. A run continued with the other setting keeps the dice luck and fey key state the mod saved under the previous one.

## Where the mod keeps its own data

The game's save file has no fields for some of the mod's state, so the mod keeps it in the game's preferences (`PlayerPrefs`). It keeps the current room in `FortressFixes.Room`, the dice luck in `FortressFixes.DiceLuckHalfPoints` with the balance changes on and in `FortressFixes.DiceRollLuck` with them off, and whether the fey key was used this run in `FortressFixes.FeyKeyUsed`.

The log is in `BepInEx/LogOutput.log`. The mod writes every room it rebuilds on Continue, every Dried Meat effect and every item that leaves the inventory. With the balance changes on it also writes the class data it applies, every room luck roll and the health die rolls after a boss.

## Build

The build needs the .NET SDK and the game installed through Steam. The project references the game's own assemblies and BepInEx from the game folder, and it finds the default Steam folder on macOS and Windows.

```
dotnet build -c Release
```

With the game in another folder, pass its path.

```
dotnet build -c Release -p:GameDir="D:\SteamLibrary\steamapps\common\The Fortress"
```

The build copies `TheFortressFixes.dll` into `BepInEx/plugins` inside the game folder.

## Disclaimer

This repository contains no code from The Fortress. The mod is my own code. It calls the game's functions while the game runs and leaves the game files unchanged. The downloads contain only the mod and BepInEx, with their licences.

In November 2026 I sent these fixes to Baryonyx Games, the developer of The Fortress, at info@baryonyxgames.com, and asked whether they would release them or let me publish them. I never received a reply, so I am publishing them here.

If the developer or the publisher of the game asks for it, I will delete this repository and everything in it.
