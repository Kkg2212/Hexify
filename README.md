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

Hexify looks for a new version on GitHub when it starts and every 30 minutes while it is open. A bar at the top of the window then offers **Update now** and **Not now**. **Update now** downloads the new version, closes Hexify, installs it and opens it again; it asks about unsaved changes first. You can check by hand or turn this off in Settings. This is the only thing it sends over the internet by itself.

Always keep a copy of your save file before editing.

## Editing a save

1. Open a save and choose **Boxes**. Select an empty slot, choose a species, and use **Add to** to place it. Select an existing Pokémon and choose **Apply** to update its slot.
2. Use **Copy** and **Paste** to duplicate a Pokémon in the open save. With a slot focused, Ctrl+C and Ctrl+V also work. On macOS use Command. Paste asks before replacing a Pokémon. **Remove** asks for confirmation and can be undone.
3. **Notes** explains differences from known encounters. You can keep editing and saving with notes present. **Full report** includes an option to show the original PKHeX checks.
4. Use **Save** or Ctrl+S (Command+S on macOS) to write the changes to disk. Applying an edit to a slot is separate from saving the file.

On the **Pokédex** page, **Complete Pokédex** updates all entries and supported completion flags for the current game, including entries hidden by filters. Undo restores your previous progress. In Legends: Arceus, completion means research level 10. Perfect research and story progress are separate.

## What works

- **Pokémon X and Y** have every PKHeX save tool except the raw block editor: boxes, party, every Pokémon field, encounter notes, trainer, bag, Pokédex, events, gifts, Hall of Fame and the side activities.
- **Omega Ruby, Alpha Sapphire and Generations 5 and 7** have the main tools and pass the same tests with generated saves. Some PKHeX tools specific to those games are missing.
- **Generations 1 to 4, 8 and 9** open and have basic tools, but their save tools haven't been fully verified. Keep backups.
- PKHeX plugins don't work, because they are built for its Windows interface.

## Develop

Needs the .NET 10 SDK. `scripts/package.sh` makes the installers on a Mac. `scripts/test.sh` runs all tests; set `HEXIFY_XY_FIXTURE` to a **copy** of an X/Y save to test with real data. See `docs/DEVELOPMENT.md`.

## Fair use of edited Pokémon

Hexify is for your own save files. Like PKHeX, it does not support cheating at the expense of others: don't use edited Pokémon in online battles or competitions, or trade them to people who don't know they were edited. Hexify contains no games, ROMs or BIOS files, and can't download any.

## License and credits

Copyright (C) 2026 Hexify contributors. Hexify is free software under the [GNU General Public License, version 3](LICENSE), and comes with **no warranty**. You may use, share and change it; if you pass it on, pass on the source code and the same rights. The source of each release is attached to it.

Hexify is an independent project built on the work of others:

- **[PKHeX](https://github.com/kwsch/PKHeX)** by Kaphotics and contributors (GPL-3.0-or-later): the engine in `vendor/PKHeX`, unmodified, and the images and translations. Parts of Hexify's interface and image code are adapted from PKHeX's, and have been changed since December 2026.
- **[xBRZ](https://sourceforge.net/projects/xbrz/)** by Zenju, through [XbrzSharp](https://github.com/tzinmein/xbrz-sharp) by Ho Tzin Mein (GPL-3.0): image scaling.
- **[PokéSprite](https://github.com/msikma/pokesprite)** and the **National Pokédex Icon Dex** artists: sprites collected by PKHeX.

Everything else, with the full license texts, is listed in [`licenses/`](licenses/README.md) and in the app under **About and licenses**.

## Not an official product

Hexify is free, unofficial and fan-made. It is not affiliated with, endorsed or sponsored by Nintendo, Creatures Inc., GAME FREAK inc., The Pokémon Company or the PKHeX project. Please don't send Hexify problems to the PKHeX developers; [open an issue here](https://github.com/krishnav2007/Hexify/issues).

Pokémon and Pokémon character names are trademarks of Nintendo, Creatures Inc. and GAME FREAK inc. Game images belong to their owners. They are included only to identify the contents of a save file, **are not covered by Hexify's GPL license**, and no permission from their owners is claimed. If you own something here and want it credited differently or removed, please open an issue.
