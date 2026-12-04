# Changelog

All notable changes to VRC Mini Golf are listed here. Versions follow [Semantic Versioning](https://semver.org/): within 1.x, updates never break a creator's courses or players' saves (ADR 0009).

## [1.0.0-beta.1] - 2026-12-04

First public pre-release, to prove the release pipeline and the VCC listing. Features still planned for 1.0 are listed under "Not in this beta yet".

### Added

- **Prefabs and Add to Scene.** Real prefabs: Course, Hole, Player Kit, Start Station with putter rack, Scoreboard, Tee Panel. **Tools > VRC Mini Golf > Add to Scene** sets up the project and places a playable course built from starter pieces. The course inspector has **Add Hole**; the hole inspector has **Add Hazard** and **Snap to surface**.
- **Starter pieces and surfaces.** Straights, corner, end, ramp, hump, open square, bumper post and bank wedge on a 1 m grid, plus Green, Wall and Bumper surfaces.
- **Validator.** Run it from the menu or the manager. It also runs before every VRChat build or upload: errors block, and many issues have a one-click Fix. It warns when a course's holes changed since its last upload but its layout version wasn't raised.
- **Saved rounds and personal bests per course,** keyed by a permanent hidden Course ID, so renaming a course keeps them. The round is saved at each putt and once the ball is at rest, so leaving and rejoining resumes exactly where you were. Raising a course's layout version resets its saved round and best.
- **Abandoned rounds.** A round left for 10 minutes, or left by starting another course, is put away and stays resumable.
- **Putter rack.** Take the putter from a course's rack to start or resume a round there. During a round, a dropped putter stands beside your ball. It goes back to the rack when the round ends.
- **Player settings** on the start station (angle lock, aim guide, putter length and head size), saved between visits.
- **Per-hole green speed and cup forgiveness,** each defaulting to the world's value.

### Changed

- Renamed to VRC Mini Golf and licensed under MIT.
- Ball physics run in one tested step. A regulation-size ball (42.7 mm) and the 108 mm cup: a ball that stops over the hole drops in, and fast balls curl around or hop over the rim instead of being knocked away.
- The putter sits head-down in either hand.

### Not in this beta yet

Sounds and haptics, cosmetics, the touch Putt panel and Easier putting, Fit, moving pieces and the loop, the Example course sample, creator docs, and the published performance budget.
