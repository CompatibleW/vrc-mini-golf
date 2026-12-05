using UdonSharp;
using UnityEngine;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// The world's catalog: the cosmetics every player can pick, in four fixed slots (colour,
    /// pattern, trail and putter head). One per world, linked from the golf manager.
    ///
    /// Each slot is a list of entries, kept as parallel arrays (Udon can't hold a list of
    /// structs): a Cosmetic ID, a name and the entry's art. The first entry of each slot is its
    /// default, which can't be removed. A player's choice is a Cosmetic ID per slot; an ID that
    /// isn't in the slot (nothing chosen, or an entry the creator removed) shows the default.
    ///
    /// Edit it with the catalog's inspector (Add Entry, Add new starter cosmetics), never by
    /// hand: the Cosmetic IDs are what players' saved choices point at.
    /// </summary>
    [HelpURL("https://github.com/CompatibleW/vrc-mini-golf/blob/main/Packages/io.github.compatiblew.minigolf/Documentation~/catalog-and-cosmetics.md")]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfCatalog : UdonSharpBehaviour
    {
        public const int SlotColour = 0;
        public const int SlotPattern = 1;
        public const int SlotTrail = 2;
        public const int SlotHead = 3;
        public const int SlotCount = 4;

        // The defaults' Cosmetic IDs: the first entry of each slot, in every world.
        public const string DefaultColourId = "colour-automatic";
        public const string DefaultPatternId = "pattern-plain";
        public const string DefaultTrailId = "trail-none";
        public const string DefaultHeadId = "head-standard";

        [HideInInspector] public string[] colourIds = new string[0];
        [Header("Colours (first: Automatic, a colour from the player's id)")]
        [Tooltip("The colours' names, shown on the start station's cosmetics page.")]
        public string[] colourNames = new string[0];
        [Tooltip("The ball's colour. Automatic's is unused: each player gets their own.")]
        public Color[] colours = new Color[0];

        [HideInInspector] public string[] patternIds = new string[0];
        [Header("Patterns (first: Plain, the ball's own art)")]
        [Tooltip("The patterns' names, shown on the start station's cosmetics page.")]
        public string[] patternNames = new string[0];
        [Tooltip("The pattern's mask: the ball's texture, tinted by the player's colour (white takes the colour, darker shades darken it). Plain's is unused.")]
        public Texture2D[] patternMasks = new Texture2D[0];

        [HideInInspector] public string[] trailIds = new string[0];
        [Header("Trails (first: No trail)")]
        [Tooltip("The trails' names, shown on the start station's cosmetics page.")]
        public string[] trailNames = new string[0];
        [Tooltip("The trail's art: a TrailRenderer, drawn behind the ball only while it rolls. A white trail takes the ball's colour; one whose colours aren't white keeps them. Keep it within the trail allowance: 1 draw call and 200 triangles. No trail's is unused.")]
        public GameObject[] trailArt = new GameObject[0];

        [HideInInspector] public string[] headIds = new string[0];
        [Header("Putter heads (first: the standard head)")]
        [Tooltip("The putter heads' names, shown on the start station's cosmetics page.")]
        public string[] headNames = new string[0];
        [Tooltip("The head's art, placed at the putter's Head (where the shaft ends) with its face through the putter's face marker. Objects named Tinted... take the player's colour. Art only: no colliders. The standard head's is unused (the putter's own).")]
        public GameObject[] headArt = new GameObject[0];

        /// <summary>
        /// The Cosmetic IDs of the package's starter entries this catalog has already been given,
        /// so Add new starter cosmetics never brings back one the creator removed. Editor only.
        /// </summary>
        [HideInInspector] public string[] starterIdsOffered = new string[0];

        // ---- Resolution (ADR-0005) ------------------------------------------

        /// <summary>The index of the entry with this Cosmetic ID, or 0 (the default) when the slot doesn't have it.</summary>
        public static int EntryIndex(string[] ids, string id)
        {
            if (ids == null || id == null || id.Length == 0) return 0;
            for (int i = 0; i < ids.Length; i++)
            {
                if (ids[i] == id) return i;
            }
            return 0;
        }

        /// <summary>
        /// The Cosmetic ID a step away from the chosen one in a slot (next = 1, previous = -1),
        /// wrapping around; a choice the slot doesn't have counts as its default. A slot with no
        /// entries keeps the choice.
        /// </summary>
        public static string SteppedId(string[] ids, string chosen, int step)
        {
            if (ids == null || ids.Length == 0) return chosen;
            int count = ids.Length;
            int i = ((EntryIndex(ids, chosen) + step) % count + count) % count;
            return ids[i];
        }

        /// <summary>A player's automatic colour: their own, from their player id.</summary>
        public static Color AutomaticColour(int playerId)
        {
            float hue = (playerId * 0.618034f) % 1f;
            if (hue < 0f) hue += 1f;
            return Color.HSVToRGB(hue, 0.45f, 1f);
        }

        /// <summary>The Cosmetic IDs of one slot.</summary>
        public string[] SlotIds(int slot)
        {
            if (slot == SlotColour) return colourIds;
            if (slot == SlotPattern) return patternIds;
            if (slot == SlotTrail) return trailIds;
            if (slot == SlotHead) return headIds;
            return null;
        }

        /// <summary>The entries' names in one slot.</summary>
        public string[] SlotNames(int slot)
        {
            if (slot == SlotColour) return colourNames;
            if (slot == SlotPattern) return patternNames;
            if (slot == SlotTrail) return trailNames;
            if (slot == SlotHead) return headNames;
            return null;
        }

        /// <summary>The name of the entry a choice shows: the default's when the slot doesn't have it.</summary>
        public string NameOf(int slot, string id)
        {
            string[] names = SlotNames(slot);
            int i = EntryIndex(SlotIds(slot), id);
            return names != null && i < names.Length && names[i] != null ? names[i] : "";
        }

        /// <summary>The ball's colour for a chosen colour: the player's automatic colour for the default or a missing choice.</summary>
        public Color ColourOf(string id, int playerId)
        {
            int i = EntryIndex(colourIds, id);
            if (i == 0 || colours == null || i >= colours.Length) return AutomaticColour(playerId);
            return colours[i];
        }

        /// <summary>The pattern's mask for a chosen pattern, or null for Plain (the ball's own art) or a missing choice.</summary>
        public Texture2D PatternOf(string id)
        {
            int i = EntryIndex(patternIds, id);
            if (i == 0 || patternMasks == null || i >= patternMasks.Length) return null;
            return patternMasks[i];
        }

        /// <summary>The trail's art for a chosen trail, or null for No trail or a missing choice.</summary>
        public GameObject TrailOf(string id)
        {
            int i = EntryIndex(trailIds, id);
            if (i == 0 || trailArt == null || i >= trailArt.Length) return null;
            return trailArt[i];
        }

        /// <summary>The head's art for a chosen putter head, or null for the standard head (the putter's own) or a missing choice.</summary>
        public GameObject HeadOf(string id)
        {
            int i = EntryIndex(headIds, id);
            if (i == 0 || headArt == null || i >= headArt.Length) return null;
            return headArt[i];
        }

        /// <summary>A colour as six hex digits (RRGGBB), for rich text.</summary>
        public static string Hex(Color c)
        {
            return HexByte(c.r) + HexByte(c.g) + HexByte(c.b);
        }

        private static string HexByte(float value)
        {
            const string digits = "0123456789ABCDEF";
            int b = Mathf.Clamp(Mathf.RoundToInt(value * 255f), 0, 255);
            return digits.Substring(b / 16, 1) + digits.Substring(b % 16, 1);
        }
    }
}
