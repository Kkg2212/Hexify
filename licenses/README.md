# Hexify dependency notices

The root LICENSE contains the GNU GPL version 3, which covers Hexify as a whole. (PKHeX allows later versions too; the xBRZ scaler is version 3 only.) This directory ships beside the application. Versions below refer to the app project, including transitive dependencies.

## Engine and graphics

- [PKHeX](https://github.com/kwsch/PKHeX/tree/95a9d43196354e62679eab04b0ae37ea67dfb9be) 26.12.02 by Kaphotics and contributors supplies the engine, resources and code adapted for the interface. See LICENSE and vendor/PKHeX/UPSTREAM.txt in the source.
- [XbrzSharp](https://github.com/tzinmein/xbrz-sharp/tree/6d42c87a8788b56b1c69c9ad204eea4e15b31d1f) by Ho Tzin Mein supplies the pixel scaler. It is a port of [xBRZ](https://sourceforge.net/projects/xbrz/), copyright Zenju, by way of the [Java port](https://github.com/stanio/xbrz-java) by Stanio. All use GPL version 3. See xbrz-sharp.md in the distribution and vendor/xbrz-sharp/LICENSE.md in the source.
- PKHeX credits [PokéSprite](https://github.com/msikma/pokesprite) by msikma and contributors for shiny sprites (PokeSprite.txt) and [National Pokédex – Icon Dex](https://www.deviantart.com/pikafan2000/art/National-Pokedex-Version-Delta-Icon-Dex-824897934) by Pikafan2000 and collaborators for Legends Arceus sprites.
- The built-in theme pictures are photos under CC0, CC BY, CC BY-SA or in the public domain. Authors, sources, licences and the changes made are listed in Themes.md.
- Game images come from the PKHeX source. They belong to Nintendo, Creatures Inc. and GAME FREAK inc., are not covered by the GPL, and no permission from their owners is claimed.
- Hexify Symbols is built by scripts/build-symbol-font.py from Noto Sans Math and Noto Sans Symbols 2 by the Noto Project Authors, plus glyphs drawn for Hexify. It uses the SIL Open Font License in HexifySymbols-OFL.txt.
- Lucide 1.94.0 icons were converted to paths. Lucide-ISC.txt includes the Feather attribution and MIT terms.
- Inter by the Inter Project Authors uses the SIL Open Font License in Inter.txt.

## Application packages

| Component | Included files |
| --- | --- |
| Avalonia 12.2.2 and platform, theme, font and rendering integrations, copyright 2013–2026 The AvaloniaUI Project | Avalonia.txt |
| Avalonia.BuildServices 12.0.0, copyright 2023–2026 The AvaloniaUI Project (build only) | Avalonia.txt |
| Avalonia.Angle.Windows.Natives 2.1.27548.20260419 | ANGLE.txt |
| SkiaSharp 3.119.4 and HarfBuzzSharp 8.3.1.3, including native assets | SkiaSharp-HarfBuzzSharp.txt and SkiaSharp-HarfBuzzSharp-NOTICES.txt |
| MicroCom.Runtime 0.11.7 | MicroCom.txt |
| Tmds.DBus.Protocol 0.94.1 | Tmds.DBus.txt |
| QRCoder 1.9.0 | QRCoder.txt |
| Microsoft.Win32.SystemEvents and System.Drawing.Common 6.0.0 | Microsoft-Windows.txt and Microsoft-Windows-NOTICES.txt |
| .NET 10 runtime | dotnet.txt and dotnet-NOTICES.txt (the installers contain the copies that belong to their exact runtime) |
| ZXing.Net 0.16.11 by Michael Jahn and ZXing contributors (offline QR reading) | Apache-2.0.txt |
