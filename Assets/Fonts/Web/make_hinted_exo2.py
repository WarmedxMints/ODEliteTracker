"""
Builds the hinted Exo 2 files used by the web page (font menu: "Exo 2 (hinted)").

The Exo 2 variable font has no hinting, so Windows draws it slightly soft at small sizes.
This cuts fixed weights out of the variable fonts and adds hinting with ttfautohint.

Requirements:  pip install fonttools ttfautohint-py
Run from anywhere:  python make_hinted_exo2.py

Exo 2 is licensed under the SIL Open Font License 1.1 (the licence text stays in each file's name table).
The copies are renamed "Exo 2 Hinted" because they are modified versions.
"""
from io import BytesIO
from pathlib import Path

from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont
from ttfautohint import ttfautohint

HERE = Path(__file__).resolve().parent
SOURCE = HERE.parent  # Assets\Fonts

FAMILY = "Exo 2 Hinted"
PS_FAMILY = "Exo2Hinted"

# Characters kept: Latin (incl. accented), punctuation, currency, arrows, maths and the shapes the page uses (●, ·).
# Anything else falls back to the next font in the page's font list. Keeps each file small.
UNICODES = [
    *range(0x0020, 0x0250),   # Basic Latin, Latin-1 Supplement, Latin Extended-A/B
    *range(0x2000, 0x2070),   # General Punctuation (– — ‘ ’ “ ” • … ‰)
    *range(0x20A0, 0x20D0),   # Currency
    *range(0x2100, 0x2150),   # Letterlike (℃ ™)
    *range(0x2190, 0x2200),   # Arrows
    *range(0x2200, 0x2300),   # Maths (≈ ≤ ≥ −)
    *range(0x25A0, 0x2600),   # Geometric shapes (● ▲ ▼)
]

# (source file, weight, style name, italic). Weights match those used in index.html.
FACES = [
    ("Exo2-VariableFont_wght.ttf", 400, "Regular", False),
    ("Exo2-VariableFont_wght.ttf", 500, "Medium", False),
    ("Exo2-VariableFont_wght.ttf", 600, "SemiBold", False),
    ("Exo2-VariableFont_wght.ttf", 700, "Bold", False),
    ("Exo2-Italic-VariableFont_wght.ttf", 400, "Italic", True),
]


def rename(font: TTFont, style: str) -> None:
    """Gives the instance its own family name so it can never be mistaken for the original Exo 2."""
    name = font["name"]
    # RIBBI styles go in IDs 1/2; anything else in 1/2 as "Family Style" + typographic IDs 16/17.
    ribbi = style in ("Regular", "Bold", "Italic", "Bold Italic")
    family1 = FAMILY if ribbi else f"{FAMILY} {style}"
    style2 = style if ribbi else "Regular"
    for rec in list(name.names):
        if rec.nameID in (1, 2, 3, 4, 6, 16, 17, 25):
            name.removeNames(nameID=rec.nameID)
    name.setName(family1, 1, 3, 1, 0x409)
    name.setName(style2, 2, 3, 1, 0x409)
    name.setName(f"{PS_FAMILY}-{style}", 3, 3, 1, 0x409)
    name.setName(f"{FAMILY} {style}", 4, 3, 1, 0x409)
    name.setName(f"{PS_FAMILY}-{style}", 6, 3, 1, 0x409)
    if not ribbi:
        name.setName(FAMILY, 16, 3, 1, 0x409)
        name.setName(style, 17, 3, 1, 0x409)


def build(source: str, weight: int, style: str, italic: bool) -> Path:
    font = TTFont(SOURCE / source)
    instantiateVariableFont(font, {"wght": weight}, inplace=True, updateFontNames=False)
    rename(font, style)
    font["OS/2"].usWeightClass = weight
    # STAT is meaningless in a single static instance and still names the original family.
    if "STAT" in font:
        del font["STAT"]

    options = subset.Options()
    options.layout_features = ["*"]   # keep kerning and ligatures
    options.name_IDs = ["*"]          # keep the licence and copyright records
    options.notdef_outline = True
    subsetter = subset.Subsetter(options)
    subsetter.populate(unicodes=UNICODES)
    subsetter.subset(font)

    unhinted = BytesIO()
    font.save(unhinted)

    out = HERE / f"{PS_FAMILY}-{style}.ttf"
    hinted = ttfautohint(
        in_buffer=unhinted.getvalue(),
        hinting_range_min=8,
        hinting_range_max=50,
        windows_compatibility=True,  # avoids clipped glyph tops/bottoms in Windows GDI/ClearType
        no_info=True,                # do not add a ttfautohint version string to the name table
    )
    out.write_bytes(hinted)
    return out


if __name__ == "__main__":
    for face in FACES:
        path = build(*face)
        print(f"{path.name}: {path.stat().st_size // 1024} KB")
