#!/usr/bin/env python3
"""Fetch the escape game's CC0 Kenney art and audio into Unity's Resources folder.

Reproduces the files listed in
unity/LowObservable/Assets/LowObservable/THIRD_PARTY_ASSETS.md: sparse-clones a public mirror
of Kenney's all-in-one pack at a pinned commit, copies sprites and sounds under semantic names,
and cuts 64 px tiles out of the Topdown Shooter tilesheet. Needs git and Pillow.

    python3 scripts/pc/fetch_assets.py            # writes into the Unity project
    python3 scripts/pc/fetch_assets.py --out DIR  # somewhere else
"""

from __future__ import annotations

import argparse
import shutil
import subprocess
import tempfile
from pathlib import Path

MIRROR = "https://github.com/eturner58/game-assets.git"
COMMIT = "fc2cd355a8e7c1d8e625fd650abf64f50a1fddaa"
ROOT = Path(__file__).resolve().parents[2]
DEFAULT_OUT = ROOT / "unity/LowObservable/Assets/LowObservable/Resources/LowObservable"

TS = "kenney/2D assets/Topdown Shooter"
SPRITES = {
    "guard": f"{TS}/PNG/Robot 2/robot2_hold.png",
    "hunter": f"{TS}/PNG/Robot 1/robot1_hold.png",
}
# name: (column, row, width in tiles) on the 64 px grid of tilesheet_complete.png
TILES = {
    "floor_cellblock": (6, 0, 1),
    "floor_offices": (14, 1, 1),
    "floor_labs": (11, 0, 1),
    "wall": (0, 10, 1),
    "crate": (20, 4, 1),
    "roomba": (20, 11, 1),
    "decor_bush": (18, 8, 1),
    "decor_bush_dry": (19, 8, 1),
    "decor_leaf": (20, 7, 1),
    "decor_stain": (22, 11, 1),
    "decor_debris": (18, 9, 1),
    "decor_plank": (21, 9, 1),
    "decor_armchair_blue": (18, 16, 1),
    "decor_armchair_orange": (18, 17, 1),
    "decor_stool": (19, 17, 1),
    "decor_table": (24, 16, 1),
    "decor_tank": (23, 5, 2),
    "decor_box": (21, 4, 1),
    "decor_bricks": (18, 10, 1),
}
A = "kenney/Audio"
SOUNDS = {
    **{
        f"step_concrete_{i}": f"{A}/Impact Sounds/Audio/footstep_concrete_00{i}.ogg"
        for i in range(5)
    },
    **{f"step_carpet_{i}": f"{A}/Impact Sounds/Audio/footstep_carpet_00{i}.ogg" for i in range(5)},
    "suspicious": f"{A}/Interface Sounds/Audio/bong_001.ogg",
    "sighted": f"{A}/Interface Sounds/Audio/error_006.ogg",
    "captured": f"{A}/Impact Sounds/Audio/impactPunch_heavy_000.ogg",
    "door": f"{A}/Sci-Fi Sounds/Audio/doorOpen_000.ogg",
    "terminal_tick": f"{A}/Interface Sounds/Audio/tick_002.ogg",
    "terminal_done": f"{A}/Interface Sounds/Audio/confirmation_002.ogg",
    "pickup": f"{A}/Interface Sounds/Audio/pluck_001.ogg",
    "keycard": f"{A}/Interface Sounds/Audio/select_002.ogg",
    "throw_land": f"{A}/Impact Sounds/Audio/impactTin_medium_000.ogg",
    "noisemaker": f"{A}/Retro Sounds 1/Audio/radar1.ogg",
    "jammer": f"{A}/Sci-Fi Sounds/Audio/forceField_000.ogg",
    "mirror": f"{A}/Interface Sounds/Audio/glass_001.ogg",
    "forge": f"{A}/Interface Sounds/Audio/glitch_001.ogg",
    "lights": f"{A}/Interface Sounds/Audio/switch_002.ogg",
    "escaped": f"{A}/Interface Sounds/Audio/confirmation_004.ogg",
    "exploit": f"{A}/Interface Sounds/Audio/maximize_006.ogg",
    "bump": f"{A}/Impact Sounds/Audio/impactPlate_light_000.ogg",
    "laser": f"{A}/Sci-Fi Sounds/Audio/laserSmall_000.ogg",
    "hide": f"{A}/Impact Sounds/Audio/impactWood_light_000.ogg",
    "note": f"{A}/Interface Sounds/Audio/scroll_001.ogg",
    "denied": f"{A}/Interface Sounds/Audio/error_001.ogg",
    "music_cellblock": f"{A}/Music Loops/Loops/Infinite Descent.ogg",
    "music_offices": f"{A}/Music Loops/Loops/Mission Plausible.ogg",
    "music_labs": f"{A}/Music Loops/Loops/Space Cadet.ogg",
    "music_cellblock_b": f"{A}/Music Loops/Loops/Sad Descent.ogg",
    "music_offices_b": f"{A}/Music Loops/Loops/Mishief Stroll.ogg",
    "music_labs_b": f"{A}/Music Loops/Loops/Flowing Rocks.ogg",
    "music_alert": f"{A}/Music Loops/Loops/Drumming Sticks.ogg",
    "music_alert_labs": f"{A}/Music Loops/Loops/Alpha Dance.ogg",
}


def draw_player():
    """C-7 in an orange jumpsuit, from above, facing +X. Our own art (CC0), drawn at 4x and
    downsampled so it stays crisp in game. Replaced Kenney's 33 px manRed, which blurred."""
    from PIL import Image, ImageDraw

    S = 4  # supersample
    W, H = 96, 112

    im = Image.new("RGBA", (W * S, H * S), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)

    def ell(cx, cy, rx, ry, fill, outline=None, w=0):
        d.ellipse(
            [(cx - rx) * S, (cy - ry) * S, (cx + rx) * S, (cy + ry) * S],
            fill=fill,
            outline=outline,
            width=w * S,
        )

    cx, cy = 44, H / 2
    ink = (52, 36, 28, 255)
    suit, suit_dark, suit_hi = (236, 112, 32, 255), (196, 82, 18, 255), (250, 150, 70, 255)
    skin, hair = (241, 196, 152, 255), (70, 52, 40, 255)
    ell(cx + 2, cy + 3, 30, 46, (0, 0, 0, 40))  # soft drop shadow
    ell(cx, cy, 22, 40, suit, ink, 3)  # shoulders / jumpsuit
    ell(cx - 7, cy, 9, 26, suit_hi)  # light on the back
    for side in (-1, 1):  # arms reaching forward (+X)
        y = cy + side * 30
        d.rounded_rectangle(
            [(cx - 4) * S, (y - 8) * S, (cx + 22) * S, (y + 8) * S],
            radius=8 * S,
            fill=suit_dark,
            outline=ink,
            width=2 * S,
        )
        ell(cx + 26, y - side * 3, 8, 8, skin, ink, 2)  # hands
    d.rounded_rectangle(
        [(cx - 19) * S, (cy - 9) * S, (cx - 13) * S, (cy + 9) * S],
        radius=2 * S,
        fill=(250, 240, 225, 255),
    )  # number patch
    ell(cx + 4, cy, 17, 17, skin, ink, 3)  # head
    ell(cx - 2, cy, 14, 15, hair)  # short hair, from above
    return im.resize((W, H), Image.LANCZOS)


def git(*args: str, cwd: Path) -> None:
    subprocess.run(["git", *args], cwd=cwd, check=True)


def main() -> None:
    parser = argparse.ArgumentParser(
        description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter
    )
    parser.add_argument("--out", type=Path, default=DEFAULT_OUT)
    out: Path = parser.parse_args().out
    from PIL import Image  # imported late so --help works without Pillow

    with tempfile.TemporaryDirectory() as tmp:
        src = Path(tmp)
        git("init", "-q", cwd=src)
        git("remote", "add", "origin", MIRROR, cwd=src)
        git("sparse-checkout", "set", "--no-cone", f"/{TS}/*", f"/{A}/*", cwd=src)
        git("fetch", "-q", "--depth", "1", "--filter=blob:none", "origin", COMMIT, cwd=src)
        git("checkout", "-q", "FETCH_HEAD", cwd=src)

        (out / "Art").mkdir(parents=True, exist_ok=True)
        (out / "Audio").mkdir(parents=True, exist_ok=True)
        draw_player().save(out / "Art" / "player.png")
        for name, path in SPRITES.items():
            shutil.copyfile(src / path, out / "Art" / f"{name}.png")
        sheet = Image.open(src / TS / "Tilesheet/tilesheet_complete.png").convert("RGBA")
        for name, (c, r, w) in TILES.items():
            sheet.crop((c * 64, r * 64, (c + w) * 64, (r + 1) * 64)).save(
                out / "Art" / f"{name}.png"
            )
        for name, path in SOUNDS.items():
            shutil.copyfile(src / path, out / "Audio" / f"{name}.ogg")
    print(f"[assets] {len(SPRITES) + len(TILES) + 1} images and {len(SOUNDS)} sounds in {out}")


if __name__ == "__main__":
    main()
