using System.Collections.Generic;
using System.Linq;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Names = Compatible.MiniGolf.Editor.MiniGolfValidator.Names;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The world's catalog in the editor: Add to Scene places it with the starter set, Add Entry
    /// gives each new cosmetic a permanent Cosmetic ID, the defaults stay first, Add new starter
    /// cosmetics never brings back a deleted entry, and the validator's cosmetic checks.
    /// </summary>
    public class CatalogTests
    {
        private GolfManager manager;
        private GolfCatalog catalog;

        private const int Colour = GolfCatalog.SlotColour;
        private const int Pattern = GolfCatalog.SlotPattern;

        [SetUp]
        public void InstalledScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MiniGolfInstaller.AddToScene();
            manager = Object.FindObjectOfType<GolfManager>(true);
            catalog = manager.catalog;
        }

        [TearDown]
        public void ClearScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        private static List<MiniGolfValidator.Issue> Issues(string name)
        {
            return MiniGolfValidator.Validate().Where(i => i.Name == name).ToList();
        }

        private static MiniGolfValidator.Issue Fires(string name, Object target, bool error)
        {
            List<MiniGolfValidator.Issue> issues = Issues(name);
            Assert.AreEqual(1, issues.Count, name + " fires once");
            Assert.AreSame(target, issues[0].Target, "the issue names the object at fault");
            Assert.AreEqual(error, issues[0].IsError, error ? name + " is an error" : name + " is a warning");
            Assert.IsFalse(string.IsNullOrEmpty(issues[0].Message), "it says what's wrong");
            return issues[0];
        }

        // ---- Add to Scene --------------------------------------------------------------------

        [Test]
        public void Add_to_Scene_places_one_catalog_from_the_prefab_filled_with_the_starter_set()
        {
            Assert.IsNotNull(catalog, "the manager uses the catalog");
            Assert.IsTrue(InstallerTests.IsInstanceOf(catalog, "Catalog"), "an instance of the Catalog prefab");
            Assert.AreEqual(1, Object.FindObjectsOfType<GolfCatalog>(true).Length);

            CollectionAssert.AreEqual(
                new[] { "Automatic", "Red", "Orange", "Yellow", "Lime", "Teal", "Blue", "Purple", "Pink", "White", "Charcoal" },
                catalog.colourNames);
            CollectionAssert.AreEqual(new[] { "Plain", "Stripes", "Dots", "Checks", "Star" }, catalog.patternNames);
            CollectionAssert.AreEqual(new[] { "No trail", "Streak", "Ribbon", "Rainbow" }, catalog.trailNames);
            CollectionAssert.AreEqual(new[] { "Standard", "Mallet", "Blade" }, catalog.headNames);
            Assert.IsTrue(catalog.patternMasks.Skip(1).All(m => m != null), "every starter pattern has its art");
            Assert.IsTrue(catalog.trailArt.Skip(1).All(a => a != null), "every starter trail has its art");
            Assert.IsTrue(catalog.headArt.Skip(1).All(a => a != null), "every starter putter head has its art");
        }

        [Test]
        public void The_starter_entries_have_fixed_Cosmetic_IDs_in_every_world()
        {
            // Never change these: players' saved choices point at them in every world.
            CollectionAssert.AreEqual(
                new[] { "colour-automatic", "colour-red", "colour-orange", "colour-yellow", "colour-lime", "colour-teal", "colour-blue", "colour-purple", "colour-pink", "colour-white", "colour-charcoal" },
                catalog.colourIds);
            CollectionAssert.AreEqual(new[] { "pattern-plain", "pattern-stripes", "pattern-dots", "pattern-checks", "pattern-star" }, catalog.patternIds);
            CollectionAssert.AreEqual(new[] { "trail-none", "trail-streak", "trail-ribbon", "trail-rainbow" }, catalog.trailIds);
            CollectionAssert.AreEqual(new[] { "head-standard", "head-mallet", "head-blade" }, catalog.headIds);
        }

        [Test]
        public void Add_to_Scene_again_keeps_the_one_catalog()
        {
            MiniGolfInstaller.AddToScene();

            Assert.AreEqual(1, Object.FindObjectsOfType<GolfCatalog>(true).Length);
            Assert.AreSame(catalog, manager.catalog);
        }

        [Test]
        public void The_catalog_is_still_filled_after_saving_and_reopening_the_scene()
        {
            GolfCatalogTools.AddEntry(catalog, Colour);
            const string path = "Assets/CatalogTestScene.unity";
            try
            {
                EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), path);
                EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

                GolfCatalog reopened = Object.FindObjectOfType<GolfManager>(true).catalog;
                Assert.AreEqual(12, reopened.colourIds.Length);
                Assert.AreEqual("colour-red", reopened.colourIds[1]);
                Assert.AreEqual(5, reopened.patternIds.Length);
                CollectionAssert.IsEmpty(MiniGolfValidator.Validate(), "no errors or warnings");
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(path);
            }
        }

        // ---- Editing the catalog ---------------------------------------------------------------

        [Test]
        public void Add_Entry_gives_the_new_cosmetic_a_Cosmetic_ID_no_other_entry_has()
        {
            int first = GolfCatalogTools.AddEntry(catalog, Colour);
            int second = GolfCatalogTools.AddEntry(catalog, Colour);

            Assert.AreEqual(catalog.colourIds.Length - 1, second, "added at the end");
            string id = catalog.colourIds[first];
            Assert.IsFalse(string.IsNullOrEmpty(id));
            Assert.AreEqual(1, catalog.colourIds.Count(i => i == id), "unique in its slot");
            Assert.AreNotEqual(id, catalog.colourIds[second]);
            Assert.AreEqual(catalog.colourIds.Length, catalog.colourNames.Length);
            Assert.AreEqual(catalog.colourIds.Length, catalog.colours.Length);
        }

        [Test]
        public void Renaming_and_reordering_an_entry_keeps_its_Cosmetic_ID()
        {
            int added = GolfCatalogTools.AddEntry(catalog, Pattern);
            string id = catalog.patternIds[added];

            GolfCatalogTools.Rename(catalog, Pattern, added, "Zigzag");
            Assert.IsTrue(GolfCatalogTools.MoveEntry(catalog, Pattern, added, 1));

            Assert.AreEqual(id, catalog.patternIds[1]);
            Assert.AreEqual("Zigzag", catalog.patternNames[1]);
            Assert.AreEqual("pattern-stripes", catalog.patternIds[2], "the others move down with their names and art");
            Assert.AreEqual("Stripes", catalog.patternNames[2]);
            Assert.IsNotNull(catalog.patternMasks[2]);
        }

        [Test]
        public void Removing_an_entry_takes_its_name_and_art_with_it()
        {
            Color teal = catalog.colours[5];
            Assert.IsTrue(GolfCatalogTools.RemoveEntry(catalog, Colour, 4));   // Lime

            Assert.AreEqual("colour-teal", catalog.colourIds[4]);
            Assert.AreEqual("Teal", catalog.colourNames[4]);
            Assert.AreEqual(teal, catalog.colours[4]);
            CollectionAssert.DoesNotContain(catalog.colourIds, "colour-lime");
        }

        [Test]
        public void The_default_stays_first_and_cant_be_removed()
        {
            Assert.IsFalse(GolfCatalogTools.RemoveEntry(catalog, Colour, 0), "remove the default");
            Assert.IsFalse(GolfCatalogTools.MoveEntry(catalog, Colour, 0, 3), "move the default down");
            Assert.IsFalse(GolfCatalogTools.MoveEntry(catalog, Colour, 3, 0), "move another entry above it");

            Assert.AreEqual(GolfCatalog.DefaultColourId, catalog.colourIds[0]);
            Assert.AreEqual(11, catalog.colourIds.Length);
        }

        [Test]
        public void Add_new_starter_cosmetics_never_brings_back_an_entry_the_creator_deleted()
        {
            GolfCatalogTools.RemoveEntry(catalog, Colour, 1);   // Red
            Assert.AreEqual(0, GolfCatalogTools.NewStarterCosmetics(catalog).Count, "nothing new to offer");

            Assert.AreEqual(0, GolfCatalogTools.AddNewStarterCosmetics(catalog));

            CollectionAssert.DoesNotContain(catalog.colourIds, "colour-red");
        }

        [Test]
        public void Add_new_starter_cosmetics_adds_the_entries_an_update_brought()
        {
            // As if this world's catalog were made before the package had Teal and Star.
            GolfCatalogTools.RemoveEntry(catalog, Colour, 5);
            GolfCatalogTools.RemoveEntry(catalog, Pattern, 4);
            catalog.starterIdsOffered = catalog.starterIdsOffered.Where(id => id != "colour-teal" && id != "pattern-star").ToArray();
            GolfCatalogTools.AddEntry(catalog, Colour);

            Assert.AreEqual(2, GolfCatalogTools.NewStarterCosmetics(catalog).Count);
            Assert.AreEqual(2, GolfCatalogTools.AddNewStarterCosmetics(catalog));

            Assert.AreEqual("colour-teal", catalog.colourIds.Last(), "added after the creator's own entries");
            Assert.AreEqual("Teal", catalog.colourNames.Last());
            Assert.AreEqual("pattern-star", catalog.patternIds.Last());
            Assert.IsNotNull(catalog.patternMasks.Last());
            Assert.AreEqual(0, GolfCatalogTools.AddNewStarterCosmetics(catalog), "offered only once");
        }

        [Test]
        public void A_world_made_before_trails_and_heads_is_offered_them_as_new_starter_cosmetics()
        {
            // A 1.0.0-beta.1 catalog was given only the colours and patterns.
            string[] beta = { "trail-streak", "trail-ribbon", "trail-rainbow", "head-mallet", "head-blade" };
            foreach (string id in beta)
            {
                int slot = id.StartsWith("trail") ? GolfCatalog.SlotTrail : GolfCatalog.SlotHead;
                GolfCatalogTools.RemoveEntry(catalog, slot, System.Array.IndexOf(catalog.SlotIds(slot), id));
            }
            catalog.starterIdsOffered = catalog.starterIdsOffered.Where(id => !beta.Contains(id)).ToArray();

            Assert.AreEqual(5, GolfCatalogTools.AddNewStarterCosmetics(catalog));

            CollectionAssert.AreEqual(new[] { "trail-none", "trail-streak", "trail-ribbon", "trail-rainbow" }, catalog.trailIds);
            CollectionAssert.AreEqual(new[] { "head-standard", "head-mallet", "head-blade" }, catalog.headIds);
            Assert.IsTrue(catalog.trailArt.Skip(1).Concat(catalog.headArt.Skip(1)).All(a => a != null), "each with its art");
        }

        [Test]
        public void A_Catalog_dragged_in_from_the_prefab_has_only_the_defaults_until_it_is_given_the_starter_set()
        {
            var bare = ((GameObject)PrefabUtility.InstantiatePrefab(MiniGolfPrefabs.Load(MiniGolfPrefabs.Catalog))).GetComponent<GolfCatalog>();
            for (int slot = 0; slot < GolfCatalog.SlotCount; slot++)
                Assert.AreEqual(1, bare.SlotIds(slot).Length, "only the default in slot " + slot);
            Assert.AreEqual(19, GolfCatalogTools.NewStarterCosmetics(bare).Count, "10 colours, 4 patterns, 3 trails and 2 putter heads");
            Object.DestroyImmediate(bare.gameObject);
        }

        // ---- Validator -------------------------------------------------------------------------

        [Test]
        public void A_world_without_a_catalog_gets_one_from_the_Fix_without_blocking_the_upload()
        {
            Object.DestroyImmediate(catalog.gameObject);

            // An update added the catalog, so a world made before it must still upload (ADR 0009).
            MiniGolfValidator.Issue issue = Fires(Names.NoCatalog, manager, error: false);
            issue.Fix();

            CollectionAssert.IsEmpty(Issues(Names.NoCatalog));
            Assert.IsNotNull(manager.catalog);
            Assert.AreEqual(11, manager.catalog.colourIds.Length, "filled with the starter set");
        }

        [Test]
        public void A_catalog_the_manager_doesnt_use_is_linked_by_the_Fix()
        {
            manager.catalog = null;

            Fires(Names.NoCatalog, manager, error: false).Fix();

            Assert.AreSame(catalog, manager.catalog);
            Assert.AreEqual(1, Object.FindObjectsOfType<GolfCatalog>(true).Length, "no second catalog");
        }

        [Test]
        public void A_second_catalog_is_a_warning()
        {
            GameObject extra = Object.Instantiate(catalog.gameObject);

            Fires(Names.MoreThanOneCatalog, extra.GetComponent<GolfCatalog>(), error: false);
        }

        [Test]
        public void A_copied_entry_gets_a_new_Cosmetic_ID_from_the_Fix()
        {
            int copy = GolfCatalogTools.AddEntry(catalog, Colour);
            catalog.colourIds[copy] = "colour-red";   // as if copied from Red

            MiniGolfValidator.Issue issue = Fires(Names.DuplicateCosmeticId, catalog, error: true);
            StringAssert.Contains("Red", issue.Message);
            issue.Fix();

            CollectionAssert.IsEmpty(Issues(Names.DuplicateCosmeticId));
            Assert.AreEqual("colour-red", catalog.colourIds[1], "the original keeps its Cosmetic ID");
            Assert.AreNotEqual("colour-red", catalog.colourIds[copy]);
        }

        [Test]
        public void An_entry_without_a_Cosmetic_ID_gets_one_from_the_Fix()
        {
            catalog.patternIds[2] = "";

            Fires(Names.CosmeticWithoutId, catalog, error: true).Fix();

            CollectionAssert.IsEmpty(Issues(Names.CosmeticWithoutId));
            Assert.IsFalse(string.IsNullOrEmpty(catalog.patternIds[2]));
        }

        [Test]
        public void A_slot_whose_default_isnt_first_is_put_right_by_the_Fix()
        {
            catalog.colourIds = catalog.colourIds.Skip(1).ToArray();
            catalog.colourNames = catalog.colourNames.Skip(1).ToArray();
            catalog.colours = catalog.colours.Skip(1).ToArray();

            Fires(Names.CosmeticDefaultNotFirst, catalog, error: true).Fix();

            CollectionAssert.IsEmpty(Issues(Names.CosmeticDefaultNotFirst));
            Assert.AreEqual(GolfCatalog.DefaultColourId, catalog.colourIds[0]);
            Assert.AreEqual("colour-red", catalog.colourIds[1]);
        }

        [Test]
        public void A_pattern_without_art_is_an_error_with_no_Fix()
        {
            int added = GolfCatalogTools.AddEntry(catalog, Pattern);
            GolfCatalogTools.Rename(catalog, Pattern, added, "Zigzag");

            MiniGolfValidator.Issue issue = Fires(Names.CosmeticWithoutArt, catalog, error: true);
            StringAssert.Contains("Zigzag", issue.Message);
            Assert.IsFalse(issue.HasFix, "add the art or remove the entry: the creator's call");
        }

        [Test]
        public void Pattern_art_phones_cant_read_is_a_warning()
        {
            const string path = "Assets/CatalogTestPattern.png";
            try
            {
                System.IO.File.WriteAllBytes(path, Texture2D.whiteTexture.EncodeToPNG());
                AssetDatabase.ImportAsset(path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
                {
                    name = "Android", overridden = true, format = TextureImporterFormat.DXT5, maxTextureSize = 256,
                });
                importer.SaveAndReimport();
                int added = GolfCatalogTools.AddEntry(catalog, Pattern);
                GolfCatalogTools.SetArt(catalog, Pattern, added, AssetDatabase.LoadAssetAtPath<Texture2D>(path));

                MiniGolfValidator.Issue issue = Fires(Names.CosmeticNotMobileSafe, catalog, error: false);
                StringAssert.Contains("Quest", issue.Message);
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
