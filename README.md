# Hexify

A modern save editor for Pokémon games, built on the open-source [PKHeX](https://github.com/kwsch/PKHeX) engine.

## Install

Download the file for your computer from the [latest release](https://github.com/krishnav2007/Hexify/releases/latest). Nothing else has to be installed.

| File | For |
| --- | --- |
| `Hexify-…-Mac-AppleSilicon.dmg` | Macs with an M1 or newer, macOS 14+ |
| `Hexify-…-Mac-Intel.dmg` | Intel Macs, macOS 14+ |
| `Hexify-…-Windows.zip` | Windows 10 and 11, 64-bit |

- **Mac:** open the dmg and drag Hexify into Applications. The first time, macOS blocks it: go to System Settings > Privacy & Security and press **Open Anyway**.
- **Windows:** right-click the zip, choose **Extract All**, and run `Hexify.exe`. If Windows warns you, press **More info**, then **Run anyway**.

The warnings appear because the app has no paid Apple or Microsoft certificate.

## Updates

Hexify looks for a new version on GitHub when it starts, downloads it, and installs it when you close the app. You can check by hand or turn this off in Settings. This is the only thing it sends over the internet by itself.

Always keep a copy of your save file before editing.

## What works

- **Pokémon X and Y** have every PKHeX save tool except the raw block editor: boxes, party, every Pokémon field, legality, trainer, bag, Pokédex, events, gifts, Hall of Fame and the side activities.
- **Omega Ruby, Alpha Sapphire and Generations 5 and 7** have the main tools and pass the same tests with generated saves. Some PKHeX tools specific to those games are missing.
- **Generations 1 to 4, 8 and 9** open and have basic tools, but their save tools haven't been fully verified. Keep backups.
- PKHeX plugins don't work, because they are built for its Windows interface.

## Develop

Needs the .NET 10 SDK. `scripts/package.sh` makes the installers on a Mac. `scripts/test.sh` runs all tests; set `HEXIFY_XY_FIXTURE` to a **copy** of an X/Y save to test with real data. See `docs/DEVELOPMENT.md`.

## License

GPL-3.0, like PKHeX. See `LICENSE` and `licenses/`. Pokémon names and artwork belong to Nintendo, Creatures and GAME FREAK; permission to redistribute the artwork hasn't been verified.
