# Updating

VRC Mini Golf follows [Semantic Versioning](https://semver.org/) with one promise for every 1.x version: **an update never breaks your courses or your players' saves.** Patch versions (1.0.1) only fix, minor versions (1.1.0) only add, and anything that would break waits for 2.0, which will come with an upgrade guide.

"Breaking" means any of these: after updating you must do something by hand, you lose an override or a reference, a course plays or looks different, or players lose saved rounds or personal bests.

## How to update

1. Read the [CHANGELOG](../CHANGELOG.md) for every version between yours and the new one (the VCC and the Package Manager link to it). It says what each version adds or fixes, and anything you may want to do.
2. Back up your project, or commit it to version control.
3. In the VCC, open your project and update **VRC Mini Golf**. The VCC can jump straight to any version; skipping versions is fine.
4. Open your scene and run **Tools > VRC Mini Golf > Validate Scene**. Read any new warnings: a change an update brings to your scene is offered here, never made for you (see below).
5. Build & Test, then upload.

Versions with a hyphen, such as `1.1.0-beta.1`, are pre-releases, listed only when pre-release packages are on in the VCC's settings.

## What never changes within 1.x

- The package ID (`io.github.compatiblew.minigolf`), the `MiniGolfBall` layer, the assembly definitions and namespaces, and the menu paths (**Tools > VRC Mini Golf > …**).
- The GUIDs of every script, prefab, piece and asset, and the objects inside the prefabs, so your prefab instances, overrides and references keep working.
- The names of every serialized field. A field that is renamed still reads its old name; a removed one stays until 2.0.
- Your **Course IDs**, **layout versions** and **Cosmetic IDs**. An update never rewrites them.
- The validator's stable names.

## What an update changes, and what it doesn't

**Play values stay as they are in your world.** Par, green speed, cup forgiveness, cup radius and layout version on each hole and course, the period and phase offset of each moving piece, the ball's radius, the putter's face width, the default putter size, angle lock and aim guide on your Player Kit, and every setting on the golf manager are stored in your scene. If a new version changes a default, only courses and holes you create after updating get it.

**Fixes reach your world.** A fix that restores intended behaviour, in a script or in the package's prefabs, reaches your courses through your prefab instances. What you overrode stays overridden.

**Art changes only to fix a defect.** The starter art (pieces, putter, ball, panels, sounds) doesn't get a new look in a 1.x update; new looks come as new pieces or new catalog entries beside the old ones.

**Your catalog is yours.** New starter cosmetics never appear in it by themselves: the catalog's **Add new starter cosmetics** button says how many are new, and adds them when you press it. Entries you removed never come back. See [Catalog and cosmetics](catalog-and-cosmetics.md#add-new-starter-cosmetics).

**Players' saves move forward.** Saved rounds, personal bests, settings and cosmetic choices are stored in a format that only ever grows. A newer version reads every older save and moves it forward. An instance still running an older upload of your world never overwrites a save made by a newer one, and offers no resume for it; a personal best set in that older instance is lost. Players keep their saves across your uploads unless you raise a course's layout version.

## Scene changes an update needs

An update never edits your scene when it is imported. When a new version needs something in your scene, the validator offers it as a **Fix**, as a warning that never blocks your upload, and your courses keep working as before until you press it. These come from 1.0's own additions, for worlds built on an earlier version:

| Warning | What the Fix does |
| --- | --- |
| [`no-catalog`](validator-reference.md#no-catalog) | adds the world's catalog with the starter set |
| [`no-sound-set`](validator-reference.md#no-sound-set) | adds the starter sound set |
| [`wall-blocks-players`](validator-reference.md#wall-blocks-players) | moves a wall or bumper players collide with to VRChat's Walkthrough layer |
| [`ball-misses-walls`](validator-reference.md#ball-misses-walls) | makes balls collide with the Walkthrough layer |
| [`hole-without-flag`](validator-reference.md#hole-without-flag) | sets a hole's Flag, so its flag fades out near the cup (holes placed from the prefab get it with the update) |
| [`ball-radius-mismatch`](validator-reference.md#ball-radius-mismatch) | sets the ball's Radius to the size of the ball players see, should an update change the ball |
| [`piece-timing-not-kept`](validator-reference.md#piece-timing-not-kept) | keeps a windmill's or slider's Period and Phase offset in your scene, as they are now |

Each version's CHANGELOG entry says which new warnings it brings.

## The ball's size

The ball's play radius (the ball's **Radius**) is a play value, so it stays in your scene, while the ball's visible size and collider come from the Player Kit prefab. If the two ever disagree (an update changes the ball, or you resize it), the validator warns with [`ball-radius-mismatch`](validator-reference.md#ball-radius-mismatch), whose Fix sets the Radius to the ball's size. See [Replacing art](replacing-art.md#the-ball).

## Unity and the VRChat SDK

The package asks for a range of the VRChat Worlds SDK (`com.vrchat.worlds`) and installs with it through the VCC. Raising the lowest SDK version it needs is a minor version change, never a patch.

There is no public scripting (Udon) API: the package's scripts can change in any version. Build on the prefabs, settings, art and validator these docs describe, which the 1.x promise covers.
