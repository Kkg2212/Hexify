# Hexify dependency notices

Copyright © 2026 Hexify contributors. Hexify’s software is distributed under the GNU GPL version 3 (see LICENSE), without warranty. Third-party components retain their own notices and licenses. The GPL does not grant rights to Pokémon characters, game art or trademarks.

In the app, open **About and licenses** to read the notices. Each [release](https://github.com/Kkg2212/Hexify/releases) includes the matching source, build scripts and vendored code in `source.zip`.

## Engine and graphics

- [PKHeX](https://github.com/kwsch/PKHeX/tree/95a9d43196354e62679eab04b0ae37ea67dfb9be) 26.12.02, copyright Kaphotics and contributors. PKHeX.Core declares GPL-3.0-or-later. Hexify includes the engine, resources and translations, and adapted parts of the interface and drawing code in December 2026. See vendor/PKHeX/LICENSE and vendor/PKHeX/UPSTREAM.txt in the source for the license and dated engine changes.
- [XbrzSharp](https://github.com/tzinmein/xbrz-sharp/tree/6d42c87a8788b56b1c69c9ad204eea4e15b31d1f) by Ho Tzin Mein is a port of [xBRZ](https://sourceforge.net/projects/xbrz/), copyright Zenju, via [Stanio’s Java port](https://github.com/stanio/xbrz-java). The core library uses GPL-3.0 and the upstream documentation uses 0BSD. Hexify changed the project file in December 2026 to omit README packaging. See xbrz-sharp.md in the distribution and vendor/xbrz-sharp/LICENSE.md in the source.
- PKHeX credits [PokéSprite](https://github.com/msikma/pokesprite) by msikma and contributors for shiny sprites. See [PokéSprite’s MIT notice](PokeSprite.txt).
- PKHeX credits [National Pokédex – Icon Dex](https://www.deviantart.com/mbcmechachu/art/National-Pokedex---Icon-Dex-824897934) by MBCMechachu (linked as Pikafan2000 in PKHeX) and collaborators for Pokémon Legends: Arceus sprites. See the [project’s artist credits](https://docs.google.com/spreadsheets/d/1kI_PDXnbghxjN2LBvxA6Pz-QqMYlVGN3Z1EivXOYwNY/edit?usp=sharing).
- The game images in src/Hexify.Assets/img come via PKHeX. Rights in the underlying artwork remain with their owners. These credits document the sources. Hexify claims no permission or ownership of that artwork.
- The six theme photographs have separate terms. [Themes.md](Themes.md) lists authors, sources, licenses and modifications.

## Fonts and interface icons

- Hexify Symbols is built by scripts/build-symbol-font.py from Noto Sans Math and Noto Sans Symbols 2 by the Noto Project Authors, plus glyphs drawn for Hexify. It uses the SIL Open Font License in [HexifySymbols-OFL.txt](HexifySymbols-OFL.txt).
- Lucide 1.94.0 icons were converted to paths. [Lucide-ISC.txt](Lucide-ISC.txt) includes the Feather attribution and MIT terms.
- [Figtree](https://github.com/erikdkennedy/figtree) 2.001 by the Figtree Project Authors, the interface typeface, uses the SIL Open Font License in [Figtree-OFL.txt](Figtree-OFL.txt). Hexify includes the unmodified Regular, Medium, SemiBold and Bold files.
- [JetBrains Mono](https://github.com/JetBrains/JetBrainsMono) 2.304 by the JetBrains Mono Project Authors, for IDs, PIDs, hex and other values read from the save, uses the SIL Open Font License in [JetBrainsMono-OFL.txt](JetBrainsMono-OFL.txt). Hexify includes the unmodified Regular and Medium files.

## Application packages

| Component | Included files |
| --- | --- |
| Avalonia 12.2.2 and platform, theme, font and rendering integrations, copyright 2013–2026 The AvaloniaUI Project | [Avalonia.txt](Avalonia.txt) |
| Avalonia.BuildServices 12.0.0, copyright 2023–2026 The AvaloniaUI Project (build only) | [Avalonia.txt](Avalonia.txt) |
| Avalonia.Angle.Windows.Natives 2.1.27548.20260419 | [ANGLE.txt](ANGLE.txt) |
| SkiaSharp 3.119.4 and HarfBuzzSharp 8.3.1.3, including native assets | [SkiaSharp-HarfBuzzSharp.txt](SkiaSharp-HarfBuzzSharp.txt) and [SkiaSharp-HarfBuzzSharp-NOTICES.txt](SkiaSharp-HarfBuzzSharp-NOTICES.txt) |
| MicroCom.Runtime 0.11.7 | [MicroCom.txt](MicroCom.txt) |
| Tmds.DBus.Protocol 0.94.1 | [Tmds.DBus.txt](Tmds.DBus.txt) |
| QRCoder 1.9.0 | [QRCoder.txt](QRCoder.txt) |
| Microsoft.Win32.SystemEvents and System.Drawing.Common 6.0.0 | [Microsoft-Windows.txt](Microsoft-Windows.txt) and [Microsoft-Windows-NOTICES.txt](Microsoft-Windows-NOTICES.txt) |
| .NET 10 runtime | [dotnet.txt](dotnet.txt) and [dotnet-NOTICES.txt](dotnet-NOTICES.txt) (the installers contain the copies that belong to their exact runtime) |
| ZXing.Net 0.16.11 by Michael Jahn and ZXing contributors (offline QR reading) | [Apache-2.0.txt](Apache-2.0.txt) |
