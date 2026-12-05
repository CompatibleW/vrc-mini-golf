# Getting started

VRC Mini Golf puts mini golf in your VRChat world: any number of courses, each player with their own putter, ball and scores, on PC VR, PC desktop, Quest and Android, and iOS. This page takes you from an empty project to a course you can putt on in ClientSim.

These docs come with the package, in its `Documentation~` folder, so the copy in your project matches the version you installed. The Help (?) buttons in Unity and the links in the Package Manager open the online copy, which is the latest release's. The pages:

- **Getting started** (this page)
- [Building holes](building-holes.md): holes, the tee and cup, bounds and hazards, starter pieces, surfaces
- [Course settings](course-settings.md): the world's rules, each course's and each hole's settings, the defaults players start with
- [Catalog and cosmetics](catalog-and-cosmetics.md): the colours, patterns, trails and putter heads players pick from
- [Replacing art](replacing-art.md): your own look for the putter, ball, cup, flag, panels and sounds, without changing how anything plays
- [Performance budget](performance-budget.md): what the prefab costs on a Quest 2 with 80 players
- [Validator reference](validator-reference.md): every validator message, what it means and how to fix it
- [Updating](updating.md): what a 1.x update keeps and what it changes

## Install

VRC Mini Golf installs through the VRChat Creator Companion (VCC).

1. Add the listing: open https://compatiblew.github.io/vrc-mini-golf/ and press **Add to VCC**, or in the VCC go to **Settings > Packages > Add Repository** and paste `https://compatiblew.github.io/vrc-mini-golf/index.json`.
2. Open your world project in the VCC (Unity 2022.3, VRChat Worlds SDK) and add **VRC Mini Golf**.

Versions with a hyphen, such as `1.0.0-beta.1`, are pre-releases: the VCC lists them only when pre-release packages are turned on in its settings.

## Add to Scene

In Unity, choose **Tools > VRC Mini Golf > Add to Scene**.

The first time, a confirmation says what it adds. In a project that isn't set up yet it also lists the project-wide changes it makes: a `MiniGolfBall` layer for the balls, the collision matrix (balls never hit players, pickups, UI or each other, and do hit VRChat's Walkthrough layer, where walls and bumpers are), and the Udon programs for the package's scripts. Press **Add to Scene**, or **Add and open Getting started** to come back to this page.

In an empty scene you get:

- **Mini Golf**: the golf manager, which holds the world's settings ([Course settings](course-settings.md)), with the world's **Catalog** ([Catalog and cosmetics](catalog-and-cosmetics.md)) and **Sound Set** ([Replacing art](replacing-art.md#sounds)) inside it.
- **Course 1** inside Mini Golf: a **Start Station** with its putter rack, a **Scoreboard**, and **Hole 1**, a placeholder hole of starter pieces with its tee, cup, flag, bounds and tee panel.
- **Player Kit**: the template VRChat copies for every player (their putter, ball and round). Leave it where it is; players never see the template itself.
- **VRCWorld** and **Ground**, only if the scene had no VRChat world descriptor yet.

Everything but the golf manager itself (and the ground) is an instance of the package's prefabs, so your changes are prefab overrides and package updates reach the rest ([Updating](updating.md)). The golf manager's settings are all stored in your scene.

Running **Add to Scene** again in a scene that has a golf manager adds only another course, beside the others, without asking (unless the project still needs one of the changes above). A world can have as many courses as you like.

## Play it in ClientSim

Press Play. Walk to the start station and take your putter from the putter rack: that starts a round on that course, and your ball appears on the first tee.

- **VR:** aim the putter face, hold the trigger to lock the line (angle lock), then swing; the swing sets only the power.
- **Desktop:** look at the ball, hold Use to charge, release to putt.
- **Phone or tablet:** the on-screen Putt panel appears while you hold your putter with your ball at rest within reach: aim by looking, set the power slider, press **Putt**.

The start station's **How to play** button shows the controls for whatever input the player is using. Sink the ball and the scoreboard shows your score.

## Make it yours

1. **Build holes.** Delete the placeholder pieces and build your own with the starter pieces or your own geometry, then add holes with **Add Hole** on the course. See [Building holes](building-holes.md).
2. **Set the rules.** Par, green speed and cup forgiveness per hole, max strokes and skips for the world. See [Course settings](course-settings.md).
3. **Edit the catalog.** See [Catalog and cosmetics](catalog-and-cosmetics.md).
4. **Change the look and sounds.** See [Replacing art](replacing-art.md).
5. **Upload.** The validator runs before every VRChat build or upload. Errors block it, warnings don't, and most problems have a one-click **Fix**. (One warning, a course changed without its layout version raised, asks once more when the upload starts.) Run it any time from **Tools > VRC Mini Golf > Validate Scene** or the golf manager's **Validate** button. Each message has a short name, such as `collider-without-surface`, with its entry in the [Validator reference](validator-reference.md).

In-world text shows only your course and hole names, never the product name. Each start station has a small credit line at the bottom; to remove it, turn off or delete the station's **Credit** object.

## The Example course

The package comes with a finished six-hole course built only from starter pieces: every piece, both moving pieces, holes with their own par, green speed and cup forgiveness, and a small catalog. To bring it into your project:

1. Open **Window > Package Manager**, select **VRC Mini Golf**, open **Samples** and press **Import** next to **Example Course**. It goes into `Assets/Samples/VRC Mini Golf/<version>/Example Course/`.
2. Open `Example Course.unity` from there and press Play.
3. If it is the first VRC Mini Golf scene in your project, choose **Tools > VRC Mini Golf > Validate Scene** and press **Fix** on `project-not-set-up`: it makes the same project-wide changes Add to Scene makes. If `ball-wrong-layer` shows next, press its **Fix** too.

The sample's README lists what each hole shows. It passes the validator with no warnings and stays within the [per-course budget](performance-budget.md).

## Supported platforms

PC VR, PC desktop, Quest and Android, and iOS, in the same world. Each player putts with the input they have: a VR swing (angle lock or free swing), desktop hold-to-charge, or the touch Putt panel. **Easier putting**, a player setting on by default only for touch, gives VR players a Putt panel beside the ball and desktop players **Click charge** (one click locks the aim and starts the meter, a second putts).

There is no public scripting (Udon) API: the package's scripts may change between versions. Build on the prefabs, settings and art described in these docs.

VRC Mini Golf is MIT-licensed and unofficial: not made by or affiliated with VRChat.
