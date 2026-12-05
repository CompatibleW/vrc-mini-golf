# VRC Mini Golf

Drop-in mini golf for VRChat worlds. Add it to your scene and you have a course you can putt on straight away: any number of courses and holes, each player with their own putter, ball and scores, in sync for up to 80 players. Build holes from ready-made pieces or your own geometry, give your world its own cosmetics, art and sounds, and let the validator catch mistakes before every upload. Players' saved rounds and personal bests come back on their next visit.

Unofficial. Not made by or affiliated with VRChat.

## Quick start

VRC Mini Golf installs through the VRChat Creator Companion (VCC).

1. Open the [listing page](https://compatiblew.github.io/vrc-mini-golf/) and press **Add to VCC**. Or, in the VCC, go to **Settings > Packages > Add Repository** and paste `https://compatiblew.github.io/vrc-mini-golf/index.json`.
2. Open your world project in the VCC and add **VRC Mini Golf**.
3. In Unity, choose **Tools > VRC Mini Golf > Add to Scene**, then press Play: take your putter from the putter rack and putt. The course it adds plays in ClientSim straight away.

It needs Unity 2022.3 and the VRChat Worlds SDK, which the VCC installs with it. For a finished example, import the **Example Course** sample from **Window > Package Manager > VRC Mini Golf > Samples**.

Versions with a hyphen, such as `1.0.0-beta.1`, are pre-releases: the VCC shows them only if you turn on pre-release packages in its settings.

## Docs

The creator docs come with the package (in its `Documentation~` folder), so the copy in your project matches the version you installed; the links here are the latest release's. Start with [Getting started](Packages/io.github.compatiblew.minigolf/Documentation~/getting-started.md); every component's Help (?) button in Unity opens its page.

- [Getting started](Packages/io.github.compatiblew.minigolf/Documentation~/getting-started.md)
- [Building holes](Packages/io.github.compatiblew.minigolf/Documentation~/building-holes.md)
- [Course settings](Packages/io.github.compatiblew.minigolf/Documentation~/course-settings.md)
- [Catalog and cosmetics](Packages/io.github.compatiblew.minigolf/Documentation~/catalog-and-cosmetics.md)
- [Replacing art](Packages/io.github.compatiblew.minigolf/Documentation~/replacing-art.md)
- [Performance budget](Packages/io.github.compatiblew.minigolf/Documentation~/performance-budget.md)
- [Validator reference](Packages/io.github.compatiblew.minigolf/Documentation~/validator-reference.md)
- [Updating](Packages/io.github.compatiblew.minigolf/Documentation~/updating.md)

What changed in each version is in the [CHANGELOG](Packages/io.github.compatiblew.minigolf/CHANGELOG.md). Each version is also a [release](https://github.com/CompatibleW/vrc-mini-golf/releases) here. Within 1.x, an update never breaks your courses or your players' saves.

## Platforms

PC VR, PC desktop, Quest and Android, and iOS, all in the same world. Each player putts with the input they have: a VR swing, desktop hold-to-charge, or the on-screen Putt panel on a phone or tablet, with an Easier putting option for anyone who finds the swing hard. The prefab's own parts stay within a published [performance budget](Packages/io.github.compatiblew.minigolf/Documentation~/performance-budget.md) on a Quest 2 with 80 players.

## Issues

Report bugs and ask for features in [Issues](https://github.com/CompatibleW/vrc-mini-golf/issues). This repository is published automatically from the project's own source with each release, so pull requests aren't merged here; good ones are copied across by hand.

## License

[MIT](LICENSE). Copyright (c) 2026 CompatibleW.
