# Working on Hexify

Hexify is a Pokémon save editor: PKHeX's engine with a new cross-platform interface.

## Who is working on what (17 Dec 2026)

Two assistants edit this folder at the same time. Please keep edits small, re-read a file right before changing it, and don't rewrite whole files you didn't create.

| Area | Being worked on by |
| --- | --- |
| New screens: `Views/Entity/*Tab.cs` and sheets, `Views/Shell*`, `Views/Boxes*`, `Views/Home*`, databases, batch editor, settings, `Editors/*` (per-game tools), packaging | Claude |
| `Views/Entity/TextBytesSheet.cs` and `RecordSheets.cs` (done), reviewing and fixing existing code, save safety (`SaveWriter`, undo), sprites, legality report, QR, licence notices, regression tests | Codex |

Build in your own output folder so builds don't collide: `HEXIFY_ARTIFACTS=/some/temp/dir scripts/test.sh`.

The existing entity sheets `TextBytesSheet.cs` and `RecordSheets.cs` cover name bytes, technical records, move shop and Plus moves. The legality tab uses `LegalityView`. QR import uses ZXing.Net locally and export uses QRCoder.

The safety tests use generated saves by default. To repeat the X/Y checks, set `HEXIFY_XY_FIXTURE` to a **copy** of a save with a party member and run `scripts/test.sh SessionSafety SaveWriter EntityIntegration`. The fixture is read into memory. File export tests use a separate temporary directory.

## Layout

| Path | What it is |
| --- | --- |
| `vendor/PKHeX` | PKHeX.Core, unmodified (see `UPSTREAM.txt`). All save formats, encryption, checksums and legality live here. |
| `vendor/xbrz-sharp` | Pixel-art upscaler used for sharp sprites. |
| `src/Hexify.Assets` | Every PKHeX image, its translations and fonts, embedded in one resource assembly. |
| `src/Hexify/Sprites` | Finds and composes images. Port of PKHeX.Drawing to SkiaSharp. |
| `src/Hexify/Services` | Settings, the open save (`Session`), undo, files, dialogs, translations. |
| `src/Hexify/Controls` | Reusable controls. `Form` binds a field to a getter and a setter. |
| `src/Hexify/Views` | Screens. `Views/Entity` is the Pokémon editor. |
| `src/Hexify/Editors` | Save tools for each game, listed in `EditorRegistry`. |
| `tests/Hexify.Tests` | Engine and interface tests. `Ux.Shot` saves Retina screenshots to `artifacts/shots`. |

## Rules

- Never touch `~/Desktop/main`. Tests work on copies.
- Fields write straight into the model. After every edit the whole `Form` re-reads its values, so there is no separate "load" and "save" code to keep in sync.
- Whole-save edits go through `Session.Edit(label, change)`, slot edits through `Session.Write/Delete/Swap/...`. Both are undoable.
- A page that is opened and closed without an edit must leave the save byte-for-byte identical. `EditorTests` checks this for every tool and every game.
