using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Compatible.MiniGolf.Editor
{
    /// <summary>
    /// Editing the world's catalog: the starter set, Add Entry, removing and reordering entries,
    /// and Add new starter cosmetics. Every edit keeps a slot's parallel arrays (Cosmetic ID, name,
    /// art) together and its default first, and is one undoable step.
    /// </summary>
    public static class GolfCatalogTools
    {
        public const string PatternsFolder = MiniGolfSetup.PackageRoot + "/Runtime/Cosmetics/Patterns";
        public const string TrailsFolder = MiniGolfSetup.PackageRoot + "/Runtime/Cosmetics/Trails";
        public const string HeadsFolder = MiniGolfSetup.PackageRoot + "/Runtime/Cosmetics/Heads";

        /// <summary>The slots' names, as the inspector shows them.</summary>
        public static readonly string[] SlotTitles = { "Colours", "Patterns", "Trails", "Putter heads" };

        private static readonly string[] DefaultIds = { GolfCatalog.DefaultColourId, GolfCatalog.DefaultPatternId, GolfCatalog.DefaultTrailId, GolfCatalog.DefaultHeadId };
        private static readonly string[] DefaultNames = { "Automatic", "Plain", "No trail", "Standard" };
        private static readonly string[] NewEntryNames = { "New colour", "New pattern", "New trail", "New putter head" };

        /// <summary>One of the package's starter cosmetics. Its Cosmetic ID is fixed in every world, forever (ADR 0009).</summary>
        public sealed class Starter
        {
            public int Slot { get; }
            public string Id { get; }
            public string Name { get; }
            public Color Colour { get; }
            /// <summary>The art's asset path, for slots that have art.</summary>
            public string ArtPath { get; }

            internal Starter(int slot, string id, string name, Color colour, string artPath)
            {
                Slot = slot;
                Id = id;
                Name = name;
                Colour = colour;
                ArtPath = artPath;
            }
        }

        private static Starter StarterColour(string id, string name, string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color c);
            return new Starter(GolfCatalog.SlotColour, id, name, c, null);
        }

        private static Starter StarterPattern(string id, string name)
        {
            return new Starter(GolfCatalog.SlotPattern, id, name, Color.white, PatternsFolder + "/" + name + ".png");
        }

        /// <summary>A starter trail or putter head: its art is the prefab of its name in the folder.</summary>
        private static Starter StarterArt(int slot, string id, string name, string folder)
        {
            return new Starter(slot, id, name, Color.white, folder + "/" + name + ".prefab");
        }

        /// <summary>
        /// The starter set, in the order it is added. Only ever add to the end of this list: never
        /// remove an entry or change an ID, and change art only to fix a defect (ADR 0009).
        /// </summary>
        public static readonly IReadOnlyList<Starter> StarterSet = new[]
        {
            StarterColour("colour-red", "Red", "E53935"),
            StarterColour("colour-orange", "Orange", "FB8C00"),
            StarterColour("colour-yellow", "Yellow", "FDD835"),
            StarterColour("colour-lime", "Lime", "A5D63A"),
            StarterColour("colour-teal", "Teal", "26A69A"),
            StarterColour("colour-blue", "Blue", "1E88E5"),
            StarterColour("colour-purple", "Purple", "8E44AD"),
            StarterColour("colour-pink", "Pink", "EC6FA9"),
            StarterColour("colour-white", "White", "F2F2F2"),
            StarterColour("colour-charcoal", "Charcoal", "424242"),
            StarterPattern("pattern-stripes", "Stripes"),
            StarterPattern("pattern-dots", "Dots"),
            StarterPattern("pattern-checks", "Checks"),
            StarterPattern("pattern-star", "Star"),
            StarterArt(GolfCatalog.SlotTrail, "trail-streak", "Streak", TrailsFolder),
            StarterArt(GolfCatalog.SlotTrail, "trail-ribbon", "Ribbon", TrailsFolder),
            StarterArt(GolfCatalog.SlotTrail, "trail-rainbow", "Rainbow", TrailsFolder),
            StarterArt(GolfCatalog.SlotHead, "head-mallet", "Mallet", HeadsFolder),
            StarterArt(GolfCatalog.SlotHead, "head-blade", "Blade", HeadsFolder),
        };

        /// <summary>A new permanent Cosmetic ID.</summary>
        public static string NewId()
        {
            return System.Guid.NewGuid().ToString("N");
        }

        // ---- One slot's entries --------------------------------------------------------------

        /// <summary>A slot's entries as lists, kept the same length: the IDs decide how many there are.</summary>
        private sealed class Entries
        {
            public List<string> Ids;
            public List<string> Names;
            public List<Color> Colours;     // the colour slot
            public List<Object> Art;        // every other slot

            public int Count => Ids.Count;

            public void Insert(int index, string id, string name, Color colour, Object art)
            {
                Ids.Insert(index, id);
                Names.Insert(index, name);
                if (Colours != null) Colours.Insert(index, colour);
                else Art.Insert(index, art);
            }

            public void RemoveAt(int index)
            {
                Ids.RemoveAt(index);
                Names.RemoveAt(index);
                if (Colours != null) Colours.RemoveAt(index);
                else Art.RemoveAt(index);
            }

            public void Move(int from, int to)
            {
                string id = Ids[from], name = Names[from];
                Color colour = Colours != null ? Colours[from] : Color.white;
                Object art = Art != null ? Art[from] : null;
                RemoveAt(from);
                Insert(to, id, name, colour, art);
            }
        }

        private static List<T> Fitted<T>(T[] array, int count, T fill)
        {
            var list = new List<T>(array ?? new T[0]);
            while (list.Count < count) list.Add(fill);
            if (list.Count > count) list.RemoveRange(count, list.Count - count);
            return list;
        }

        private static Entries Read(GolfCatalog c, int slot)
        {
            string[] ids = c.SlotIds(slot) ?? new string[0];
            var e = new Entries
            {
                Ids = ids.Select(id => id ?? "").ToList(),
                Names = Fitted(c.SlotNames(slot), ids.Length, ""),
            };
            if (slot == GolfCatalog.SlotColour) e.Colours = Fitted(c.colours, ids.Length, Color.white);
            else if (slot == GolfCatalog.SlotPattern) e.Art = Fitted(c.patternMasks, ids.Length, null).Cast<Object>().ToList();
            else if (slot == GolfCatalog.SlotTrail) e.Art = Fitted(c.trailArt, ids.Length, null).Cast<Object>().ToList();
            else e.Art = Fitted(c.headArt, ids.Length, null).Cast<Object>().ToList();
            return e;
        }

        private static void Write(GolfCatalog c, int slot, Entries e)
        {
            string[] ids = e.Ids.ToArray(), names = e.Names.ToArray();
            switch (slot)
            {
                case GolfCatalog.SlotColour:
                    c.colourIds = ids; c.colourNames = names; c.colours = e.Colours.ToArray();
                    break;
                case GolfCatalog.SlotPattern:
                    c.patternIds = ids; c.patternNames = names; c.patternMasks = e.Art.Cast<Texture2D>().ToArray();
                    break;
                case GolfCatalog.SlotTrail:
                    c.trailIds = ids; c.trailNames = names; c.trailArt = e.Art.Cast<GameObject>().ToArray();
                    break;
                default:
                    c.headIds = ids; c.headNames = names; c.headArt = e.Art.Cast<GameObject>().ToArray();
                    break;
            }
        }

        /// <summary>Change one slot as one undoable edit, and save it.</summary>
        private static void Change(GolfCatalog c, int slot, string undoName, System.Action<Entries> change)
        {
            GolfRefresh.Edit(c, undoName, () =>
            {
                Entries e = Read(c, slot);
                change(e);
                Write(c, slot, e);
            });
        }

        /// <summary>The art of an entry: a pattern's mask, or a trail's or putter head's art (null for colours).</summary>
        public static Object ArtAt(GolfCatalog c, int slot, int index)
        {
            Entries e = Read(c, slot);
            return e.Art != null && index >= 0 && index < e.Count ? e.Art[index] : null;
        }

        // ---- Edits ---------------------------------------------------------------------------

        /// <summary>Add Entry: a new entry at the end of a slot, with a new permanent Cosmetic ID. Returns its index.</summary>
        public static int AddEntry(GolfCatalog c, int slot)
        {
            int index = 0;
            Change(c, slot, "Add Entry", e =>
            {
                e.Insert(e.Count, NewId(), NewEntryNames[slot], Color.white, null);
                index = e.Count - 1;
            });
            return index;
        }

        /// <summary>Remove an entry. The default (first) can't be removed: returns false.</summary>
        public static bool RemoveEntry(GolfCatalog c, int slot, int index)
        {
            if (index < 1 || index >= Read(c, slot).Count) return false;
            Change(c, slot, "Remove Entry", e => e.RemoveAt(index));
            return true;
        }

        /// <summary>Move an entry to another place in its slot, below the default. Returns false for the default or out of range.</summary>
        public static bool MoveEntry(GolfCatalog c, int slot, int from, int to)
        {
            int count = Read(c, slot).Count;
            if (from < 1 || to < 1 || from >= count || to >= count) return false;
            if (from != to) Change(c, slot, "Move Entry", e => e.Move(from, to));
            return true;
        }

        public static void Rename(GolfCatalog c, int slot, int index, string name)
        {
            Change(c, slot, "Rename Entry", e => e.Names[index] = name ?? "");
        }

        public static void SetColour(GolfCatalog c, int index, Color colour)
        {
            Change(c, GolfCatalog.SlotColour, "Set Colour", e => e.Colours[index] = colour);
        }

        public static void SetArt(GolfCatalog c, int slot, int index, Object art)
        {
            if (slot == GolfCatalog.SlotColour) return;
            Change(c, slot, "Set Art", e => e.Art[index] = art);
        }

        /// <summary>Give an entry a new Cosmetic ID: the validator's Fix for a copied entry or one with none.</summary>
        public static void GiveNewId(GolfCatalog c, int slot, int index)
        {
            Change(c, slot, "New Cosmetic ID", e => e.Ids[index] = NewId());
        }

        // ---- Defaults ------------------------------------------------------------------------

        public static string DefaultId(int slot) => DefaultIds[slot];

        public static bool HasDefaultFirst(GolfCatalog c, int slot)
        {
            string[] ids = c.SlotIds(slot);
            return ids != null && ids.Length > 0 && ids[0] == DefaultIds[slot];
        }

        /// <summary>Make the slot's default its first entry: moved up if it is further down, put back if it is gone.</summary>
        public static void PutDefaultFirst(GolfCatalog c, int slot)
        {
            Change(c, slot, "Put default first", e =>
            {
                int at = e.Ids.IndexOf(DefaultIds[slot]);
                if (at > 0) e.Move(at, 0);
                else if (at < 0) e.Insert(0, DefaultIds[slot], DefaultNames[slot], Color.white, null);
            });
        }

        // ---- The starter set -----------------------------------------------------------------

        /// <summary>The starter cosmetics this catalog has never been given (a package update can bring new ones).</summary>
        public static List<Starter> NewStarterCosmetics(GolfCatalog c)
        {
            var offered = new HashSet<string>(c.starterIdsOffered ?? new string[0]);
            return StarterSet.Where(s => !offered.Contains(s.Id)).ToList();
        }

        /// <summary>
        /// Add new starter cosmetics: add each starter entry this catalog has never been given to
        /// the end of its slot. An entry it was given and the creator deleted is never brought
        /// back. Returns how many were added.
        /// </summary>
        public static int AddNewStarterCosmetics(GolfCatalog c)
        {
            List<Starter> fresh = NewStarterCosmetics(c);
            if (fresh.Count == 0) return 0;
            int added = 0;
            GolfRefresh.Edit(c, "Add new starter cosmetics", () =>
            {
                for (int slot = 0; slot < GolfCatalog.SlotCount; slot++)
                {
                    Entries e = Read(c, slot);
                    foreach (Starter s in fresh.Where(s => s.Slot == slot))
                    {
                        if (e.Ids.Contains(s.Id)) continue;
                        Object art = s.ArtPath != null ? AssetDatabase.LoadMainAssetAtPath(s.ArtPath) : null;
                        e.Insert(e.Count, s.Id, s.Name, s.Colour, art);
                        added++;
                    }
                    Write(c, slot, e);
                }
                c.starterIdsOffered = (c.starterIdsOffered ?? new string[0]).Concat(fresh.Select(s => s.Id)).ToArray();
            });
            return added;
        }

        // ---- The world's catalog -------------------------------------------------------------

        /// <summary>
        /// Give the manager a catalog: the only one in the scene, or a new one from the Catalog
        /// prefab filled with the starter set. With several it does nothing (which to keep is the
        /// creator's choice). Returns the manager's catalog.
        /// </summary>
        public static GolfCatalog EnsureCatalog(GolfManager manager)
        {
            if (manager.catalog != null) return manager.catalog;
            GolfCatalog[] all = Object.FindObjectsOfType<GolfCatalog>(true);
            if (all.Length > 1) return null;
            GolfCatalog catalog = all.Length == 1 ? all[0] : AddCatalog(manager.transform);
            GolfRefresh.Edit(manager, "Set catalog", () => manager.catalog = catalog);
            return catalog;
        }

        private static GolfCatalog AddCatalog(Transform parent)
        {
            GameObject go = MiniGolfPrefabs.Instantiate(MiniGolfPrefabs.Catalog, parent, "Add catalog");
            var catalog = go.GetComponent<GolfCatalog>();
            AddNewStarterCosmetics(catalog);
            return catalog;
        }
    }
}
