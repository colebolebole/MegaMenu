# MegaMenu

An in-game mod menu for [Megabonk](https://store.steampowered.com/app/3405340/Megabonk/). Press **F1** in the game to open it.

> **For educational purposes only.** This project exists to learn how Unity IL2CPP games and mod loaders work. Use it at your own risk, in your own single-player game.

## You need your own copy of the game

**MegaMenu does not include Megabonk. You must own the game and have it installed through Steam** ([buy it here](https://store.steampowered.com/app/3405340/Megabonk/)). Nothing in this repository or its releases contains game files, and the mod does nothing without the game.

## Credits

**Megabonk was created by [vedinad and Dani](https://store.steampowered.com/app/3405340/Megabonk/)**, who are credited as its developers and publishers on Steam. All rights to the game, its name, code, art and characters belong to them. If you enjoy it, please buy the game and support them.

MegaMenu is an unofficial fan project. It is not made, endorsed or supported by the game's creators, and this repository contains no game files. Please don't report problems to them while mods are installed.

It is built on [BepInEx](https://github.com/BepInEx/BepInEx), which includes [HarmonyX](https://github.com/BepInEx/HarmonyX) and [Il2CppInterop](https://github.com/BepInEx/Il2CppInterop).

## Leaderboard blocking

**MegaMenu never submits scores to the public leaderboards.** While it is installed, every score upload is blocked, including the friends leaderboard and runs where no cheat was used.

- **Always on.** There is no setting, hotkey or condition that turns it off.
- **Blocked at four levels:** the game's score submission, its upload queue, its uploader, and the Steam call they all go through.
- **No block, no cheats.** If any of the four fails to load, every cheat stays locked.
- **Checked after game updates.** The updater does not rebuild the mod if one of the four is missing from the new version.

To submit scores again, close the game, remove the mod and start the game. Don't remove the mod during a run, because the block only works while the mod is loaded.

Please don't remove this protection from the code. The leaderboards belong to the people who play fairly.
## Features

| Tab | What it does |
|---|---|
| Player | God mode, heal, gold, XP, levels, refreshes/skips/banishes |
| Stats | Multipliers for damage, speed, jumps, luck, XP gain and more |
| Items, Weapons, Tomes | Give yourself anything in the game |
| World | Game speed, freeze enemies, kill all enemies |
| Skins | Unlock skins and their characters while the mod is installed, and lock them again |
| Reset | Start over from scratch, with an automatic backup and a restore button |

Progress, unlocks and Steam achievements earned while cheating are real and stay on your account.

## Install

You need your own copy of Megabonk, installed through Steam.

**Windows:** download `MegaMenuSetup-1.0.1.exe` from [Releases](../../releases), run it and click Install. It finds the game, downloads the BepInEx mod loader (40 MB) if it is missing, and installs the mod. It also puts `MegaMenuBuilder.exe` in the `MegaMenu` folder inside the game folder, for rebuilding the mod after game updates. To remove the mod, run the installer again and click Uninstall.

The programs are not signed, so Windows may warn about an unknown publisher.

**Windows, built from source:** run `MegaMenuBuilder.exe` instead. It also downloads the .NET SDK (285 MB) and compiles the mod on your PC. `MegaMenuBuilder.exe --remove` removes the mod.
**Linux and Steam Deck:** run `bash megamenu.sh`. It is written for both the native version and Proton, and shows the Steam launch option you need to set. It has only been tested in a simulated setup, not yet on a real Linux PC.

## After a game update

Windows, if you used the installer: start the game once, close it, then run `MegaMenuBuilder.exe` from the `MegaMenu` folder inside the game folder.

Windows, from this repository, once the builder has been run:

```powershell
powershell -ExecutionPolicy Bypass -File update.ps1
```

Linux:

```bash
bash megamenu.sh update
```

This scans the new version, rebuilds the mod and lists what is new. New items, weapons, tomes, skins and stats join the menu by themselves.

## Files

| Path | Purpose |
|---|---|
| `src/` | The mod |
| `builder/` | Source of the installer and `MegaMenuBuilder.exe` |
| `build-exe.ps1`, `build-installer.ps1` | Create `MegaMenuBuilder.exe` and the release files |
| `build.ps1` | Builds and installs the mod |
| `update.ps1`, `tools/` | Game update check and scanner |
| `megamenu.sh` | Everything for Linux |
| `test.ps1` | Runs every feature in the real game, on a copy of your save. Starts the game and briefly moves the mouse |

## License

MegaMenu's own code is under the [MIT License](LICENSE). The license does not cover Megabonk, which belongs to its creators, or BepInEx, which has its own license.
