# Hexify

A modern save editor for Pokémon games, built on the open-source [PKHeX](https://github.com/kwsch/PKHeX) engine.

## Install

Download the file for your computer from the [latest release](https://github.com/Kkg2212/Hexify/releases/latest). Nothing else has to be installed.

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

1. Open a save and choose **Boxes**, or press **+** on an empty slot. Choosing the species opens a large list of every Pokémon that you can search by name or Pokédex number (such as `25`, `1-151` or `1, 4, 7`) and narrow down by generation and type. Use **Add to** to place it. Select an existing Pokémon and choose **Apply** to update its slot.
2. Use **Copy** and **Paste** to duplicate a Pokémon in the open save. With a slot focused, Ctrl+C and Ctrl+V also work. On macOS use Command. Paste asks before replacing a Pokémon. **Remove** asks for confirmation and can be undone.
3. **Notes** explains differences from known encounters. You can keep editing and saving with notes present. **Full report** includes an option to show the original PKHeX checks.
4. Use **Save** or Ctrl+S (Command+S on macOS) to write the changes to disk. Applying an edit to a slot is separate from saving the file.

On the **Pokédex** page, **Complete Pokédex** updates all entries and supported completion flags for the current game, including entries hidden by filters. Undo restores your previous progress. In Legends: Arceus, completion means research level 10. Perfect research and story progress are separate.

## Themes

**Settings › Themes** puts a picture behind the whole window. The panels turn to frosted glass over it, and the picture is darkened (more for bright pictures) so that text stays easy to read. **Darken picture**, **Glass** and **Show Pokémon** adjust the look. Picture themes are always dark.

Six themes are built in, each with a partner Pokémon in the sidebar: Ash-Greninja (a floating torii at night), Pikachu (a thunderstorm), Rayquaza (northern lights), Charizard (a volcanic eruption), Xerneas (Mont-Saint-Michel at dusk) and Sylveon (Mount Fuji in spring). Their photos are freely licensed and credited in [`licenses/Themes.md`](licenses/Themes.md); none of them is official Pokémon art, which has no open licence.

**Add your own…** uses any JPEG, PNG, WebP, GIF or BMP picture on your computer, including official art you have. It is copied into Hexify's settings folder, stays on your computer and can be removed again.

## What works

Every game PKHeX supports opens, from Red and Blue to Legends: Z-A, with boxes, party, every Pokémon field, encounter notes and the save tools PKHeX has for that game:

- **Generations 1 and 2:** trainer, bag, Pokédex, Hall of Fame, event flags, the one-time Pokémon of Red, Blue and Yellow, Crystal's GS Ball, the clock, decorations, mail and Stadium's registered teams.
- **Generation 3:** records, Battle Frontier, ferry tickets and islands, Mirage Island, Pokéblocks, decorations, museum paintings, secret bases, the roaming legendary, the clock and berry fix, mail, gift ribbons and Pokémon Box wallpapers.
- **Generation 4:** the Pokétch, Battle Tower and Frontier, Pokéwalker, seals, accessories, poffins, Pokégear numbers, honey trees, the Underground, the globe, apricorns, the Safari Zone, the Pokéathlon, battle videos, Chatot's recording and Battle Revolution passes and gear.
- **Generation 5:** keys, roamers, Battle Subway, Entralink and Funfest, the Entree Forest, musicals, downloads such as C-Gear skins, Global Link, Unity Tower, Join Avenue and the Medal Rally.
- **Generations 6 and 7:** everything from Pokémon X and Y, plus Poké Beans, Zygarde Cells, the Festival Plaza and Let's Go capture records.
- **Generations 8 and 9:** each Pokédex entry, Max and Tera Raids, Legends: Arceus research, Brilliant Diamond and Shining Pearl's Underground, stickers and poffins, clothing, Z-A flags and donuts.
- **Every game** has a raw block editor for experts.

Pokémon X is tested with a real save; the other games are tested with generated saves, so keep backups. PKHeX plugins don't work, because they are built for its Windows interface.

## Develop

Needs the .NET 10 SDK. `scripts/package.sh` makes the installers on a Mac. `scripts/test.sh` runs all tests; set `HEXIFY_XY_FIXTURE` to a **copy** of an X/Y save to test with real data. See `docs/DEVELOPMENT.md`.

## Fair use of edited Pokémon

Hexify is for your own save files. Like PKHeX, it does not support cheating at the expense of others: don't use edited Pokémon in online battles or competitions, or trade them to people who don't know they were edited. Hexify contains no games, ROMs or BIOS files, and can't download any.

## License and credits

Copyright (C) 2026 Hexify contributors. Hexify is free software under the [GNU General Public License, version 3](LICENSE), and comes with **no warranty**. You may use, share and change it; if you pass it on, pass on the source code and the same rights. The source of each release is attached to it.

Hexify is an independent project built on the work of others:

- **[PKHeX](https://github.com/kwsch/PKHeX)** by Kaphotics and contributors (GPL-3.0-or-later): the engine in `vendor/PKHeX` (local fixes listed in [UPSTREAM.txt](vendor/PKHeX/UPSTREAM.txt)) and the images and translations. Parts of Hexify's interface and image code are adapted from PKHeX's, and have been changed since December 2026.
- **[xBRZ](https://sourceforge.net/projects/xbrz/)** by Zenju, through [XbrzSharp](https://github.com/tzinmein/xbrz-sharp) by Ho Tzin Mein (GPL-3.0): image scaling.
- **[PokéSprite](https://github.com/msikma/pokesprite)** and the **National Pokédex Icon Dex** artists: sprites collected by PKHeX.
- **Theme photos** by Arcimboldo (Eckhard Pecher), Yuriy Stolypin, I'm Priscilla (artographybyp), the U.S. Geological Survey, BeBo86 and reggiepen, under CC BY-SA, CC BY, CC0 or in the public domain: see [`licenses/Themes.md`](licenses/Themes.md).

Everything else, with the full license texts, is listed in [`licenses/`](licenses/README.md) and in the app under **About and licenses**.

## Not an official product

Hexify is free, unofficial and fan-made. It is not affiliated with, endorsed or sponsored by Nintendo, Creatures Inc., GAME FREAK inc., The Pokémon Company or the PKHeX project. Please don't send Hexify problems to the PKHeX developers; [open an issue here](https://github.com/Kkg2212/Hexify/issues).

Pokémon and Pokémon character names are trademarks of Nintendo, Creatures Inc. and GAME FREAK inc. Game images belong to their owners. They are included only to identify the contents of a save file, **are not covered by Hexify's GPL license**, and no permission from their owners is claimed. If you own something here and want it credited differently or removed, please open an issue.
