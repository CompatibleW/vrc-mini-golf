# Validator reference

The **validator** checks your scene's mini golf setup. It runs:

- before every VRChat build or upload (Build & Test included),
- from **Tools > VRC Mini Golf > Validate Scene**,
- from the **Validate** button on the golf manager.

Each message has a **severity**, a short stable **name** (the headings below), what is wrong and what to do, and the object at fault (**Select** picks it). In the validator window, click a name to open its entry here.

- An **error** blocks the build or upload. Before a build, a dialog offers to fix every error that has a Fix; the rest you fix yourself, then build again.
- A **warning** never blocks. Read it and decide. (`layout-changed` also asks once more when the upload starts, where you can cancel it.)
- **Fix** appears when a problem has exactly one right answer; press it to apply that answer (one undo step). **Fix all errors** in the window applies every error's Fix at once. Problems with more than one right answer (which object to keep, which surface a collider needs) have no Fix.

Names never change, so an entry here always matches the message it names.

## The project and the manager

### `no-manager`

**Error.** The scene has mini golf objects but no golf manager (the **Mini Golf** object with a GolfManager), which every course, kit and panel needs.

**Fix** (when the scene has courses): adds a golf manager, with the Player Kit template (the one already in the scene, or a new one), the catalog and the sound set. With no courses, delete the stray mini golf objects, or use **Tools > VRC Mini Golf > Add to Scene** to add a working course.

### `more-than-one-manager`

**Error.** The scene has more than one golf manager. A world has one; it holds every course. Delete all but one, moving any courses you want to keep under it first. No Fix: which to keep is your call.

### `project-not-set-up`

**Error.** The project lacks something VRC Mini Golf needs: the `MiniGolfBall` layer, the collision matrix for it (balls never hit players, pickups, UI or each other), or the Udon programs for the package's scripts. The message lists what's missing. This is what you see after opening the [Example course](getting-started.md#the-example-course) or a scene from another project in a project where Add to Scene has never run.

**Fix:** makes the same project-wide changes Add to Scene makes. If `ball-wrong-layer` shows next, press its Fix too.

### `ball-misses-walls`

**Warning.** The project's collision matrix lets balls pass through VRChat's Walkthrough layer, where the starter pieces' walls and bumpers are (so players walk through them), so balls go through walls. A project set up before walls moved to that layer gets this.

**Fix:** makes balls collide with the Walkthrough layer.

## The Player Kit

### `no-kit-template`

**Error.** The golf manager has no **Kit Template**: no player would get a putter or ball.

**Fix** (when the scene has no Player Kit, or exactly one): sets the one in the scene, or adds one from the package's prefab. With several Player Kits there is no Fix: keep one and set it as the manager's Kit Template.

### `kit-not-player-object`

**Error.** The Player Kit has no **VRCPlayerObject** component, so VRChat won't give each player their own copy.

**Fix:** adds it.

### `kit-without-ball`

**Error.** The Player Kit's **Ball** is empty.

**Fix** (when the kit has exactly one ball inside it): sets it. Otherwise set the kit's Ball to the GolfBall inside the kit.

### `ball-wrong-layer`

**Error.** The kit's ball isn't on the `MiniGolfBall` layer, so it could hit players and pickups. Common after bringing a scene from another project, where the layer has a different number.

**Fix:** moves the ball to the `MiniGolfBall` layer.

### `ball-radius-mismatch`

**Warning.** The ball's **Radius**, its size in the physics, doesn't match its **Sphere Collider** at world scale, the ball players see and that PhysX moves. The ball then drops into the cup, comes to rest and finds the ground as a ball of the wrong size. The Radius is a play value kept in your scene, while the collider comes from the Player Kit prefab, so this shows up when an update changes the ball's size, or when you scale the ball or its kit. Until you press Fix, the course plays as it did.

**Fix:** sets the Radius to the collider's radius at world scale (0.02135 m for the regulation 42.7 mm ball). If the collider is the wrong one instead, resize the ball, then validate again.

### `kit-without-putter`

**Error.** The Player Kit's **Putter** is empty.

**Fix** (when the kit has exactly one putter inside it): sets it. Otherwise set the kit's Putter to the GolfPutter inside the kit.

### `putter-outside-kit`

**Error.** The kit's putter isn't inside the Player Kit, so players won't each get their own. Move it back inside the kit, or set the kit's Putter to the one inside it. No Fix.

### `putter-not-synced`

**Warning.** The putter has no **VRCObjectSync**, so other players won't see it move.

**Fix:** adds it.

### `putter-without-face`

**Error.** The putter's **Face** (its face marker) is empty, so it can't putt. Set it to the transform at the centre of the putter's face, pointing the way a straight putt goes (the Player Kit prefab's **Putter > Head > Face**). No Fix.

### `kit-wrong-manager`

**Error.** The Player Kit's **Manager** isn't the scene's golf manager.

**Fix:** links it.

### `kit-over-budget`

**Warning.** What every player sees of a kit during a round (its ball, putter and status label) costs more than the kit budget of 3 draw calls and 2,000 triangles, counted one draw call per material. With 80 players that can slow the world on Quest. Use fewer materials or lighter meshes in the kit's art. No Fix. See [Performance budget](performance-budget.md).

## Courses

### `no-courses`

**Error.** There is a golf manager but no course. Add one with **Tools > VRC Mini Golf > Add to Scene**, or delete the golf manager. No Fix.

### `stale-lists`

**Error.** The golf manager's list of courses, or a course's list of holes, is out of step with the Hierarchy. The lists are normally kept in step for you on every change and before every build, so you rarely see this.

**Fix:** brings every list up to date.

### `course-without-id`

**Error.** A course has no Course ID, so players' saved rounds and personal bests on it can't be kept. Courses normally get one when they are created or first shown.

**Fix:** gives it a Course ID.

### `duplicate-course-id`

**Error.** Two courses have the same Course ID, because one was copied from the other, so they would share players' saved rounds and personal bests.

**Fix:** gives the lower of the two in the Hierarchy (taken as the copy) a new Course ID. If the upper one is the copy, press **This Is the Copy: Give It a New Course ID** in its inspector instead. Players' saves stay with the other one.

### `layout-version-below-1`

**Error.** A course's **Layout Version** is below 1.

**Fix:** sets it to 1.

### `layout-changed`

**Warning.** The course's holes have changed since its last upload to this world (a hole added, removed or reordered, a par changed, or a tee or cup moved more than 25 cm), and its layout version wasn't raised, so players keep their saved rounds and personal bests on it. The message says what changed.
If those scores no longer fit the holes, raise the layout version, which resets them when you upload. **Fix:** raises it by one. If they still fit, upload as it is. When the upload starts, a dialog asks the same question: **Upload as it is**, or **Cancel upload** to raise the layout version and build again. See [Course settings](course-settings.md#layout-version).

### `course-without-putter-rack`

**Error.** A course's **Putter Rack** is empty, so putters have nowhere to rest between rounds and there's no rack to start a round from. Set it to the **Putter Rack** inside the course's start station (add a Start Station from the package's prefabs if it has none). No Fix.

### `course-without-holes`

**Error.** A course has no holes. Press **Add Hole** in its inspector, or delete the course. No Fix.

## Holes

### `par-below-1`

**Error.** A hole's **Par** is below 1. Set it to at least 1. No Fix.

### `hole-without-tee`

**Error.** A hole's **Tee** is empty. Set it to the marker where the ball starts (the Hole prefab's **Tee**). No Fix.

### `hole-without-cup`

**Error.** A hole's **Cup** is empty. Set it to the marker at the centre of the cup (the Hole prefab's **Cup**). No Fix.

### `hole-without-flag`

**Warning.** The cup has flag art (objects with "flag" in their name) but the hole's **Flag** is empty, so the flag never fades out when a player's ball is near the cup. A hole built by hand, or unpacked from an older Hole prefab, gets this.

**Fix** (when one object on the cup holds all the flag art): sets the hole's Flag to it, and its **Flag Fade Material** to the package's **Flag Fade** material if it has none. Otherwise put all of the flag's art (pole and flag) under one object on the cup, and set the hole's Flag to it. See [Replacing art](replacing-art.md#the-cup-flag-and-tee).

### `flag-art-outside-flag`

**Warning.** The hole's **Flag** is set, but there is flag art on the cup beside it (often art added before the Flag object existed), so that art doesn't fade out when a player's ball is near the cup. Move it under the Flag. No Fix.

### `no-surface-under-tee`

**Error.** There's no ground under the tee. Move the tee onto the hole's green, then press **Snap to surface**. No Fix.

### `tee-above-surface`

**Warning.** The tee floats more than 3 cm above the surface under it.

**Fix:** drops it onto the surface (as **Snap to surface** does).

### `no-surface-under-cup`

**Error.** There's no green under the cup, so the ball can't reach it. Move the cup onto the hole's green, then press **Snap to surface**. No Fix.

### `cup-above-surface`

**Warning.** The cup sits more than 3 cm above the green, so balls roll under it.

**Fix:** drops it onto the surface.

### `empty-bounds-slot`

**Error.** The hole's **Bounds** list has an empty slot.

**Fix:** removes the empty slots.

### `collider-not-trigger`

**Error.** A bounds or hazard collider isn't a trigger, so the ball would bounce off it instead of passing through.

**Fix:** makes it a trigger.

### `tee-out-of-bounds`

**Error.** The tee is outside every one of the hole's bounds colliders, so every putt is out of bounds. Move the tee, or grow the bounds to cover it. No Fix.

### `cup-out-of-bounds`

**Error.** The cup is outside the hole's bounds, so the ball goes out of bounds before it can drop. Move the cup, or grow the bounds to cover it. No Fix.

### `collider-without-surface`

**Warning.** A solid collider inside a hole's bounds has no surface (physic material), so the ball plays off it with Unity's default material: rails go dead and greens grip too hard. Set its **Material** to the package's **Green**, **Wall** or **Bumper** surface (`Runtime/Surfaces`), or to your own physic material. No Fix: which surface is right is your call. See [Building holes](building-holes.md#your-own-geometry).

### `wall-blocks-players`

**Warning.** A collider with the Wall or Bumper surface inside a hole is on a layer players collide with, so they bump into it and can end up standing on it. Usually your own geometry, or an unpacked piece.

**Fix:** moves it to VRChat's Walkthrough layer: players walk through it, and the ball still bounces off it the same.

### `piece-timing-not-kept`

**Warning.** A Windmill or Slider reads its **Period** or **Phase offset** from the package's piece prefab rather than from your scene. They are play values, so they belong in your scene: a later version that changed the prefab's timing would otherwise retime this piece. A piece you place (dragged in, pasted or duplicated, or placed by the package's tools) keeps its timing in the scene by itself, so this shows up on pieces placed with an earlier version, after you revert a piece's Period or Phase offset to the prefab's, or on pieces an editor script of your own adds. Until you press Fix, the piece moves as it always has. Timing set in a prefab of your own (a variant of the Windmill, say) is yours and never warns.

**Fix:** keeps the piece's Period and Phase offset as they are now in your scene. Nothing about how it moves changes. See [Building holes](building-holes.md#moving-pieces).

## Panels and scoreboards

### `panel-without-manager`

**Error.** A start station or tee panel has no golf manager.

**Fix:** links it to the manager.

### `scoreboard-without-manager`

**Error.** A scoreboard has no golf manager.

**Fix:** links it to the manager.

### `scoreboard-without-course`

**Error.** A scoreboard's **Course** is empty, so it doesn't know whose scores to show.

**Fix** (when the scoreboard is inside a course): links it to that course. Otherwise set its Course to the course it shows.

### `scoreboard-without-text`

**Error.** A scoreboard's **Table** is empty: it has no text to write the scores into.

**Fix** (when the scoreboard has exactly one TextMeshPro inside it): sets it. Otherwise set its Table to a TextMeshPro.

## The catalog

### `no-catalog`

**Warning.** The golf manager has no **Catalog**, so players only get the default look. A world made before the catalog existed gets this.

**Fix** (when the scene has no catalog, or exactly one): sets the one in the scene, or adds one from the package's prefab with the starter set. With several catalogs there is no Fix: keep one and set it as the manager's Catalog. See [Catalog and cosmetics](catalog-and-cosmetics.md).

### `more-than-one-catalog`

**Warning.** A catalog in the scene isn't the one the golf manager uses, so nothing in it is offered to players. A world has one catalog. Delete it, or move its entries into the manager's. No Fix.

### `cosmetic-default-not-first`

**Error.** A slot of the catalog doesn't start with its default (Automatic colour, Plain pattern, No trail, the standard head), which every player falls back to.

**Fix:** puts the default back first.

### `cosmetic-without-id`

**Error.** A catalog entry has no Cosmetic ID, so players' choice of it can't be saved. Usually an entry added by editing the catalog's arrays instead of with **Add Entry**.

**Fix:** gives it a Cosmetic ID.

### `duplicate-cosmetic-id`

**Error.** Two entries in a slot have the same Cosmetic ID (one was copied from the other), so players who pick one get the other.

**Fix:** gives the later one a new Cosmetic ID.

### `cosmetic-without-art`

**Error.** A pattern, trail or putter head entry has no art, so it would look like the default. Give it its art, or remove the entry. No Fix.

### `cosmetic-not-mobile-safe`

**Warning.** A cosmetic's art may not show on Quest or phones: a texture in it is imported for Android or iOS in a format phones can't read (such as DXT or BC7), or one of its materials has a broken shader. Change the texture's Android and iOS import settings (ASTC or ETC2), or fix the shader. No Fix.

### `cosmetic-with-colliders`

**Warning.** A trail's or putter head's art has a collider, so it could move the ball or get in the putter's way. Cosmetics are only art: remove the colliders from it. No Fix.

### `putter-head-not-on-face`

**Warning.** A putter head's art (a catalog head, or the putter's own standard head) isn't lined up to the putter's face marker: its face is in front of or behind the marker by more than 3 mm, or the marker is off the end of its face or above or below it. The putter strikes from the face marker whatever the art, so the ball would seem to be struck by thin air or from inside the head. Move the art so its face passes through the face marker, with its origin where the shaft ends (the putter's Head). No Fix. See [Catalog and cosmetics](catalog-and-cosmetics.md#putter-heads).

### `cosmetic-over-budget`

**Warning.** A catalog putter head takes the kit of every player who picks it over the kit budget of 3 draw calls and 2,000 triangles. Give its art fewer materials (one draw call per material; the package's **Solid Colours** fits) or a lighter mesh. No Fix.

### `trail-over-allowance`

**Warning.** A catalog trail can draw more than the trail allowance of 1 draw call and 200 triangles behind each ball. Use one TrailRenderer with one material, and a shorter **Time** or a longer **Min Vertex Distance**. No Fix.

## Sound

### `no-sound-set`

**Warning.** The golf manager has no **Sound Set**, so the game is silent (except on a course with its own). A world made before sounds gets this.

**Fix:** adds the starter Sound Set from the package's prefab. To keep the world silent on purpose, leave it: the warning never blocks.
