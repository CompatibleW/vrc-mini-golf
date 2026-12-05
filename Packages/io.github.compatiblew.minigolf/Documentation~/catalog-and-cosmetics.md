# Catalog and cosmetics

A **cosmetic** is a purely visual choice a player makes for their own ball or putter. The world's **catalog** holds every cosmetic it offers, and every one is open to every player from their first visit: nothing is locked or earned. A player picks on the start station's **Cosmetics** page, with a preview ball and putter, in or out of a round. Their choice is saved at once, shown to everyone (late joiners included) and applies on every course in the world. Cosmetics never change how anything plays, and never change sounds.

## The catalog

A world has one catalog: the **Catalog** object inside **Mini Golf**, linked from the golf manager's **Catalog**. Add to Scene places it, filled with the starter set. A world made before the catalog existed gets a validator warning (`no-catalog`) whose Fix adds one.

It has four fixed slots. The first entry of each is its **default**: every player who hasn't picked, or whose pick was removed, shows it. Defaults always stay first and can't be removed.

| Slot | Default | Each entry's art | Starter entries |
| --- | --- | --- | --- |
| Colours | Automatic: a colour of the player's own, from their player id | a colour | Red, Orange, Yellow, Lime, Teal, Blue, Purple, Pink, White, Charcoal |
| Patterns | Plain: the ball's own art | a mask texture, tinted by the colour | Stripes, Dots, Checks, Star |
| Trails | No trail | a prefab with a TrailRenderer | Streak, Ribbon, Rainbow |
| Putter heads | the standard head (the putter's own) | a prefab of head art | Mallet, Blade |

A chosen colour replaces the automatic one, and players may share colours. The scoreboard shows a dot in each player's colour. The aim guide isn't tinted.

## Editing the catalog

Select the Catalog. Its inspector shows each slot as a list:

- **Rename** an entry by typing in its name field. Names show on the cosmetics page.
- **Reorder** with ▲ and ▼ (below the default).
- **Remove** with ✕. Players who picked it show the slot's default instead, and their saved choice is kept: restore the entry (its art and its Cosmetic ID) and it comes back for them.
- **Add Entry** adds an entry at the end of the slot. Then set its colour, or drag its art into the field beside its name.

Each entry has a permanent, hidden **Cosmetic ID**, set when the entry is created. Players' choices are saved by it, so renaming or reordering an entry keeps them. Always add entries with **Add Entry**, and never copy one by editing the catalog's arrays by hand: an entry with no Cosmetic ID (`cosmetic-without-id`) or the same one as another (`duplicate-cosmetic-id`) gets a validator error, whose Fix gives it a new one.

### Add new starter cosmetics

When a package update brings new starter cosmetics, the button at the top of the catalog's inspector says how many are new: **Add new starter cosmetics (2 new)**. Press it to add them at the end of their slots. Entries you removed never come back, and an update never changes your catalog by itself.

### Turning trails off

Turn off the golf manager's **Allow Trails** to turn the trail slot off for the world: no ball draws a trail and the cosmetics page leaves the slot out. Players' saved trail choices are kept for when you turn it back on. Each player can also hide other players' trails (**Trails of others** on the cosmetics page).

## Making your own cosmetics

Put your art in your own `Assets` folder, never inside the package (an update replaces the package folder).

### Patterns

A pattern is a texture: the ball's texture, tinted by the player's colour. White takes the colour; darker shades darken it. Import it as a normal texture. For Quest and phones, keep the Android and iOS overrides on a format they can read (ASTC or ETC2, or no override); a desktop-only format such as DXT or BC gets a warning (`cosmetic-not-mobile-safe`).

### Trails

A trail is a prefab with a **TrailRenderer**, drawn behind the ball only while it rolls, and only for balls being played out on your screen (your own, and others' within the replay distance). A white trail takes the ball's colour; one whose colours aren't white keeps them.

Keep it within the **trail allowance**: 1 draw call and 200 triangles. That means one TrailRenderer with one material. A trail draws more triangles the longer it is, so keep its **Time** short or its **Min Vertex Distance** long; the validator works out its longest and warns when it goes over (`trail-over-allowance`). Use a shader that renders on Quest and phones (the starter trails use the package's **Trail** material).

### Putter heads

A head is a prefab of art only. It is placed at the putter's **Head**, where the shaft ends, with the prefab's origin there, so make it with its origin at the top of the head where the shaft meets it.

- **Line it up to the face marker.** The putter strikes from its face marker (the putter's **Face**, at the centre of the standard head's face, pointing the way a straight putt goes), whatever the art. The front of your head must pass through that point, within 3 mm, and the marker must lie on its face, between heel and toe and between sole and top. Otherwise the ball seems struck by thin air or from inside the head (`putter-head-not-on-face`). To line it up, put your head prefab under the Player Kit's putter **Head** in a scene, compare it with the **Face** marker, and adjust the art, never the marker.
- **Tinted area.** Any renderer on an object whose name starts with `Tinted` takes the player's colour, like the standard head's band.
- **Art only: no colliders** (`cosmetic-with-colliders`).
- **Within the kit budget.** A head that takes a kit over 3 draw calls and 2,000 triangles gets a warning (`cosmetic-over-budget`). One material is one draw call; the package's **Solid Colours** material, with colours in the mesh's vertex colours, keeps a head to one. See [Performance budget](performance-budget.md).

Every head putts exactly the same: the face marker, not the art, decides each putt.

### Colours

Pick any colour for a new colour entry. The ball and the head's tinted area take it.

## What players see

- A slot whose saved choice is no longer in the catalog shows its default, without overwriting the save.
- A player's look is synced: everyone sees it, and late joiners get it when they arrive.
- Trails, patterns and heads use shared materials with per-player values, never a material per player.
