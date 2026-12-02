# Third-party assets

Every file under `Resources/LowObservable/Art/` and `Resources/LowObservable/Audio/` is by **Kenney**
(www.kenney.nl) and released under **CC0 1.0** (public domain dedication,
https://creativecommons.org/publicdomain/zero/1.0/). Credit is not required; we give it anyway.

Files were taken from a public mirror of Kenney's all-in-one pack,
https://github.com/eturner58/game-assets at commit `fc2cd355a8e7c1d8e625fd650abf64f50a1fddaa`
(folder `kenney/`, each pack's `License.txt` confirms CC0), because kenney.nl itself was not reachable
from the build machine. The originals are the same packs on kenney.nl.

| Our file(s) | Kenney pack | Original file |
|---|---|---|
| `Art/guard.png` | Topdown Shooter | `PNG/Robot 2/robot2_hold.png` |
| `Art/hunter.png` | Topdown Shooter | `PNG/Robot 1/robot1_hold.png` |
| `Art/floor_cellblock.png`, `floor_offices.png`, `floor_labs.png`, `wall.png` | Topdown Shooter | 64 px tiles cut from `Tilesheet/tilesheet_complete.png` (columns,rows 6,0 / 14,1 / 11,0 / 0,10) |
| `Art/crate.png`, `roomba.png`, `decor_*.png` | Topdown Shooter | 64 px tiles cut from `Tilesheet/tilesheet_complete.png` (props area, columns 18-25) |
| `Audio/step_concrete_*.ogg`, `step_carpet_*.ogg` | Impact Sounds | `footstep_concrete_00N.ogg`, `footstep_carpet_00N.ogg` |
| `Audio/captured.ogg`, `throw_land.ogg`, `bump.ogg`, `hide.ogg` | Impact Sounds | `impactPunch_heavy_000`, `impactTin_medium_000`, `impactPlate_light_000`, `impactWood_light_000` |
| `Audio/door.ogg`, `jammer.ogg`, `laser.ogg` | Sci-Fi Sounds | `doorOpen_000`, `forceField_000`, `laserSmall_000` |
| `Audio/noisemaker.ogg` | Retro Sounds 1 | `radar1` |
| `Audio/suspicious.ogg`, `sighted.ogg`, `denied.ogg` | Interface Sounds | `bong_001`, `error_006`, `error_001` |
| `Audio/terminal_tick.ogg`, `terminal_done.ogg`, `escaped.ogg` | Interface Sounds | `tick_002`, `confirmation_002`, `confirmation_004` |
| `Audio/pickup.ogg`, `keycard.ogg`, `mirror.ogg`, `forge.ogg`, `lights.ogg`, `exploit.ogg`, `note.ogg` | Interface Sounds | `pluck_001`, `select_002`, `glass_001`, `glitch_001`, `switch_002`, `maximize_006`, `scroll_001` |
| `Audio/music_cellblock.ogg`, `music_offices.ogg`, `music_labs.ogg` | Music Loops | `Loops/Infinite Descent.ogg`, `Loops/Mission Plausible.ogg`, `Loops/Space Cadet.ogg` |
| `Audio/music_cellblock_b.ogg`, `music_offices_b.ogg`, `music_labs_b.ogg` | Music Loops | `Loops/Sad Descent.ogg`, `Loops/Mishief Stroll.ogg`, `Loops/Flowing Rocks.ogg` |
| `Audio/music_alert.ogg`, `music_alert_labs.ogg` | Music Loops | `Loops/Drumming Sticks.ogg`, `Loops/Alpha Dance.ogg` |

Recreate them all with `python3 scripts/pc/fetch_assets.py` (needs git and Pillow).

`Art/player.png` (C-7 in the jumpsuit) is original art drawn by `draw_player()` in that script, released CC0.

To swap an asset, keep the file name (the code loads by name through `Resources.Load`) and update this table.
Anything added later must be CC0 or similarly permissive, with its source and license recorded here.
