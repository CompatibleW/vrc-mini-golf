# Replacing art

Everything a player sees or hears of the game is **art**: the meshes and materials of the putter, ball, cup, flag, panels, scoreboard and pieces, and every sound. Art is kept apart from how the game plays, so you can replace any of it to match your world without changing how anything plays.

What decides play is never art:

| Play | Where it lives |
| --- | --- |
| Where a putt is struck from, and which way | the putter's **face marker** (its **Face** transform) |
| The ball's size in the physics | the ball's **Radius** (it must match its sphere collider) |
| How a green, wall or bumper plays | the **surface** (physic material) on its collider |
| The cup | the hole's **Cup** marker and **Cup Radius** |
| Everything else | the settings on [Course settings](course-settings.md) |

## How to replace art safely

- **Never edit the package's own files** (anything under **Packages > VRC Mini Golf**). A package update replaces them, and your changes are lost.
- **Change the instances in your scene.** The Player Kit, courses, holes, start stations, tee panels and scoreboards in your scene are prefab instances: what you change on them is a prefab override, kept through updates. To restyle every hole at once, select the same object in each hole (every **Flag**, say) and change them together.
- **Put your own meshes, materials, textures and sounds in your own `Assets` folder.**
- **Use shaders that render on Quest and phones** if your world supports them, such as VRChat's Mobile shaders.
- **Keep within the [performance budget](performance-budget.md).** The validator warns when a kit's art goes over it (`kit-over-budget`).

## The putter

The putter is inside the **Player Kit** in your scene (**Player Kit > Putter**):

```
Putter          the pickup and its grab area
├─ Grip Point   where desktop and phone players hold it
├─ Grip         the grip's art
├─ Shaft        stretched to the putter's length as the game runs
│  └─ Shaft Mesh
├─ Head         moved to the shaft's end and scaled by head size as the game runs
│  ├─ Face      the face marker: never move it
│  └─ Head Mesh, Tinted Band   the standard head's art
└─ Aim Guide
```

- **Shaft:** replace the mesh on **Shaft Mesh** with one of the same shape: one unit long, pointing down from the grip. The game stretches the **Shaft** to the putter's length, so don't move or scale that transform.
- **Standard head:** put your head's art under **Head**, list it in the Head's **Standard Art** (on its GolfPutterHead), and remove the old art from the list or delete it. Line it up to the **Face** marker the same way a catalog head is lined up ([Catalog and cosmetics](catalog-and-cosmetics.md#putter-heads)); the validator checks the standard head too (`putter-head-not-on-face`). An object whose name starts with `Tinted` takes the player's colour.
- **Face Radius** (on the Putter) is half the face's width at head scale 1. It is a play value: leave it as it is.
- **Aim guide:** a LineRenderer. Change its material or width to restyle it. It is drawn on one side of the ball only, the way the putt would go, and its length shows the power.

Players can pick other heads from the [catalog](catalog-and-cosmetics.md); those replace the standard head's art only while picked.

## The ball

The ball is **Player Kit > Ball**.

- Its look is the renderer set as its **Ball Renderer**. Give it your own mesh and material. The game sets the player's colour on the material's `_Color` and a picked pattern on its `_MainTex` (with Plain, the material's own texture shows), so use a shader with those two properties, as VRChat's Standard Lite has.
- **Radius** is the ball's play radius and must match its **Sphere Collider**'s radius at world scale: 0.02135 m for the regulation 42.7 mm ball. If you change the ball's size, change both, and keep the visible mesh the same size; the validator warns when they disagree ([`ball-radius-mismatch`](validator-reference.md#ball-radius-mismatch)), and its Fix sets the Radius for you. It is a play value: a ball bigger or smaller than 42.7 mm plays differently in the 108 mm cup.
- **Ball Audio** plays the ball's sounds (putt, wall hits, lip-out, cup drop) at the ball.

The ball's look is the same for everyone but its colour, pattern and trail, which come from the player's [cosmetics](catalog-and-cosmetics.md).

## The cup, flag and tee

Each hole has its own **Tee** (with its **Tee Pad**) and **Cup** (with its **Cup Hole**, and the **Flag** object holding the **Flag Pole** and **Flag Cloth**). Replace their meshes and materials, but leave the **Tee** and **Cup** transforms where the game needs them: the tee on the green, and the cup at its centre, level with the green. The cup's playing size is the hole's **Cup Radius**, whatever its art.

**The cup looks like a real hole in any green.** The **Cup Hole** is a flat disc just over the green, the cup's opening. Its material, **Cup Hole** (the package's `VRC Mini Golf/Cup Hole` shader), draws on it the inside of a regulation cup, 108 mm wide and 102 mm deep: a light rim, a dark wall and the bottom, with real depth from every angle and in each eye in VR. It needs nothing of the green under it, so it works on the starter pieces and on your own geometry without cutting your mesh. It is one opaque, unlit pass with no textures or lights, safe for Quest and phones, and every hole's cup batches into one draw call. It is purely a look: the cup has no collider, and the ball drops in by the cup rule. A sunk ball drops through the opening and out of sight, the same for every player.

- To restyle it, give the **Cup Hole** your own copy of the material: **Tint** colours the inside, **Radius** and **Depth** size it (in metres at the Cup Hole's scale; keep Radius at the hole's **Cup Radius**).
- To use your own cup model instead, replace the Cup Hole's mesh and material with yours. The cup plays the same; your art is drawn as it is.

**The flag fades out near the cup.** On each player's own screen, a hole's flag fades out while their own ball is within the golf manager's **Flag Hide Distance** of the cup (1.5 m; 0 turns it off), so it doesn't block the last putt, and fades back in when the ball leaves or the hole is finished. Everything drawn under the object set as the hole's **Flag** fades, so put your own flag art under the **Flag** object, not beside it on the cup (`flag-art-outside-flag`). While it fades, the flag draws with the hole's **Flag Fade Material** (the package's see-through **Flag Fade**, which takes each part's vertex colours); fully shown, it draws with its own materials, so it still batches. With no Flag Fade Material the flag hides and shows at once. A hole with flag art but no Flag set gets `hole-without-flag`.

## Panels

The **Start Station** (start, resume, settings, cosmetics, sound, How to play) and each hole's **Tee Panel** (Reset and Skip) are GolfPanels. Each button is an object with a collider and a **GolfButton**, whose **Action** says what it does. Restyle them freely: move, resize and retexture the boards, buttons and labels, and change the TextMeshPro fonts and colours. Keep each button's GolfButton and collider, and each page's object (the panel lists them as **Main Page**, **Settings Page** and so on).

| Action | Button | Action | Button |
| --- | --- | --- | --- |
| 0 | Start the course | 16, 17 | Colour previous, next |
| 1 | Reset the ball (tee panel) | 18, 19 | Pattern previous, next |
| 2 | Skip the hole (tee panel) | 20 | Open the sound page |
| 3 | Restart the round | 21, 22 | Volume down, up |
| 4 | Angle lock / free swing | 23 | Haptics on / off |
| 5 | Aim guide on / off | 24 | Open How to play |
| 6 | Putter length: Auto | 25, 26 | Trail previous, next |
| 7, 8 | Putter longer, shorter | 27, 28 | Putter head previous, next |
| 9, 10 | Head bigger, smaller | 29 | Other players' trails on / off |
| 11 | Resume the saved round | 30 | Fit the putter to your hand |
| 12 | Open the settings page | | |
| 13 | Back to the main page | | |
| 14 | Easier putting on / off | | |
| 15 | Open the cosmetics page | | |

The **Title** text is filled in for you (the course name on the start station; the hole number, par and name on a tee panel). In-world text never shows the product name.

The **Credit** object at the bottom of each start station is the credit line. It is on by default; turn it off or delete it to remove it.

The **Putter Rack** inside the start station is where putters rest between rounds; the course's **Putter Rack** field points at it. Restyle its art, and keep the transform where a resting putter's head should stand, facing the way its face points.

## The scoreboard

The **Scoreboard** writes every player's scores on its course into its **Table** (a TextMeshPro). Restyle the board and the text freely. **Max Rows** is how many players it shows at once (your own row is always added), and **Holes Per Page** how many holes before it pages through front and back halves.

## Pieces and surfaces

The starter pieces share three materials in `Runtime/Materials`, one per surface: **Green**, **Wall** and **Bumper**. To change how pieces look, give the piece instances in your scene your own materials (selecting many pieces at once works), and keep a mobile-safe shader for Quest and phones. Each piece mesh has lightmap UVs, and planar UVs for a textured material.

How a piece plays is its colliders' **surface** (in `Runtime/Surfaces`), never its material or mesh, so changing their look never changes play. Leave the pieces' colliders, surfaces and layers as they are.

## Sounds

Sounds are art too. A world has one **Sound Set** (inside **Mini Golf**, linked from the golf manager's **Sound Set**), with the starter sounds the project synthesized. A course can use its own Sound Set instead (the course's **Sound Set**), for an ice course say.

Each slot holds one clip, or a few played at random. **An empty slot mutes that sound.**

| Slot | When | Who hears it |
| --- | --- | --- |
| Putt Contact | the putter strikes the ball; louder and higher for harder putts | everyone nearby, at the ball |
| Wall Hit | the ball hits a wall or obstacle; louder and higher for harder hits | everyone nearby, at the ball |
| Lip Out | the ball curls around the cup's rim and rolls on | the ball's owner, at the ball |
| Cup Drop | the ball drops in; others hear it when the owner's game reports the sink | everyone nearby, at the ball |
| Penalty | any penalty stroke, and reaching max strokes | the player |
| Hole Finished | a hole sunk | the player |
| Hole In One | a hole sunk in one stroke, instead of Hole Finished | the player |
| Round Finished | a round finished | the player |
| Ui Click | a start station or tee panel button pressed | whoever pressed, at the panel |
| Putter Rack | the putter taken from or put back on the rack | that player, at the rack |

Skip plays only the click, and Reset the click and the penalty. There is no rolling sound.

To make your own: add a **Sound Set** prefab from `Runtime/Prefabs` to your scene (or duplicate the world's), drag your clips into its slots, and set it as the golf manager's or a course's **Sound Set**. Keep clips short, and import them compressed (Vorbis) for Quest and phones.

Volume and distance: the golf manager's **Master Volume** sets the whole game's loudness, and each player has their own volume. Ball sounds fade out over the course's **Sound Falloff** (10 m by default). A world made before sounds gets a validator warning (`no-sound-set`) whose Fix adds the starter set.

VR controllers also buzz on putt contact, the putter rack and panel presses; players turn this off with their haptics setting.
