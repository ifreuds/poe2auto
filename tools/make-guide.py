#!/usr/bin/env python3
"""Cuts the pictures of the guides (HubGuide.cs) from the pictures of the app's own pages.

    python3 -I tools/make-guide.py <folder with the pictures> guide

The pictures come from "AutoCraft.exe /shots <folder>", or from the artifact "Pictures" of a run on GitHub.
Run it again when a page looks different. build.bat puts the results into the exe.
"""
import os
import sys

from PIL import Image

# Not made here: way-tab.jpg and craft-key.jpg, cut by hand from screenshots of the game, without tab names and stack counts.
MENU = 232  # the menu on the left of every page picture is left out

# guide picture: page picture, left, top, width. The height is always half the width.
CUTS = {
    "way-setup": ("04-setup-folder", 370, 180, 800),
    "way-sort": ("14-sorting", 0, 66, 1000),
    "way-run": ("18-running", 190, 190, 800),
    "tab-start": ("21-tab-lists", 20, 75, 1150),
    "tab-goals": ("22-tab-marks-high", 20, 70, 1150),
    "tab-sort": ("25-tab-found-priced", 20, 70, 1150),
    "tab-run": ("25-tab-where", 20, 78, 1150),
    "roll-start": ("30-gear-start", 30, 110, 1120),
    "roll-mods": ("32-jewel-roll", 375, 160, 800),
    "roll-hit": ("36-jewel-hit", 180, 66, 860),
    "mods-find": ("61-book", 20, 70, 1140),
    "mods": ("62-book-ring", 20, 165, 1140),
    "mods-levels": ("63-book-levels", 20, 165, 1140),
    "mods-ways": ("66-book-other-0", 20, 165, 1140),
    "log": ("40-jewel-log", 0, 62, 1000),
    "craft-list": ("70-craft-list-empty", 0, 62, 1140),
    "craft-guess": ("72-craft-guess", 300, 72, 880),
    "craft-many": ("75-craft-many", 300, 72, 880),
    "craft-money": ("80-finish", 0, 126, 964),
    "craft-story": ("86-story-3", 20, 66, 1140),
    "set-currency": ("08-settings-currency", 290, 66, 880),
    "set-keys": ("12-settings-keys", 310, 60, 860),
}


def main():
    pages, out = sys.argv[1:3]
    os.makedirs(out, exist_ok=True)
    for name, (page, x, y, w) in CUTS.items():
        im = Image.open(os.path.join(pages, page + ".png")).convert("RGB")
        x += MENU
        box = (x, y, x + w, y + w // 2)
        if box[2] > im.width or box[3] > im.height:
            raise SystemExit("%s does not fit into %s" % (name, page))
        im.crop(box).save(os.path.join(out, name + ".jpg"), quality=88, optimize=True)


main()
