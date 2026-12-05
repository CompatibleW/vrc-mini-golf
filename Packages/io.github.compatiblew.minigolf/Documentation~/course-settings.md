# Course settings

Settings live in three places: the **golf manager** for the whole world, each **course**, and each **hole**. A hole's green speed and cup forgiveness default to the world's value. The **Player Kit** template holds the settings every player starts with. Every field also has a tooltip in the inspector.

Play values (what changes how the game plays) are stored in your scene, not read from the package's prefabs, so a package update never changes how your courses play. See [Updating](updating.md).

## World settings

Select **Mini Golf** (the golf manager). Its inspector also has a **Validate** button that runs the [validator](validator-reference.md).

### Rules

| Setting | Default | What it does |
| --- | --- | --- |
| Max Strokes Per Hole | 10 | A hole ends at this many strokes and is scored as this number. Reaching it plays the penalty sound and moves on. |
| Sink Advance Delay | 2 s | Seconds between sinking a putt and moving to the next tee. |
| Skip Scores Max | on | On: a **skip** scores max strokes (competitive). Off: a skipped hole is left blank, a **blank skip** (casual). A round with a blank skip can't set a personal best. |

Scoring: a **stroke** is a putt or a penalty (out of bounds, a hazard, a stuck ball, or Reset on the tee panel). A hole ends when the ball drops, at max strokes, or on a skip. A **complete round** has every hole finished; an **eligible round** is a complete round with no blank skips, and only an eligible round can set a player's **personal best**.

A round left without a stroke for 10 minutes, or left by starting a round on another course, is an **abandoned round**: the ball leaves the course and the putter goes back to its rack, and the player can resume it later from that course's putter rack. Each player has at most one **saved round** per course, kept between visits.

### Cosmetics and sound

| Setting | Default | What it does |
| --- | --- | --- |
| Catalog | the Catalog | The world's catalog. See [Catalog and cosmetics](catalog-and-cosmetics.md). |
| Allow Trails | on | Off turns the catalog's trail slot off: no ball draws a trail and the cosmetics page leaves the slot out. Players' saved trail choices are kept. |
| Sound Set | the Sound Set | The world's sounds. Empty: silent, unless a course has its own. See [Replacing art](replacing-art.md#sounds). |
| Master Volume | 1 | How loud the whole game plays, 0 to 1. Each player can turn it down further. |

### Putting

| Setting | Default | What it does |
| --- | --- | --- |
| Power Multiplier | 1.5 | VR: ball speed is the putter face's speed times this. |
| Max Ball Speed | 8 m/s | VR: the hardest possible putt. |
| Min Hit Speed | 0.08 m/s | VR: slower swings are ignored. |
| Hit Cooldown | 0.5 s | After a stroke, how long before another can count. |
| Speed Window | 0.1 s | VR: the putter's speed is averaged over this long, so frame rate doesn't change power. |
| Free Swing Face Weight | 0.7 | Free swing only: 1 sends the ball where the face points, 0 where the swing goes. |
| Desktop Charge Time | 1.2 s | Desktop: time for the power meter to fill. |
| Desktop Max Ball Speed | 6.5 m/s | Desktop, Click charge and the Putt panel: ball speed at full power. |
| Desktop Reach | 3 m | Desktop and touch: how close a player must be to their ball to putt, and for the Putt panel to show. |

### Ball

| Setting | Default | What it does |
| --- | --- | --- |
| Rolling Deceleration | 0.6 m/s² | The world's **green speed**, for every hole that uses the world value: how quickly a rolling ball slows. 0.46 is fast, 0.85 slow. The ball rests on slopes up to about 5° at 0.6. |
| Stop Speed, Stop Time | 0.02 m/s, 0.15 s | A ball slower than Stop Speed for Stop Time is at rest. |
| Stuck Timeout | 20 s | A ball still moving after this long is returned with a penalty (a stuck ball). |
| Kill Depth | 5 m | A ball this far below its tee is out of bounds. |
| Capture Forgiveness | 1.1 | The world's **cup forgiveness**: how much faster than a real ball a ball may cross the cup and still drop in. 1 is physical (about 1.3 m/s through the centre, much less near the rim); higher is kinder. |
| Lip Out From | 0.6 | A ball too fast to drop that crosses further off-centre than this share of the cup's radius curls around the rim (a lip-out, with its sound); nearer the middle it hops over. Only names the event. |
| Default Wall Restitution | 0.7 | Bounciness when the ball hits a collider with no surface, such as your own geometry before you give it one. A surface's own bounciness wins: the shipped Wall 0.65 and Bumper 0.75 (the Green is ground, so the ball never bounces off it). |
| Wall Tangent Keep | 0.69 | Sideways speed a ball keeps off a wall. |
| Default Wall Friction | 0.25 | Friction for glancing hits off a wall whose collider has no surface. |

These ball values are tuned together; change them only to make a world deliberately different.

### Replay distance and other players' balls

| Setting | Default | What it does |
| --- | --- | --- |
| Replay Distance | 25 m | Another player's putt is replayed with physics only when their ball is this close to you; farther away it skips the roll and appears where it comes to rest. Your own ball always rolls. Raise it in a world with long sightlines (a balcony over the course); lower it to save frame rate. 0 replays nobody else's. |

Each putt is sent once (its start, its launch and when it was struck), and every other player's game replays it. A replay catches up with the moment the putt was struck, so a remote ball meets the windmill and slider where it did for its owner. Where the owner's ball stops (its **rest spot**) is always the final word.

### Flag

| Setting | Default | What it does |
| --- | --- | --- |
| Flag Hide Distance | 1.5 m | On each player's own screen, a hole's flag fades out while their own ball is this close to its cup, so it doesn't block the last putt, and fades back in when the ball leaves or the hole is finished. Other players' balls never hide it. 0: flags never hide. |

### Putter size and aim guide

| Setting | Default | What it does |
| --- | --- | --- |
| Length Per Eye Height | 0.5 | **Auto** putter length: the avatar's eye height times this. A player's **Fit** replaces it with their own share of their eye height; both follow the avatar's size. |
| Min Length, Max Length | 0.1 m, 2 m | The shortest and longest putter a player can have (Auto, Fit, Longer or Shorter). |
| Min Head Scale, Max Head Scale | 0.75, 1.5 | The smallest and largest putter head a player can set. |
| Allow Aim Guide | on | Off: nobody in this world sees the aim guide. |
| Aim Guide Length | 1.2 m | The aim guide's full length. With a power meter or a Putt panel slider it shows the power, reaching this at full power. |

## Each course

Select the course (for example **Course 1**).

| Setting | Default | What it does |
| --- | --- | --- |
| Course Name | Course N | Shown on the start station and scoreboard. Renaming keeps players' saved rounds and personal bests. |
| Holes | | The course's holes, kept in step with the Hierarchy for you ([Building holes](building-holes.md#how-a-course-is-laid-out)). |
| Putter Rack | the start station's | Where players' putters rest between rounds; taking one from it starts or resumes a round on this course. |
| Layout Version | 1 | See [Layout version](#layout-version). |
| Sound Set | empty | This course's own sounds, used instead of the world's (say, for an ice course). Empty: the world's. |
| Sound Falloff | 10 m | How far this course's ball sounds carry: they fade to nothing at this distance from the ball. |

The inspector's **Add Hole** button adds a hole ([Building holes](building-holes.md#add-hole)).

### Course ID

Each course has a permanent, hidden **Course ID**, given when the course is created. Players' saved rounds and personal bests are kept under it, so renaming the course or moving it in the Hierarchy keeps them. It is never shown or edited.

A duplicated course starts with the same Course ID as the original. The validator catches it (`duplicate-course-id`) and its Fix gives the lower one in the Hierarchy a new ID. If the copy is the upper one, open its inspector and press **This Is the Copy: Give It a New Course ID** instead.

### Layout version

A number you raise when a course's holes change enough that old saved rounds and personal bests no longer fit. When the world is next uploaded, every player's saved round and personal best on that course are reset. Never lower it.

Nothing raises it for you. At each upload the editor keeps a record of each course's layout (its holes in order, their pars, and where each tee and cup is, in the course's own space) in your project's `ProjectSettings` folder; it never goes into the world. Before the next upload, if a course has changed since (a hole added, removed or moved in the order, a par changed, a tee or cup moved more than 25 cm) and its layout version wasn't raised, the validator warns (`layout-changed`). Its Fix raises the layout version by one. If the old scores still fit (you only fixed a wall, say), upload as it is: the warning never blocks a build.

The question comes once more when the upload starts: a **raise the layout version?** dialog lists the changed courses. **Upload as it is** carries on; **Cancel upload** stops it, so you can raise the layout version and build again (the build already holds the layout version).

## Each hole

Select the hole. Its inspector has **Add Hazard** and **Snap to surface** ([Building holes](building-holes.md)).

| Setting | Default | What it does |
| --- | --- | --- |
| Hole Name | empty | Optional, shown under the hole's number on its tee panel. |
| Par | 3 | The number of strokes the hole is expected to take. At least 1. |
| Tee, Cup | the hole's | Where the ball starts, and the centre of the cup level with the green. |
| Cup Radius | 0.054 m | A regulation 108 mm cup. |
| Use World Green Speed, Green Speed | on, 0.6 | Off: this hole uses its own **green speed** (m/s²) instead of the world's. 0.46 is fast, 0.85 slow. |
| Use World Cup Forgiveness, Cup Forgiveness | on, 1.1 | Off: this hole uses its own **cup forgiveness** instead of the world's. Higher is kinder: the Example course's loop hole uses 1.4, because a ball that made the loop is still quick at the cup. |
| Bounds | the Bounds box | The play area: leaving every one is out of bounds. Empty: no out of bounds. |
| Hazards | empty | Entering one is a penalty. |
| Flag | the cup's Flag | The flag's art: everything drawn under it fades out near the cup (see Flag Hide Distance above). Empty: the flag never hides. |
| Flag Fade Material | Flag Fade | The see-through material the flag fades through. Empty: it hides and shows at once. See [Replacing art](replacing-art.md#the-cup-flag-and-tee). |
| Collider Contact Offset | 0.002 m | Applied to the hole's own colliders when the world starts, so the ball doesn't touch edges early and seams don't act like bumps. Leave it. |

Lip-out, rest and spin rules are world-wide, not per hole.

## Player kit

The **Player Kit** in your scene is the template VRChat copies for every player (a VRChat PlayerObject). Under **Player settings (defaults)** are the settings each player starts with. Each player changes their own on the start station's settings, sound and cosmetics pages, and their choices are saved between visits and apply on every course in the world.

| Setting | Default | What it does |
| --- | --- | --- |
| Auto Size | on | The putter's length is **Auto** (Length Per Eye Height times the avatar's eye height). Off: Manual Length. |
| Manual Length | 0.9 m | The putter's length when Auto Size is off. |
| Head Scale | 1 | The putter head's size. It never changes how the putter putts beyond the face's width. |
| Free Swing | off | Off: **angle lock** (aim, hold the trigger to lock the line, then swing for power). On: **free swing** (the swing sets the direction too). VR only. |
| Show Aim Guide | on | Whether a player sees their aim guide (unless the world turns it off). |
| Volume | 1 | How loud the player hears the game. |
| Haptics | on | VR controller buzz on putt contact, the putter rack and panel presses. |
| Show Other Trails | on | Whether other players' balls draw their trails. |

**Easier putting** isn't a world setting: it starts on for touch players only (who have no other way to putt) and each player can turn it on or off.

The kit's other fields link its parts (its ball, putter, status text and audio sources). Leave them as the prefab has them. To change how the kit looks, see [Replacing art](replacing-art.md).
