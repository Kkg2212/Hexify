# Hexify's look

Hexify should feel like a well-made tool for one thing, editing Pokémon saves, and not like a template. The chrome stays quiet, and the colour comes from the games: sprites, box wallpapers, type badges, and the colour each game is known by.

The values live in `src/Hexify/Theme` (`Tokens.axaml`, `Styles.axaml`, `Controls.axaml`). Use the tokens and classes there instead of writing colours, fonts or sizes into a view.

## Direction

- **Product.** A desktop editor for Pokémon save files, for players who fix, move or build Pokémon in their own game.
- **Character.** Exact, collectible, a little playful.
- **World.** The in-game PC storage system and the handheld itself: matte plastic, LCD greys, cartridge labels, box wallpapers.
- **Moments.** The box grid with its wallpaper and sprites, and the Pokémon's header in the editor. Everything around them stays calm.
- **Signature.** The game's colour: the accent follows the open save (`Accent = "Game"`, colours in `GameColors.Version`), and a thin strip in that colour sits beside the game's name, like a cartridge label (`Shell.GameStrip`).

## Rules

**Colour**
- Surfaces, lines and text come from one graphite ramp, slightly warm. Light: page `#F5F5F3`, panels and fields `#FFFFFF`, text `#1A1A18`. Dark: page `#141415`, panels `#19191B`, text `#EDEDED`. Lines are text at 8 to 9 %.
- Three text roles only: `Text`, `Muted`, `Faint`.
- The accent marks what is selected or focused and switches that are on. It is not for links, counts, headings or icons in lists.
- The main action is ink (`Button.primary` uses `Ink`/`OnInk`), one per area. When someone picks a colour in Settings, `App.SetAccent` points the ink tokens at it, so the choice shows on the main buttons too; "Game" keeps them black or white.
- `Ok`, `Warn` and `Bad` carry meaning only. Legality notes are `Warn`.
- No gradients between hues, glows or coloured shadows. The type tint behind the editor's portrait is an exception, because it shows the Pokémon's types.
- Picture themes are the one place for frosted glass: the photo fills the window and sections, panels, the sidebar and the editor turn to glass over it (`Theme/Glass.cs`). This is a deliberate choice for the themes; the plain look has no blur or see-through surfaces.

**Type**
- Figtree for the interface, JetBrains Mono (`TextBlock.data`, `.mono`) for values read straight from the save: IDs, PIDs, seeds, hex, play time, money.
- Weights 400 and 500, and 600 for titles (`h1` 22, `h2` 18, `h3` 16). Hierarchy comes from size and colour.
- Sentence case. No uppercase labels with letter spacing.

**Layout**
- A page is sections on the page itself: a title over a hairline (`Ui.Section`, `Border.card`). Don't put sections in boxes, and don't nest boxes. Over a picture theme the same sections become glass cards on their own.
- A filled box (`Ui.Panel`, `Border.panel`) is only for something that holds things: the party, slots, a list you pick from.
- Space on a 4 px grid. Page padding `24, 8, 24, 32`; 32 between sections, 8 to 12 inside them.
- Lists of places to go are rows (`Button.row`), not grids of tiles.
- **Fit to window** (top bar, on by default) enlarges the interface to fill a big window and lets pages use its whole width. Wrap a page's contents in `Fit.Page(content, widest)` instead of setting `MaxWidth`, so the page follows it.

**Icons**
- Lucide at 16 px in the `Faint` colour, in the sidebar, the toolbar, menus and destructive actions. Buttons with clear words don't need one.
- The sparkle means shiny and nothing else. Use `list-checks` for "fill all", `layers` for batch work and `circle-check` for done.
- No emoji in the interface.

**Status**
- Show a mark only when something needs attention: a fainted Pokémon, a checksum that doesn't match, notes about legality. Don't show "all good" badges.
- Empty slots are just empty. The plus appears on hover, keyboard focus and selection.

**Words**
- Say what the thing does in plain words, and name the action and the object on buttons ("Create empty save", "Import Showdown set").
- No greetings ("Welcome to…"), no exclamation marks in Hexify's own text, no hype words.
- Labels, buttons, captions and one-line toasts have no full stop; paragraphs of two or more sentences keep theirs. "…" goes only on commands that open a dialog. Placeholders have none.
- Don't explain a control next to it when its label already says it; use a tooltip for the detail.
- Screenshots and samples use plausible data (`ShowcaseTests.Sample`), marked as sample data where they're published.

**Motion**
- Everything goes through `Theme/Motion.cs`. Things arrive fast and settle gently (90 to 240 ms), and leave a little quicker, the way they came. Nothing loops or bounces.
- What changed shows where it went: the next page, tab or box comes from the side you are heading to, and a list comes out of the field it belongs to.
- Only opacity and position move, on the render thread. Never animate a size that makes the page lay itself out again.
- Everything can be interrupted. A new movement starts where the last one was, and nothing waits for an animation to finish.
- The more often something happens, the less it moves. What a key opens only fades, hints after the first are simply there, and a page opens with its controls already settled.
- With "reduce motion" on in the system, things fade and don't travel (`Motion.Moves`). Each kind can be turned off in Settings › Animations, and the first switch there turns off all of them. New motion needs a `MotionPart`.
- Use what is there: `Enter` and `Leave` for something that comes and goes, `Show` for a row that appears on a page, `Swap` for a change of content, `Ui.Pages` for tabs. Pop-ups get their entrance by themselves. In a template, `t:Motion.Kind` names the transitions.

## Before you add something

Ask whether it would still look right in another app if you swapped the name. If it would, it probably came from a template: make it say something about Pokémon saves instead, or leave it out.
