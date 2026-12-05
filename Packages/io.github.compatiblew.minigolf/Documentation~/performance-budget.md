# Performance budget

VRC Mini Golf publishes what its own parts cost, so you can plan your world's budget around it. The budget is set for the hardest case it supports: a **Quest 2 at 72 Hz with 80 players** in the instance. It covers only the prefab's own parts (kits, holes, courses and the starter catalog), not your world or your own hole geometry.

| What | Draw calls | Triangles | Other |
| --- | --- | --- | --- |
| A kit (what everyone sees of one player during their round: ball, putter and status label) | ≤ 3 | ≤ 2,000 | |
| A trail (the trail allowance, per kit) | ≤ 1 | ≤ 200 | |
| A hole's own art (tee, cup, flag, tee panel) | ≤ 3 | ≤ 1,000 | |
| A course's own art (start station with putter rack, scoreboard) | ≤ 6 | ≤ 5,000 | A course built from starter pieces, holes and pieces included, draws in 7 calls however many holes it has: the course's own art, the pieces' three surfaces, and the holes' art, whose cups all draw in one |
| Udon (CPU) time, 80 kits idle | | | ≤ 0.1 ms a frame |
| Udon (CPU) time, 80 balls rolling with trails | | | ≤ 1.5 ms a frame |
| Download, with the starter catalog and sounds | | | ≤ 10 MB |

A miss is treated as a bug in the package: the code or art is fixed, the number is never raised.

## How it is counted and checked

- **Draw calls** are counted per material (each of the package's materials draws in one pass, the cup's included), which is what batching reaches when it can: the package's solid-coloured art shares one material, **Solid Colours**, with each part's colour in its mesh, and the still parts of holes and courses (and the pieces) are static, so they batch. Not everything batches on a Quest, though: a kit moves, its parts are separate meshes, its ball and tinted band carry the player's colour, and each text is a mesh of its own, so a kit can take up to one call per renderer (about 6) there.
- **Triangles** are the meshes', two per letter of text (counted at the longest the game fills it), and each trail's at its longest.
- The art half (draw calls, triangles, download) is checked on every change to the package. The Udon half is profiled on a Quest 2 before each release, in a stress scene with 80 faked players whose balls are all rolling with trails.

## What keeps it cheap

- **Idle kits do no per-frame work.** A player not in a round costs nothing each frame; the status label follows the ball only during a round, the putter checks the swing only while held, and a ball runs only while it rolls.
- **Distant balls don't replay.** Another player's putt is replayed with physics only within the golf manager's **Replay Distance** (25 m); farther away the ball appears where it comes to rest. Lower it to save frame rate, raise it for long sightlines ([Course settings](course-settings.md#replay-distance-and-other-players-balls)).
- **Trails draw only while a ball rolls,** and only for balls being played out on your screen. Turn the trail slot off with the manager's **Allow Trails**, and each player can hide other players' trails.
- **The scoreboard redraws only when something changes,** at most once a second.
- **Shared materials,** with per-player colours set per renderer, never a material per player.

## Your art and the budget

When you replace art or add cosmetics you can make the prefab more expensive than its published budget. The validator warns, and never blocks the upload:

- `kit-over-budget`: the Player Kit's own art (ball, putter, status label) is over 3 draw calls or 2,000 triangles.
- `cosmetic-over-budget`: a catalog putter head takes the kit over it for every player who picks it.
- `trail-over-allowance`: a catalog trail can draw more than 1 draw call or 200 triangles.

Each counts one draw call per material a renderer uses (per trail renderer for trails), so the cheapest fix is usually fewer materials: one material with colours in the mesh, like **Solid Colours**. With 80 players, every extra call or triangle on a kit is paid 80 times.

Your own hole geometry isn't part of the budget, but the same advice holds: mark still geometry static, share a few materials, and use shaders that render on Quest and phones.
