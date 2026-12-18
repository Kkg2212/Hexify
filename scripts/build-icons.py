#!/usr/bin/env python3
"""Convert the Lucide SVG icons Hexify uses into single path strings.

Usage: build-icons.py <folder with lucide svg files> <output file>
Lucide is ISC licensed; see licenses/Lucide-ISC.txt.
"""
import os, re, sys, xml.etree.ElementTree as ET

ICONS = """
house box boxes users user package backpack book-open flag settings info search x check chevron-left chevron-right
chevron-down chevron-up chevrons-up-down plus minus ellipsis ellipsis-vertical folder-open folder file file-plus save save-all download upload
undo-2 redo-2 trash-2 copy clipboard clipboard-paste clipboard-copy qr-code share-2 external-link refresh-cw rotate-ccw shuffle wand-sparkles
sparkles star heart shield shield-check shield-alert shield-x triangle-alert circle-alert circle-check circle-x circle-help badge-check
database hard-drive table-2 list list-checks layout-grid grid-2x2 grid-3x3 panel-left panel-right panel-right-close panel-left-close
sun moon monitor palette languages keyboard command history clock calendar map-pin map globe egg gift mail trophy medal award crown swords sword dumbbell
gamepad-2 cpu binary hash link unlink lock lock-open eye eye-off pencil pen-line sliders-horizontal filter arrow-up-down arrow-down-up arrow-left arrow-right arrow-up arrow-down
arrow-down-a-z arrow-up-narrow-wide arrow-down-wide-narrow zap flame droplet leaf mountain shirt image image-plus camera music volume-2 bean cookie cake candy cherry apple trees tree-pine tent
fish bug bird paw-print circle-dot circle target radio rss ticket coins wallet banknote gem diamond puzzle flask-conical pickaxe hammer wrench toggle-left
square-check square-dashed scissors log-in log-out power terminal code scroll-text notebook-text file-json file-text file-up file-down file-search folder-search hard-drive-download
hard-drive-upload archive archive-restore loader-circle maximize-2 minimize-2 move grip-vertical mouse-pointer-click pin bookmark tag tags type hexagon component layers
scale ruler weight activity heart-pulse thermometer snowflake cloud wind waves compass navigation footprints bike building-2 store school castle door-open key key-round phone
messages-square message-square bell play pause square circle-play skip-forward sticker stamp brush paintbrush scan-line dna venus mars non-binary percent
sort-asc clipboard-list list-filter calculator rotate-cw lightbulb donut orbit telescope bolt bot hand-heart gauge sprout party-popper ghost
""".split()

def f(v): return float(v or 0)
def n(v):
    s = f"{v:.3f}".rstrip("0").rstrip("."); return s if s not in ("-0", "") else "0"

def ellipse(cx, cy, rx, ry):
    return f"M{n(cx-rx)} {n(cy)}a{n(rx)} {n(ry)} 0 1 0 {n(2*rx)} 0a{n(rx)} {n(ry)} 0 1 0 {n(-2*rx)} 0z"

NUM = r"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?"

def absolute_start(d):
    """A leading relative 'm' is absolute in a standalone path; make that explicit so paths can be joined."""
    m = re.match(rf"\s*m\s*({NUM})[\s,]*({NUM})\s*,?\s*(.*)$", d, re.S)
    if not m: return d
    x, y, rest = m.groups()
    return f"M{x} {y}" + ("" if not rest else rest if rest[0].isalpha() else "l" + rest)

def convert(el):
    t = el.tag.split("}")[-1]; a = el.attrib
    if t == "path": return absolute_start(a["d"])
    if t == "circle": return ellipse(f(a["cx"]), f(a["cy"]), f(a["r"]), f(a["r"]))
    if t == "ellipse": return ellipse(f(a["cx"]), f(a["cy"]), f(a["rx"]), f(a["ry"]))
    if t == "line": return f"M{a['x1']} {a['y1']}L{a['x2']} {a['y2']}"
    if t in ("polyline", "polygon"):
        p = a["points"].replace(",", " ").split()
        return "M" + "L".join(f"{p[i]} {p[i+1]}" for i in range(0, len(p), 2)) + ("z" if t == "polygon" else "")
    if t == "rect":
        x, y, w, h = f(a.get("x")), f(a.get("y")), f(a["width"]), f(a["height"])
        r = min(f(a.get("rx", a.get("ry"))), w/2, h/2)
        if r <= 0: return f"M{n(x)} {n(y)}h{n(w)}v{n(h)}h{n(-w)}z"
        arc = lambda dx, dy: f"a{n(r)} {n(r)} 0 0 1 {n(dx)} {n(dy)}"
        return (f"M{n(x+r)} {n(y)}h{n(w-2*r)}{arc(r,r)}v{n(h-2*r)}{arc(-r,r)}h{n(-(w-2*r))}{arc(-r,-r)}v{n(-(h-2*r))}{arc(r,-r)}z")
    return ""

src, out = sys.argv[1], sys.argv[2]
missing, lines = [], []
for name in dict.fromkeys(ICONS):
    p = os.path.join(src, name + ".svg")
    if not os.path.exists(p): missing.append(name); continue
    d = " ".join(filter(None, (convert(e) for e in ET.parse(p).getroot().iter())))
    lines.append(f"{name}|{d}")
with open(out, "w") as fh: fh.write("\n".join(lines) + "\n")
print(f"{len(lines)} icons written; missing: {missing}")
