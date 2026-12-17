# Hexify dependency notices

The root LICENSE contains the GNU GPL version 3. This directory ships beside the application. Versions below refer to the app project, including transitive dependencies.

## Engine and graphics

- [PKHeX](https://github.com/kwsch/PKHeX/tree/95a9d43196354e62679eab04b0ae37ea67dfb9be) 26.12.02 by Kaphotics and contributors supplies the engine, resources and code adapted for the interface. See LICENSE and vendor/PKHeX/UPSTREAM.txt in the source.
- [XbrzSharp](https://github.com/tzinmein/xbrz-sharp/tree/6d42c87a8788b56b1c69c9ad204eea4e15b31d1f) supplies the pixel scaler. Its core uses GPL version 3. See xbrz-sharp.md in the distribution and vendor/xbrz-sharp/LICENSE.md in the source.
- PKHeX credits [PokéSprite](https://github.com/msikma/pokesprite) by msikma and contributors for shiny sprites (PokeSprite.txt) and [National Pokédex – Icon Dex](https://www.deviantart.com/pikafan2000/art/National-Pokedex-Version-Delta-Icon-Dex-824897934) by Pikafan2000 and collaborators for Legends Arceus sprites.
- The PKHeX source includes game art and the PGLDings font. Separate redistribution permissions for all game assets and this font have not been verified. Pokémon names, characters and artwork belong to their respective owners.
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
| .NET 10 | dotnet.txt and dotnet-NOTICES.txt |
| ZXing.Net 0.16.11 by Michael Jahn and ZXing contributors (offline QR reading) | Apache-2.0.txt |
