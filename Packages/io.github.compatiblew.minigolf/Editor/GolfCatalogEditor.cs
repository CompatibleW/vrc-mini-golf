using System.Collections.Generic;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;

namespace Compatible.MiniGolf.Editor
{
    /// <summary>
    /// Catalog inspector: the four fixed slots, each a list of entries to rename, reorder and
    /// remove, with Add Entry; and Add new starter cosmetics. Each slot's default stays first and
    /// can't be removed. Cosmetic IDs are never shown or edited here.
    /// </summary>
    [CustomEditor(typeof(GolfCatalog))]
    public class GolfCatalogEditor : UnityEditor.Editor
    {
        private readonly bool[] open = { true, true, true, true };

        public override void OnInspectorGUI()
        {
            if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target)) return;
            var catalog = (GolfCatalog)target;

            EditorGUILayout.HelpBox("Every cosmetic here is open to every player. A player's choice is saved by its hidden Cosmetic ID, " +
                "so renaming or reordering an entry keeps it; removing one shows those players the slot's default instead.", MessageType.None);

            List<GolfCatalogTools.Starter> fresh = GolfCatalogTools.NewStarterCosmetics(catalog);
            using (new EditorGUI.DisabledScope(fresh.Count == 0))
            {
                string label = fresh.Count == 0 ? "Add new starter cosmetics (none new)" : "Add new starter cosmetics (" + fresh.Count + " new)";
                if (GUILayout.Button(new GUIContent(label, "Adds the starter cosmetics this package brought that this catalog has never had. Entries you removed never come back.")))
                    GolfCatalogTools.AddNewStarterCosmetics(catalog);
            }

            for (int slot = 0; slot < GolfCatalog.SlotCount; slot++)
            {
                EditorGUILayout.Space();
                open[slot] = EditorGUILayout.Foldout(open[slot], GolfCatalogTools.SlotTitles[slot] + " (" + Count(catalog, slot) + ")", true, EditorStyles.foldoutHeader);
                if (open[slot]) DrawSlot(catalog, slot);
            }
        }

        private static int Count(GolfCatalog c, int slot)
        {
            string[] ids = c.SlotIds(slot);
            return ids != null ? ids.Length : 0;
        }

        private static void DrawSlot(GolfCatalog c, int slot)
        {
            int count = Count(c, slot);
            string[] names = c.SlotNames(slot) ?? new string[0];
            for (int i = 0; i < count; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    string name = i < names.Length ? names[i] : "";
                    string newName = EditorGUILayout.TextField(name);
                    if (newName != name) GolfCatalogTools.Rename(c, slot, i, newName);

                    if (i == 0)
                    {
                        // The default: its look is the player's own (Automatic, Plain, no trail, the standard head).
                        EditorGUILayout.LabelField(new GUIContent("Default", "The slot's default: every player who hasn't picked, or whose pick was removed, shows it. It can't be removed."),
                            GUILayout.Width(150));
                        GUILayout.Space(66);
                        continue;
                    }

                    if (slot == GolfCatalog.SlotColour)
                    {
                        Color colour = c.colours != null && i < c.colours.Length ? c.colours[i] : Color.white;
                        Color picked = EditorGUILayout.ColorField(GUIContent.none, colour, false, false, false, GUILayout.Width(150));
                        if (picked != colour) GolfCatalogTools.SetColour(c, i, picked);
                    }
                    else
                    {
                        System.Type type = slot == GolfCatalog.SlotPattern ? typeof(Texture2D) : typeof(GameObject);
                        Object art = GolfCatalogTools.ArtAt(c, slot, i);
                        Object chosen = EditorGUILayout.ObjectField(art, type, false, GUILayout.Width(150));
                        if (chosen != art) GolfCatalogTools.SetArt(c, slot, i, chosen);
                    }

                    using (new EditorGUI.DisabledScope(i <= 1))
                        if (GUILayout.Button(new GUIContent("▲", "Move up"), GUILayout.Width(20))) GolfCatalogTools.MoveEntry(c, slot, i, i - 1);
                    using (new EditorGUI.DisabledScope(i >= count - 1))
                        if (GUILayout.Button(new GUIContent("▼", "Move down"), GUILayout.Width(20))) GolfCatalogTools.MoveEntry(c, slot, i, i + 1);
                    if (GUILayout.Button(new GUIContent("✕", "Remove this entry"), GUILayout.Width(20)))
                    {
                        GolfCatalogTools.RemoveEntry(c, slot, i);
                        GUIUtility.ExitGUI();
                    }
                }
            }
            if (GUILayout.Button(new GUIContent("Add Entry", "Adds an entry at the end of " + GolfCatalogTools.SlotTitles[slot].ToLowerInvariant() + ", with its own permanent Cosmetic ID.")))
                GolfCatalogTools.AddEntry(c, slot);
        }
    }
}
