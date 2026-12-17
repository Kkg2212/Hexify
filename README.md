# Hexify

A modern save editor for Pokémon games, built on the open-source [PKHeX](https://github.com/kwsch/PKHeX) engine.

## Install

Run `scripts/package.sh` on a Mac. The results in `dist/` work on other computers without installing anything else:

| File | For |
| --- | --- |
| `Hexify-…-Mac-AppleSilicon.dmg` | Macs with an M1 or newer, macOS 14+ |
| `Hexify-…-Mac-Intel.dmg` | Intel Macs, macOS 14+ |
| `Hexify-…-Windows.zip` | Windows 10 and 11, 64-bit |
| `Hexify-…-source.zip` | The source code. The GPL requires you to offer it to anyone you give the app to |

Neither system knows the developer, so each shows a warning on first launch. The text file next to the app explains what to press.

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

Needs the .NET 10 SDK. `scripts/test.sh` runs all tests; set `HEXIFY_XY_FIXTURE` to a **copy** of an X/Y save to test with real data. See `docs/DEVELOPMENT.md`.

## License

GPL-3.0, like PKHeX. See `LICENSE` and `licenses/`. Pokémon names and artwork belong to Nintendo, Creatures and GAME FREAK; permission to redistribute the artwork hasn't been verified.
