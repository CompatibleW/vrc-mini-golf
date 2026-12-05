# Building holes

A **course** is an ordered set of holes played as one round, with its own start station and scoreboard. A **hole** is one stretch from a tee to a cup, with a par. This page covers the parts of a hole, the starter pieces you can build it from, and how your own geometry plays. Per-hole settings such as par and green speed are on [Course settings](course-settings.md).

## How a course is laid out

```
Mini Golf                 golf manager (world settings, catalog, sound set)
└─ Course 1               GolfCourse
   ├─ Start Station       start, resume and settings; its Putter Rack
   ├─ Scoreboard
   ├─ Hole 1              GolfHole
   │  ├─ Pieces           the hole's geometry (yours to replace)
   │  ├─ Tee              where the ball starts
   │  ├─ Cup              with its flag
   │  ├─ Bounds           the play area (a trigger box)
   │  └─ Tee Panel        Reset and Skip
   └─ Hole 2 ...
```

- **The hierarchy order is the hole order.** Drag holes up or down under the course to reorder them. The course's and the manager's lists, the hole numbers and the tee panels' titles stay in step on their own, before every build too; there is nothing to refresh. A hole object whose name starts with "Hole" is renamed to its number.
- Every hole must be inside its course, and every course inside the golf manager's scene. A world can have several courses; each needs its own start station with a putter rack.
- Moving the whole course (its root object) moves everything with it and doesn't count as a layout change.

## Add Hole

Select the course and press **Add Hole** in its inspector. The new hole goes last and has only its working parts: a tee, a cup with its flag, a bounds box and a tee panel. It lands on the surface under the Scene view's focus point (the point the Scene view orbits round; frame your geometry with **F** first), and its tee and cup are dropped onto the surface below each of them. Build the hole's look around them, or move them to your geometry.

To remove a hole, delete its object.

## The tee and the cup

- **Tee:** where the ball is placed at the start of the hole and after a penalty that returns it. Put it on the green.
- **Cup:** the centre of the cup, level with the green. A ball crossing it slowly enough for how far off-centre it passes drops in; faster, it curls around the rim (a lip-out) or hops over. The cup's radius is the hole's **Cup Radius** (0.054 m, a regulation 108 mm cup). The ball is a regulation 42.7 mm ball. The cup's art (**Cup Hole**) looks like a real hole in whatever green is under it, without cutting your geometry, and a sunk ball drops into it ([Replacing art](replacing-art.md#the-cup-flag-and-tee)). It has no collider, so the ball never falls through: the cup rule decides. The cup's flag fades out on a player's screen while their own ball is near the cup (the world's **Flag Hide Distance**, [Course settings](course-settings.md#flag)).

**Snap to surface**, in the hole's inspector, drops the tee and the cup onto the surface below each of them (looking from 10 cm above, so a marker sunk just into the green finds it too). A cup over a **Dished Cup** goes to the centre of its dish instead (the piece's **Cup Spot**). The validator warns when either floats more than 3 cm above the surface (`tee-above-surface`, `cup-above-surface`, with a Fix), and blocks the upload when there is nothing under it (`no-surface-under-tee`, `no-surface-under-cup`).

## Bounds and hazards

Both are ordinary trigger colliders, so edit them with Unity's own tools (the Box Collider's **Edit Collider** button, or any collider shape).

- **Bounds:** the play area, listed in the hole's **Bounds**. A ball that leaves every one of them is out of bounds: one penalty stroke, and it goes back to where it last came to rest. Add more colliders to the list to cover an L-shaped hole. Leave the list empty for a hole with no out of bounds (walls only). The tee and the cup must be inside the bounds (`tee-out-of-bounds`, `cup-out-of-bounds`).
- **Hazards:** water and other penalty areas, listed in the hole's **Hazards**. A ball entering one costs a penalty stroke and goes back. Press **Add Hazard** in the hole's inspector to add a trigger box in the middle of the hole, already in the list; it is on the Ignore Raycast layer so it never blocks a player's Interact or pickup.

A ball that falls more than the manager's **Kill Depth** (5 m) below its tee is out of bounds, and one still moving after **Stuck Timeout** (20 s) is returned with a penalty.

Every bounds and hazard collider must be a trigger (`collider-not-trigger`, with a Fix). The other penalty is **Reset** on the tee panel, which a player presses to recover a bad lie: it returns the ball to where it last came to rest, for one stroke. **Skip** gives up on the hole ([Course settings](course-settings.md#rules)).

## Starter pieces

The package's pieces are in the Project window under **Packages > VRC Mini Golf > Runtime > Pieces**. Drag them into the hole's **Pieces** object.

| Piece | What it is |
| --- | --- |
| Straight 1 m, Straight 2 m | A straight run of green, 1 m wide inside its walls |
| Corner | A 90° turn: in at its pivot, out of its right side |
| End | Closes the open end of a run of pieces: put one round the tee and one round the cup |
| Ramp | 2 m long, rising 0.5 m (14° overall, steeper in the middle, curved at the foot and top, level for its last 25 cm). Turn it round for a ramp down. The slowest putt that climbs it from a nearby tee is about 4.3 m/s on the default green |
| Hump | 2 m of green with a low hump (about 9 cm high, at most 10° steep); a ball never rests on its top |
| Open Square | A 2 × 2 m green with a 1 m opening on each side. Each side has a **Gate** wall object: turn it on to close that side, off to open it for a T-junction or crossroads |
| Bumper Post | A round post 12 cm across, pivot at its foot; drop it onto any green |
| Bank Wedge | A 45° wooden wedge with 0.5 m legs, pivot at its square corner, for a corner's outside |
| Loop | A loop of 0.3 m radius on a 2 × 2 m square: in along one side of the square, out along the other side, heading the same way. A putt reaching it at about 3.5 m/s rides right round; a slower one falls back |
| Dished Cup | An Open Square whose green dishes down to a cup at its centre: 8° steep from every side, about 0.75 m across and 4 cm deep, with a level floor under the cup. A ball that dies anywhere on the dish's slope rolls on into the cup, even on a slow green (only right at the lip, where the slope curves over into the level green, can a ball stay); a fast one still hops over or lips out as on any green. In at the back; its other gates start on, so it ends a hole as it comes. Its **Cup Spot** marks where the cup goes, and **Snap to surface** puts the hole's cup there |
| Windmill | A **moving piece**, 2 m long: sails turning in front of a house the ball rolls through |
| Slider | A **moving piece**, 2 m long: a block sliding across the green and back |

All of them are 1 m wide inside walls 12 cm high and 6 cm thick, with the green 5 cm above the piece's base. Players walk through walls and bumpers (they are on VRChat's Walkthrough layer) and walk on the green; only the ball bounces off them.

### Lining pieces up

- Each piece's pivot is at the centre of its first join, on its base, and the piece runs along its blue (z) axis from there. Join pieces pivot to join: the next piece's pivot goes where the last one ends.
- Every join sits on a **0.5 m grid**, and heights change only in 0.5 m steps. Set Unity's grid snapping (the Scene view's grid and snap settings) to 0.5 m. A Corner's exit is half a metre off the 1 m lines, so after a Corner either snap to 0.5 m or move pieces in 1 m steps from one already placed.
- Rotate pieces in 90° steps about the vertical axis.
- Joined pieces play as one smooth green: the ball doesn't hop at a join, and two 1 m straights roll the same as one 2 m straight. Leave the pieces' colliders as they are; each green's collider reaches a little under its neighbour on purpose.

Pieces are static and have lightmap UVs, so they bake and batch. To change their look, see [Replacing art](replacing-art.md#pieces-and-surfaces).

### Moving pieces

The Windmill and the Slider each have one part that moves on a fixed cycle, in step for every player and for late joiners, with nothing synced: where the part is depends only on VRChat's server clock.

- **Period:** seconds for one full cycle (a whole turn of the windmill; there and back for the slider). At least 1 s.
- **Phase offset:** where in its cycle the piece is when the server clock starts one, as a fraction of a cycle (0 to 1). Give the pieces on a course different offsets so they don't all move together.

Both are play values, stored in your scene as soon as you place the piece (drag it in, paste or duplicate it), so a package update never retimes your pieces. A piece placed with an earlier version gets the validator warning [`piece-timing-not-kept`](validator-reference.md#piece-timing-not-kept), whose Fix stores them. If you make your own prefab from a Windmill or Slider (a variant, or a hole holding one), set its Period and Phase offset in that prefab before you place it: then they stay in your prefab, and changing them there changes every copy.

A moving part can push a ball, including one at rest: the ball comes to rest somewhere new with no stroke added. A ball pinned for too long falls under the stuck-ball penalty. Nothing ever moves under a ball, so there are no turntables, lifts or moving floors.

## Your own geometry

A hole can mix pieces with your own meshes, or use only your own. How a collider plays depends on its **surface**: the physic material on the collider, kept separate from its art.

- Give every collider the ball can touch one of the package's surfaces, under **Packages > VRC Mini Golf > Runtime > Surfaces**: **Green** for anything the ball rolls on, **Wall** for rails, **Bumper** for bouncier obstacles. A solid collider inside a hole's bounds with no surface gets a warning (`collider-without-surface`): Unity's default material makes rails dead and greens grip.
- How quickly the ball slows is the hole's green speed, not the Green surface's friction. How hard a rail bounces is its surface's **Bounciness**; you can make your own physic material for a rail that bounces more or less.
- Put walls and bumpers on VRChat's **Walkthrough** layer, as the pieces are, so players walk through them instead of standing on them (`wall-blocks-players`, with a Fix).
- The ball rests only on slopes gentle enough to hold it (about 5° at the default green speed); steeper, it rolls back.
- The ball is grounded on whatever surface it touches, so it can roll up a wall or round a loop of your own.
- Keep seams flush. Unlike the pieces, two separate colliders of your own meet edge to edge, and a ball can catch on the join.

Snap the tee and the cup to your geometry with **Snap to surface**.

## Changing a course that players have played

Players' saved rounds and personal bests are kept per course. When you change a course's holes (add, remove or reorder holes, change a par, or move a tee or cup by more than 25 cm), think about whether old scores still fit. If they don't, raise the course's **Layout version** ([Course settings](course-settings.md#layout-version)); the validator reminds you before upload (`layout-changed`).

To copy a course, duplicate it: the validator then gives the copy its own Course ID (`duplicate-course-id`), so players' saves on the two stay apart.
