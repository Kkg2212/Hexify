# Hexify

Hexify is a free, open-source Pokémon save editor for **macOS and Windows**. Search across boxes, edit a party member’s stats and moves, or pick a tool for the game you’re playing. Hexify uses the [PKHeX](https://github.com/kwsch/PKHeX) engine and has its own desktop interface.

**[Download the latest release](https://github.com/Kkg2212/Hexify/releases/latest)** · [Installation](#install) · [First edit](#make-your-first-edit) · [Report a bug](https://github.com/Kkg2212/Hexify/issues/new) · [Credits](#license-and-credits)

![Hexify’s Boxes screen for Pokémon X: the party on the left, Box 1 on its grass wallpaper in the middle, and the editor open on a level 35 Frogadier on the right](docs/screenshots/boxes.png)

*Boxes with the Pokémon editor open. The save is a generated Pokémon X sample, and every Pokémon in it matches a standard encounter.*

## Install

Open [Releases](https://github.com/Kkg2212/Hexify/releases/latest) and choose the file under **Assets** that matches your computer. The app includes its own .NET runtime.

| Computer | Filename ends in | How to open it |
| --- | --- | --- |
| Mac with Apple silicon (M1 or newer), macOS 14+ | `Mac-AppleSilicon.dmg` | Open the disk image and drag Hexify into Applications. |
| Intel Mac, macOS 14+ | `Mac-Intel.dmg` | Open the disk image and drag Hexify into Applications. |
| Windows 10 or 11, x64 | `Windows.zip` | Choose **Extract All**, then run `Hexify.exe` from the extracted folder. |

On a Mac, **Apple menu → About This Mac** shows which chip you have. The `source.zip` archive is for building Hexify yourself.

macOS or Windows may warn you because these builds lack a verified publisher signature. Check that you downloaded the file from **Kkg2212/Hexify**. If you’re unsure about a warning, stop before opening it.

## Choose a language

Open **Settings → Language** or press **⌘,** on Mac or **Ctrl+,** on Windows. Search by English or native name, for example **Hindi (हिंदी)**. Hexify remembers your choice and leaves your save’s language alone.

The picker has 16 options. Game text follows the selection for English, French, German, Italian, Japanese, Korean, both Spanish variants and both Chinese scripts. Hindi, Indonesian, Polish, Brazilian Portuguese, Russian and Turkish translate the main controls and use English game text. Some tools, messages and help text are still in English.

## Make your first edit

1. **Close the game or emulator and back up your save.** Keep the original somewhere separate. Open a working copy of the in-game save in Hexify. Console saves must already be exported and decrypted.
2. Choose **Boxes** and select a Pokémon. Edit its stats or moves, then choose **Apply** to update that slot. To create one, choose an empty slot, search for a species and use **Add to**.
3. Review **Notes** for differences from known encounters. **Full report** can show the underlying PKHeX checks.
4. Choose **Save a copy as…** to write a new file. Reopen it in Hexify to check the result before importing it into your game. **Save** writes to the current file.

**Apply** changes a slot in memory. **Save** writes the file to disk. To find a command, box or Pokémon, press **⌘K** on Mac or **Ctrl+K** on Windows.

## What can I edit?

- **Boxes and party.** Search, copy, move or remove Pokémon. Compare IVs and EVs, edit moves and review encounter notes.
- **Save progress.** Change trainer details, inventory, Pokédex entries and game-specific event flags. **All tools** shows what’s available for the open save.
- **Larger collections.** Use the batch editor for repeated changes or export a box report as CSV.
- **Appearance.** Choose light or dark mode, six [photo themes](licenses/Themes.md) or your own local picture under **Settings → Themes**. The accent takes the colour of the open game unless you choose another. Animations can be slowed down, sped up or turned off, all together or by kind.

![The dark-mode Overview for the same save: trainer Serena with 31 hours played, a party of six around level 33, 43 of 721 Pokédex entries caught, and the tools for Pokémon X](docs/screenshots/overview.png)

*The Overview in dark mode, with the same sample save.*

Hexify supports save formats across Generations 1–9, from Red and Blue through Legends: Z-A. Tools vary by game. Pokémon X has been tested with a real save. Testing for other games relies on generated saves, so keep backups. PKHeX’s Windows interface plugins are incompatible with Hexify.

<details>
<summary>Examples of game-specific tools by generation</summary>

| Generation | Examples |
| --- | --- |
| 1–2 | Hall of Fame, event flags, Crystal’s GS Ball, clock, decorations, mail and Stadium teams |
| 3 | Battle Frontier, ferry tickets, Mirage Island, Pokéblocks, secret bases and the berry fix |
| 4 | Pokétch, Pokéwalker, honey trees, Underground, Safari Zone and Battle Revolution passes |
| 5 | Battle Subway, Entralink, Entree Forest, C-Gear skins, Join Avenue and Medal Rally |
| 6–7 | Friend Safari, O-Powers, Super Training, Poké Beans, Zygarde Cells, Festival Plaza and Let’s Go capture records |
| 8–9 | Max and Tera Raids, Legends: Arceus research, Brilliant Diamond and Shining Pearl’s Underground, and Z-A flags and donuts |

**Complete Pokédex** affects entries hidden by filters too. In Legends: Arceus it sets research to level 10. Perfect research and story progress are separate. Use **Undo** to restore your previous progress.

</details>

## Updates and feedback

Editing works offline. By default Hexify checks GitHub for updates at startup and every 30 minutes. Choose **Update now** or **Not now**. You can disable automatic checks or check manually in **Settings**.

[Report a bug](https://github.com/Kkg2212/Hexify/issues/new) with the Hexify version, operating system, game, steps to reproduce and what happened. Issues are public. Leave out personal saves, trainer IDs and private file paths.

To build from source, install the .NET 10 SDK and run `dotnet run --project src/Hexify` from the repository root. See the [development guide](docs/DEVELOPMENT.md) for the project layout, tests and packaging.

## License and credits

Copyright © 2026 Hexify contributors. Hexify’s software is distributed under the [GNU GPL version 3](LICENSE), without warranty. Each [release](https://github.com/Kkg2212/Hexify/releases) includes a matching `source.zip`. If you redistribute the software, preserve the notices and provide corresponding source as required by the GPL.

- **[PKHeX](https://github.com/kwsch/PKHeX)** by Kaphotics and contributors supplies the save engine, resources and translations. Hexify adapts parts of its interface and image code. See [local engine changes](vendor/PKHeX/UPSTREAM.txt).
- **[xBRZ](https://sourceforge.net/projects/xbrz/)** by Zenju, Stanio’s Java port and **[XbrzSharp](https://github.com/tzinmein/xbrz-sharp)** by Ho Tzin Mein provide sprite scaling.
- **[PokéSprite](https://github.com/msikma/pokesprite)** by msikma and contributors and **[National Pokédex – Icon Dex](https://www.deviantart.com/mbcmechachu/art/National-Pokedex---Icon-Dex-824897934)** by MBCMechachu and [contributing artists](https://docs.google.com/spreadsheets/d/1kI_PDXnbghxjN2LBvxA6Pz-QqMYlVGN3Z1EivXOYwNY/edit?usp=sharing) are credited by PKHeX for sprite collections.
- See [photo credits and licenses](licenses/Themes.md) and [third-party software, fonts and icons](licenses/README.md). In Hexify, open **About and licenses**.

Hexify is an independent fan project with no affiliation with or endorsement from Nintendo, Creatures Inc., GAME FREAK inc., The Pokémon Company or the PKHeX team. Pokémon names, trademarks, characters and game artwork belong to their respective owners. Hexify’s GPL does not grant rights to them. No permission from those owners is claimed. For credit corrections or removal requests, [open an issue](https://github.com/Kkg2212/Hexify/issues/new).

Use Hexify with your own saves. No games, ROMs or BIOS files are included. Keep edited Pokémon out of online competitions and tell trading partners about edits.
