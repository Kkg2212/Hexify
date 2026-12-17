#!/usr/bin/env python3
"""Builds HexifySymbols.ttf: the symbols the 3DS games keep at U+E081-U+E0A5, which ordinary fonts don't have.

Usage: build-symbol-font.py <NotoSansMath-Regular.ttf> <NotoSansSymbols2-Regular.ttf> <output.ttf>     (needs fonttools)
The card, star, weather and similar glyphs come from those two Noto fonts; the faces, arrows and Zz are drawn here.
Noto and the result use the SIL Open Font License 1.1; see licenses/HexifySymbols-OFL.txt.
"""
import sys
from fontTools.fontBuilder import FontBuilder
from fontTools.misc.transform import Transform
from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.cu2quPen import Cu2QuPen
from fontTools.pens.recordingPen import DecomposingRecordingPen
from fontTools.pens.transformPen import TransformPen
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib import TTFont

NOTO = {0xE08D: "…", 0xE08E: "♂", 0xE08F: "♀", 0xE090: "♠", 0xE091: "♣", 0xE092: "♥", 0xE093: "♦", 0xE094: "★", 0xE095: "◎",
        0xE096: "○", 0xE097: "□", 0xE098: "△", 0xE099: "◇", 0xE09A: "♪", 0xE09B: "☀", 0xE09C: "☁", 0xE09D: "☂", 0xE09E: "☃"}
DRAWN = ["neutral", "happy", "sad", "angry", "up", "down", "sleep"]  # U+E081-E087 wide, U+E09F-E0A5 narrow


def box(x0, y0, x1, y1, hole=False):
    p = [(x0, y0), (x0, y1), (x1, y1), (x1, y0)]
    return p[::-1] if hole else p


def face(*features):
    return [box(0, 0, 700, 700), box(60, 60, 640, 640, True), *features]


EYES = [box(190, 380, 260, 500), box(440, 380, 510, 500)]
ARROW = [(0, 0), (0, 80), (200, 110), (330, 230), (370, 430), (230, 430), (410, 700), (590, 430), (450, 430), (400, 190), (240, 40)]
Z = [(0, 0), (0, 60), (190, 260), (10, 260), (10, 330), (300, 330), (300, 270), (110, 70), (300, 70), (300, 0)]
SHAPES = {
    "neutral": face(box(160, 420, 290, 480), box(410, 420, 540, 480), box(240, 200, 460, 260)),
    "happy": face(*EYES, [(170, 290), (240, 290), (290, 230), (410, 230), (460, 290), (530, 290), (440, 160), (260, 160)]),
    "sad": face(*EYES, [(170, 160), (260, 290), (440, 290), (530, 160), (460, 160), (410, 220), (290, 220), (240, 160)]),
    "angry": face([(150, 530), (300, 460), (300, 390), (150, 460)], [(550, 530), (550, 460), (400, 390), (400, 460)], box(220, 190, 480, 260)),
    "up": [ARROW],
    "down": [[(x, 700 - y) for x, y in ARROW][::-1]],
    "sleep": [[(x, y + 370) for x, y in Z], [(x + 320, y) for x, y in Z]],
}


def draw(shape, pen, narrow):
    for contour in SHAPES[shape]:
        points = [(round(x * (0.7 if narrow else 1)) + 50, y) for x, y in contour]
        pen.moveTo(points[0])
        for p in points[1:]:
            pen.lineTo(p)
        pen.closePath()


def main(math, symbols, out):
    fonts = [TTFont(math), TTFont(symbols)]
    glyphs, metrics, cmap = {}, {}, {}

    def add(code, name, glyph, width):
        glyphs[name], metrics[name] = glyph, width
        if code:
            cmap[code] = name

    pen = TTGlyphPen(None)
    for contour in (box(50, 0, 450, 700), box(100, 50, 400, 650, True)):
        pen.moveTo(contour[0]); [pen.lineTo(p) for p in contour[1:]]; pen.closePath()
    add(None, ".notdef", pen.glyph(), 500)
    for start, narrow in ((0xE081, False), (0xE09F, True)):
        for i, shape in enumerate(DRAWN):
            pen = TTGlyphPen(None)
            draw(shape, pen, narrow)
            width = max(x for c in SHAPES[shape] for x, _ in c)
            add(start + i, f"uni{start + i:04X}", pen.glyph(), round(width * (0.7 if narrow else 1)) + 100)
    for code, char in NOTO.items():
        font = next(f for f in fonts if ord(char) in f.getBestCmap())
        source, name = font.getGlyphSet(), font.getBestCmap()[ord(char)]
        record = DecomposingRecordingPen(source)
        source[name].draw(record)
        bounds = BoundsPen(source)
        record.replay(bounds)
        x0, y0, x1, y1 = bounds.bounds
        scale = min(700 / (y1 - y0), 800 / (x1 - x0), 1000 / font["head"].unitsPerEm)
        dy = 0 if char == "…" else 350 - (y0 + y1) / 2 * scale  # centred on the capitals
        pen = TTGlyphPen(None)
        record.replay(TransformPen(Cu2QuPen(pen, 1), Transform(scale, 0, 0, scale, 50 - x0 * scale, dy)))
        add(code, f"uni{code:04X}", pen.glyph(), round((x1 - x0) * scale) + 100)

    fb = FontBuilder(1000, isTTF=True)
    fb.setupGlyphOrder(list(glyphs))
    fb.setupCharacterMap(cmap)
    fb.setupGlyf(glyphs)
    fb.setupHorizontalMetrics({n: (w, fb.font["glyf"][n].xMin) for n, w in metrics.items()})
    fb.setupHorizontalHeader(ascent=800, descent=-200)
    fb.setupNameTable({
        "copyright": "Copyright 2022 The Noto Project Authors (https://github.com/notofonts/math, https://github.com/notofonts/symbols). Copyright 2026 Hexify contributors.",
        "familyName": "Hexify Symbols", "styleName": "Regular", "uniqueFontIdentifier": "HexifySymbols-Regular-1.0",
        "fullName": "Hexify Symbols", "version": "Version 1.0", "psName": "HexifySymbols-Regular",
        "licenseDescription": "This Font Software is licensed under the SIL Open Font License, Version 1.1.",
        "licenseInfoURL": "https://openfontlicense.org"})
    fb.setupOS2(sTypoAscender=800, sTypoDescender=-200, usWinAscent=800, usWinDescent=200, fsType=0)
    fb.setupPost()
    fb.save(out)
    print(f"{len(cmap)} symbols written to {out}")


if __name__ == "__main__":
    main(*sys.argv[1:4])
