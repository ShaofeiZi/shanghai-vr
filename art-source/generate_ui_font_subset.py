#!/usr/bin/env python3
"""Rebuild the offline ShanghaiVR UI subset from the OFL Noto variable font.

Run with an isolated Python containing fontTools:
  python -I art-source/generate_ui_font_subset.py SOURCE_VF.ttf OUTPUT.ttf TEXT_ROOT
"""
from pathlib import Path
import sys
from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont

source, output, text_root = map(Path, sys.argv[1:4])
required = set(range(32, 127))
for path in text_root.rglob("*.cs"):
    required.update(ord(char) for char in path.read_text() if ord(char) >= 128)

font = TTFont(source, recalcTimestamp=False)
instantiateVariableFont(font, {"wght": 500}, inplace=True)
options = subset.Options()
options.name_IDs = ["*"]
options.name_legacy = True
options.name_languages = ["*"]
options.layout_features = ["*"]
options.notdef_outline = True
subsetter = subset.Subsetter(options=options)
subsetter.populate(unicodes=required)
subsetter.subset(font)
for record in font["name"].names:
    if record.nameID in (1, 4, 6):
        record.string = "ShanghaiVRUI"
    elif record.nameID == 2:
        record.string = "Medium"
font.save(output)
print(f"Wrote {output} with {len(required)} required codepoints; cmap={len(font.getBestCmap())}")
