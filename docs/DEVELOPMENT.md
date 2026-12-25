# Working on Hexify

Hexify is a Pokémon save editor: PKHeX's engine with a new cross-platform interface.

## Notes

Build in a separate output folder when another build is running: `HEXIFY_ARTIFACTS=/some/temp/dir scripts/test.sh`.

The existing entity sheets `TextBytesSheet.cs` and `RecordSheets.cs` cover name bytes, technical records, move shop and Plus moves. The legality tab uses `LegalityView`. QR import uses ZXing.Net locally and export uses QRCoder.

The safety tests use generated saves by default. To repeat the X/Y checks, set `HEXIFY_XY_FIXTURE` to a **copy** of a save with a party member and run `scripts/test.sh SessionSafety SaveWriter EntityIntegration`. The fixture is read into memory. File export tests use a separate temporary directory.

## Layout

| Path | What it is |
| --- | --- |
| `vendor/PKHeX` | PKHeX.Core with local fixes listed in `UPSTREAM.txt`. All save formats, encryption, checksums and legality live here. |
| `vendor/xbrz-sharp` | Pixel-art upscaler used for sharp sprites. |
| `src/Hexify.Assets` | Every PKHeX image and its translations, embedded in one resource assembly. |
| `src/Hexify/Sprites` | Finds and composes images. Port of PKHeX.Drawing to SkiaSharp. |
| `src/Hexify/Services` | Settings, the open save (`Session`), undo, files, dialogs, translations. |
| `src/Hexify/Controls` | Reusable controls. `Form` binds a field to a getter and a setter. |
| `src/Hexify/Theme` | Colours, corner sizes and shadows (`Tokens`), control looks (`Controls`, `Calendar`) and shared styles (`Styles`). Use these instead of values in a view, and follow [DESIGN.md](DESIGN.md). Picture themes: `Backdrops` (the catalogue, decoding, darkening and frosting, and pictures users add) and `Glass` (the picture behind the window and the glass brushes). The theme photos are in `src/Hexify.Assets/themes`; the fonts are in `src/Hexify/Assets/Fonts`. |
| `src/Hexify/Views` | Screens. `Views/Entity` is the Pokémon editor. |
| `src/Hexify/Editors` | Save tools, one folder per generation plus `Common`. `EditorRegistry.Tools.cs` (shared), `.Classic.cs` (Gens 1 to 5) and `.Modern.cs` (Gens 7 to 9 and raw blocks) list them with the same availability rules as PKHeX's SAV tab. |
| `tests/Hexify.Tests` | Engine and interface tests. `Ux.Shot` saves Retina screenshots to `artifacts/shots`. `scripts/test.sh Showcase` draws the main screens with a realistic sample save (`ShowcaseTests.Sample`) as `showcase-*.png`; the README screenshots come from there. |

## Releases and updates

`scripts/release.sh "what changed"` commits and pushes. Any push to `main` that changes the app runs `.github/workflows/release.yml`: it picks the version, runs the tests, builds the installers, makes a real copy update itself on Windows and macOS (`scripts/test-update.py`), and only then publishes the release. If a step fails, nothing is published and nobody's app changes.

The version is the one in `Directory.Build.props`, or the last release plus 0.0.1 if that is already out. Add `[skip ci]` to a commit message to push without releasing.

`Services/Updater.cs` reads the latest GitHub release when the app starts and every 30 minutes after that. The bar at the top of the window (`Shell.ShowUpdateBar`) offers it. After **Update now**, the download is checked against the SHA-256 GitHub reports and unpacked to the `updates` folder, the app closes, and the new version replaces the old one and starts. Keep the file names made by `scripts/package.sh` and the `--apply-update` arguments stable: installed copies depend on them.

The repository has to stay public: installed copies read the releases without signing in.

## Working from more than one computer

GitHub holds the only master copy. Run `git pull` before you start, and never copy a project folder over another one: an older copy undoes newer work. To put the project on another computer, use `git clone https://github.com/Kkg2212/Hexify.git`.

## Rules

- Never test with an original save. Tests work on copies.
- Fields write straight into the model. After every edit the whole `Form` re-reads its values, so there is no separate "load" and "save" code to keep in sync.
- Whole-save edits go through `Session.Edit(label, change)`, slot edits through `Session.Write/Delete/Swap/...`. Both are undoable.
- `SaveSnapshot` has to cover everything a format keeps outside `Data`: the unpacked party, boxes and daycare of Generations 1 and 2, and the party and partner references of Let's Go. `DataLossTests` covers these.
- Delete or clear many box slots through `BoxTools`, not `SaveFile.ClearBoxes` or `IBoxManip.Execute`: PKHeX doesn't protect the Let's Go party, and its Legends: Arceus "untrained" rule deletes trained Pokémon.
- Slot undo also restores what else the edit touched (Pokédex, records, team references) through `SlotDelta`. Data a save keeps outside its buffers has to be added there and in `SaveSnapshot`.
- Compare Pokémon with `EntityEditor.Contents`, not `PKM.Data`: Generations 1 and 2 keep names beside it.
- Wrap anything that shows an ID, PID, encryption constant, seed or tracker in `Form.Secret` or `Privacy.Shown`, and pass report text through `Privacy.Clean`.
- Read typed numbers with `NumberBox.TryParseNumber`. It accepts a point or a comma and never drops a separator.
- Read batch instructions with `BatchScript.Parse`. PKHeX's reader drops lines it can't understand, and a dropped filter means everyone is changed.
- A slot whose `CanWriteTo` is false (daycare, GTS, Battle Box, locked box slots) is view-only. `EntityEditor.IsReadOnly` turns its fields off and `Form.ReadOnly` drops any edit, so never offer to apply a change there. `ReadOnlySlotTests` covers this.
- A page that is opened and closed without an edit must leave the save byte-for-byte identical. `EditorTests` checks this for every tool and every game, visiting every tab and several entries of each list.
- Some blocks are encrypted in the save (Gen 4 and 5 records, the Entree Forest) or decrypted in place when read (battle videos). Read them from a copy and write through the save, then encrypt again, so that only looking never changes a byte.
- A picker or list that only chooses what to show is not an edit: build it outside the `Form` so it doesn't mark the save as changed.
- Work that runs in the background is started with `.Forget()` (from `Services/Errors.cs`), never `_ = Task`, so a failure is shown instead of vanishing. Errors on the interface thread are caught too: Hexify shows them, writes them to `errors.log` in its folder, and keeps running. Every test fails on an error Hexify caught.
- A Pokémon written back with `EntityImportSettings.Verbatim` keeps its old checksum. After changing anything the checksum covers (held item, moves, species...), call `RefreshChecksum()` first, or the game shows a Bad Egg. Party-only bytes (held letters, the Gen 3 letter number) are outside it.
- Engine helpers can be wrong for a format (a Battle Pass member, a blank Gen 4 letter, a Z-A value set by key). A test that saves, reopens and checks the result is the way to find out.
- `HEXIFY_TOOL_SHOTS="E,FR:records3" scripts/test.sh ToolShots` saves a screenshot of every tool of those games to `artifacts/shots/tools`, for checking layouts by eye; `HEXIFY_TOOL_SHOTS_SIZE=900x650` tries a smaller window.
- `scripts/test.sh Transitions` exercises the full window across file switches, draft prompts, party moves, Showdown imports, gift cards and undo. Run it after changes to editor state or navigation.
- `JourneyTests` open real files of every generation in the full window, edit tools and Pokémon, save, reopen and walk undo; some cover one tool's whole job (mail, Battle Passes, Z-A flags).
- A field whose getter fails on an odd value (a damaged or hacked save) is skipped by `Form.Track`, with one notice for the page and a line in `errors.log`; a page whose `Build` fails shows a message instead. Code that runs while building a page, outside a tracked field, has to cope with such values itself (`Parts.TryRead`).
- A picture theme shows its photo behind the whole window and turns sections (`Border.card`), panels (`Border.panel`), sheets (`Border.sheet`, such as the Overview's trainer header), the sidebar and the Pokémon editor into frosted glass by themselves; `Glass` lines each brush up with the picture after every layout pass, scroll and transform animation. In the plain look, sections lie flat on the page and sheets have no frame. In-window overlays that must stay solid get class `solid` (dialogs have it). Menus, tooltips and toasts use `Raised`, which stays opaque because popups are separate windows. `App.SetGlass` holds the see-through colours.
- A built-in theme needs a freely licensed picture (CC0, CC BY, CC BY-SA or public domain, never official Pokémon art), an entry in `Backdrops.BuiltIn` with its credit, and a row in `licenses/Themes.md`. `ThemeTests` checks the credits and that text on the picture and on the glass keeps its contrast.
- The accent defaults to the open game's colour (`GameColors.Version`, setting `Accent = "Game"`). It marks selection, focus and switches; main buttons are ink (`Ink`/`OnInk`) until someone chooses a colour, which then fills them too, and notes about legality use `Warn`. See [DESIGN.md](DESIGN.md) before adding colour, icons, cards or helper text.
- Animations go through `Theme/Motion.cs` (rules in [DESIGN.md](DESIGN.md)). `scripts/test.sh Motion MotionChanges` compares drawn frames, so a control left half faded or a picture left behind fails. Look at the real app too: pop-ups are windows of their own there, and screens are sharper than in the tests.
- Species fields (`Parts.Species` and the editor's) open `SpeciesChooser`, a large window with name, Pokédex number, generation and type filters. Any long `Picker` can do the same through `Picker.Chooser`.
- `HEXIFY_FUZZ="all" scripts/test.sh Fuzz` fills sample saves with random bytes, opens every tool without editing, and lists in `artifacts/fuzz-*.txt` what failed or what looking changed. Saves the engine itself can't open or copy are listed too; those aren't Hexify's to fix.
- `HEXIFY_FUZZ_PAYLOAD=1 HEXIFY_FUZZ=XD,RSBOX,SN,US,GP,BD scripts/test.sh Fuzz` keeps the file structures needed to reach those tools. Inspect `artifacts/fuzz-payload-*.txt` separately from the whole-file report. The fuzz suite records findings in these reports even when the test runner exits successfully.
- `HEXIFY_BUTTON_REPORT="all" scripts/test.sh ButtonEffects` clicks every action button of every tool on a fresh save and lists those that changed nothing in `artifacts/button-effects-*.txt`. Most have a reason (a menu, nothing to do on a new save); the rest are bugs.
