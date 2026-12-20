# MegaMenu

An in-game mod menu for [Megabonk](https://store.steampowered.com/app/3405340/Megabonk/). Press **F1** in the game to open it.

> **For educational purposes only.** This project exists to learn how Unity IL2CPP games and mod loaders work. Use it at your own risk, in your own single-player game.

## Credits

**Megabonk was created by [vedinad and Dani](https://store.steampowered.com/app/3405340/Megabonk/)**, who are credited as its developers and publishers on Steam. All rights to the game, its name, code, art and characters belong to them. If you enjoy it, please buy the game and support them.

MegaMenu is an unofficial fan project. It is not made, endorsed or supported by the game's creators, and this repository contains no game files. Please don't report problems to them while mods are installed.

It is built on [BepInEx](https://github.com/BepInEx/BepInEx), which includes [HarmonyX](https://github.com/BepInEx/HarmonyX) and [Il2CppInterop](https://github.com/BepInEx/Il2CppInterop).

## Features

| Tab | What it does |
|---|---|
| Player | God mode, heal, gold, XP, levels, refreshes/skips/banishes |
| Stats | Multipliers for damage, speed, jumps, luck, XP gain and more |
| Items, Weapons, Tomes | Give yourself anything in the game |
| World | Game speed, freeze enemies, kill all enemies |
| Skins | Unlock skins while the mod is installed, and lock them again |
| Reset | Start over from scratch, with an automatic backup and a restore button |

**Leaderboards:** while MegaMenu is installed, no score is ever sent to the leaderboards, whether or not you used a cheat. There is no setting to change this, and if the block cannot load, the cheats stay locked. To submit scores again, remove the mod and restart the game. Please keep it that way, to be fair to other players.

Progress, unlocks and Steam achievements earned while cheating are real and stay on your account.

## Install

**Windows:** run `MegaMenuBuilder.exe`. It finds the game, asks before downloading BepInEx and the .NET SDK if they are missing, then builds and installs the mod. To remove the mod, run `MegaMenuBuilder.exe --remove`.

**Linux and Steam Deck:** run `bash megamenu.sh`. It is written for both the native version and Proton, and shows the Steam launch option you need to set. It has only been tested in a simulated setup, not yet on a real Linux PC.

## After a game update

Windows, once the builder has been run:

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
| `builder/`, `build-exe.ps1` | Source of `MegaMenuBuilder.exe`, and the script that creates it |
| `build.ps1` | Builds and installs the mod |
| `update.ps1`, `tools/` | Game update check and scanner |
| `megamenu.sh` | Everything for Linux |
| `test.ps1` | Runs every feature in the real game, on a copy of your save. Starts the game and briefly moves the mouse |
