# Example Course

A finished six-hole course built only from VRC Mini Golf's starter pieces. Open `Example Course.unity`, press Play to try it in ClientSim, and take it apart to see how a course is put together.

| Hole | Par | Pieces | Settings |
| --- | --- | --- | --- |
| 1 Warm-up | 2 | 2 m straight, hump, dished cup | |
| 2 Dogleg | 3 | 2 m straight, corner with a bank wedge, 1 m straight | |
| 3 Windmill | 3 | 1 m straights either side of the windmill | |
| 4 Slider Square | 3 | 1 m straight, slider, open square with its front gate on, three bumper posts | |
| 5 Loop-the-Loop | 3 | 2 m straight, loop, 1 m straight | Own cup forgiveness (1.4) |
| 6 Over the Hill | 3 | 1 m straight, a ramp up and a ramp down, 2 m straight | Own green speed (0.46, fast) |

Every hole starts with an End; most finish with one too. Each hole's tee, cup, bounds and tee panel are the Hole prefab's, moved to fit its pieces.

The world's **Catalog** (under Mini Golf) is a small one: some starter cosmetics removed, the Rainbow trail renamed and moved up, and a colour of the course's own, Fairway, added with **Add Entry**.

If this is the first VRC Mini Golf scene in your project, run **Tools > VRC Mini Golf > Validate Scene** and press **Fix** on `project-not-set-up`: it makes the project-wide changes Add to Scene makes (the ball layer and its collisions). If `ball-wrong-layer` then shows, press its **Fix** too.
