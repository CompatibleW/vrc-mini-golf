using System.Collections.Generic;
using System.Linq;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Names = Compatible.MiniGolf.Editor.MiniGolfValidator.Names;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The published performance budget, checked against the shipped art (the spec's asset test):
    /// a kit ≤ 3 draw calls and 2,000 triangles, a hole ≤ 3 and 1,000, a course ≤ 6 and 5,000,
    /// and the download ≤ 10 MB with the starter catalog. Art draws in one call per material it
    /// uses: copies sharing a material are batched. A trail's own allowance is checked in TrailTests.
    /// </summary>
    public class PerformanceBudgetTests
    {
        private readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void RemoveMade()
        {
            foreach (GameObject go in made) if (go != null) Object.DestroyImmediate(go);
            made.Clear();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        private GameObject Primitive(PrimitiveType type, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.GetComponent<Renderer>().sharedMaterial = material;
            made.Add(go);
            return go;
        }

        // ---- How art is counted ----------------------------------------------------------------

        [Test]
        public void Art_draws_in_one_call_per_material_however_many_objects_share_it()
        {
            Material a = new Material(Shader.Find("Standard")), b = new Material(Shader.Find("Standard"));
            GameObject[] art = { Primitive(PrimitiveType.Cube, a), Primitive(PrimitiveType.Cube, a), Primitive(PrimitiveType.Quad, b) };

            Assert.AreEqual(2, PerformanceBudget.Of(art).DrawCalls);
        }

        [Test]
        public void Art_has_its_meshes_triangles_and_two_for_each_letter_of_its_text()
        {
            GameObject cube = Primitive(PrimitiveType.Cube, new Material(Shader.Find("Standard")));   // 12 triangles
            GameObject label = new GameObject("Label");
            made.Add(label);
            label.AddComponent<TextMeshPro>().text = "<b>Par 3</b>\nHole 1";   // 9 letters; tags and spaces draw nothing

            Assert.AreEqual(12 + 2 * 9, PerformanceBudget.Of(cube, label).Triangles);
        }

        // ---- The shipped art -------------------------------------------------------------------

        private static string Report(string what, PerformanceBudget.Cost cost) => what + ": " + cost;

        [Test]
        public void Every_kit_is_within_3_draw_calls_and_2000_triangles_whatever_head_it_has()
        {
            GolfPlayerKit kit = MiniGolfPrefabs.Load("Player Kit").GetComponent<GolfPlayerKit>();
            var heads = new Dictionary<string, GameObject> { { "Standard", null } };
            foreach (var s in GolfCatalogTools.StarterSet.Where(s => s.Slot == GolfCatalog.SlotHead))
                heads.Add(s.Name, AssetDatabase.LoadAssetAtPath<GameObject>(s.ArtPath));

            foreach (KeyValuePair<string, GameObject> head in heads)
            {
                PerformanceBudget.Cost cost = PerformanceBudget.Kit(kit, head.Value);
                TestContext.WriteLine(Report("Kit, " + head.Key + " head", cost));
                Assert.That(cost.DrawCalls, Is.LessThanOrEqualTo(PerformanceBudget.KitDrawCalls), head.Key + " head: draw calls");
                Assert.That(cost.Triangles, Is.LessThanOrEqualTo(PerformanceBudget.KitTriangles), head.Key + " head: triangles");
            }
        }

        [Test]
        public void A_hole_is_within_3_draw_calls_and_1000_triangles()
        {
            PerformanceBudget.Cost cost = PerformanceBudget.Of(MiniGolfPrefabs.Load("Hole"));
            TestContext.WriteLine(Report("Hole (tee, cup, flag, tee panel)", cost));
            Assert.That(cost.DrawCalls, Is.LessThanOrEqualTo(PerformanceBudget.HoleDrawCalls), "draw calls");
            Assert.That(cost.Triangles, Is.LessThanOrEqualTo(PerformanceBudget.HoleTriangles), "triangles");
        }

        [Test]
        public void A_course_is_within_6_draw_calls_and_5000_triangles()
        {
            PerformanceBudget.Cost cost = PerformanceBudget.Of(MiniGolfPrefabs.Load("Course"));
            TestContext.WriteLine(Report("Course (start station, putter rack, scoreboard)", cost));
            Assert.That(cost.DrawCalls, Is.LessThanOrEqualTo(PerformanceBudget.CourseDrawCalls), "draw calls");
            Assert.That(cost.Triangles, Is.LessThanOrEqualTo(PerformanceBudget.CourseTriangles), "triangles");
        }

        [Test]
        public void A_course_with_holes_of_every_starter_piece_draws_in_7_calls_however_many_holes()
        {
            // Pieces are static and share the three surface materials, so however many there are
            // they batch into those three draw calls; holes share theirs too (their cups draw in one).
            var art = new List<GameObject> { MiniGolfPrefabs.Load("Course"), MiniGolfPrefabs.Load("Hole") };
            art.AddRange(MiniGolfPrefabs.Pieces.All.Select(MiniGolfPrefabs.LoadPiece));

            PerformanceBudget.Cost cost = PerformanceBudget.Of(art);
            TestContext.WriteLine(Report("Course, a hole and one of every piece", cost));
            Assert.That(cost.DrawCalls, Is.LessThanOrEqualTo(PerformanceBudget.BuiltCourseDrawCalls));
        }

        [Test]
        public void A_holes_and_a_courses_solid_art_is_static_so_it_batches()
        {
            // All but the start station's turning preview: nothing else of a hole or course moves in play.
            Material shared = MiniGolfPrefabs.LoadMaterial("Solid Colours");
            foreach (string prefab in new[] { "Hole", "Course" })
                foreach (MeshRenderer r in MiniGolfPrefabs.Load(prefab).GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.sharedMaterial != shared || r.GetComponentsInParent<Transform>(true).Any(t => t.name.StartsWith("Preview"))) continue;
                    Assert.IsTrue(GameObjectUtility.AreStaticEditorFlagsSet(r.gameObject, StaticEditorFlags.BatchingStatic), prefab + ": " + r.name);
                }
        }

        [Test]
        public void The_download_with_the_starter_catalog_is_within_10_MB()
        {
            long bytes = PerformanceBudget.DownloadUpperBound();
            TestContext.WriteLine("Download, at most: " + (bytes / 1e6).ToString("0.00") + " MB");
            Assert.That(bytes, Is.LessThanOrEqualTo(PerformanceBudget.DownloadBytes));
        }

        // ---- The validator ---------------------------------------------------------------------
        // Warnings, never errors: art that was over before 1.0 must still upload (ADR 0009), and only
        // the creator can choose what to cut.

        private static GolfManager Installed()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MiniGolfInstaller.AddToScene();
            return Object.FindObjectOfType<GolfManager>(true);
        }

        private static MiniGolfValidator.Issue Warns(string name, Object target)
        {
            List<MiniGolfValidator.Issue> issues = MiniGolfValidator.Validate().Where(i => i.Name == name).ToList();
            Assert.AreEqual(1, issues.Count, name + " fires once");
            Assert.IsFalse(issues[0].IsError, name + " is a warning");
            Assert.AreSame(target, issues[0].Target, "the issue names the object at fault");
            return issues[0];
        }

        /// <summary>Art drawing in this many calls: a cube per call, each with a material of its own.</summary>
        private GameObject ArtOfCalls(string name, int calls)
        {
            var root = new GameObject(name);
            made.Add(root);
            for (int i = 0; i < calls; i++)
            {
                GameObject cube = Primitive(PrimitiveType.Cube, new Material(Shader.Find("Standard")));
                Object.DestroyImmediate(cube.GetComponent<Collider>());
                cube.transform.SetParent(root.transform, false);
                cube.transform.localScale = Vector3.one * 0.01f;
            }
            return root;
        }

        [Test]
        public void An_installed_world_has_no_budget_warnings()
        {
            Installed();
            string[] budget = { Names.KitOverBudget, Names.CosmeticOverBudget, Names.TrailOverAllowance };
            CollectionAssert.IsEmpty(MiniGolfValidator.Validate().Where(i => budget.Contains(i.Name)));
        }

        [Test]
        public void Replaced_kit_art_over_the_kit_budget_is_a_warning()
        {
            GolfPlayerKit kit = Installed().kitTemplate;
            PrefabUtility.UnpackPrefabInstance(kit.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            GameObject extra = ArtOfCalls("Fancy grip", 2);
            made.Remove(extra);
            extra.transform.SetParent(kit.putter.transform, false);

            MiniGolfValidator.Issue issue = Warns(Names.KitOverBudget, kit);
            StringAssert.Contains("5 draw calls", issue.Message);
        }

        [Test]
        public void A_putter_head_that_takes_the_kit_over_budget_is_a_warning()
        {
            GolfCatalog catalog = Installed().catalog;
            int added = GolfCatalogTools.AddEntry(catalog, GolfCatalog.SlotHead);
            GolfCatalogTools.Rename(catalog, GolfCatalog.SlotHead, added, "Jewelled");
            GolfCatalogTools.SetArt(catalog, GolfCatalog.SlotHead, added, ArtOfCalls("Jewelled", 3));

            MiniGolfValidator.Issue issue = Warns(Names.CosmeticOverBudget, catalog);
            StringAssert.Contains("Jewelled", issue.Message);
            CollectionAssert.IsEmpty(MiniGolfValidator.Validate().Where(i => i.Name == Names.KitOverBudget), "the kit itself is within it");
        }

        [Test]
        public void A_trail_over_the_trail_allowance_is_a_warning()
        {
            GolfCatalog catalog = Installed().catalog;
            var comet = new GameObject("Comet");
            made.Add(comet);
            TrailRenderer trail = comet.AddComponent<TrailRenderer>();
            trail.time = 3f;   // 3 s of points at 72 a second: over 400 triangles
            trail.minVertexDistance = 0.01f;
            trail.sharedMaterial = new Material(Shader.Find("Standard"));
            int added = GolfCatalogTools.AddEntry(catalog, GolfCatalog.SlotTrail);
            GolfCatalogTools.Rename(catalog, GolfCatalog.SlotTrail, added, "Comet");
            GolfCatalogTools.SetArt(catalog, GolfCatalog.SlotTrail, added, comet);

            MiniGolfValidator.Issue issue = Warns(Names.TrailOverAllowance, catalog);
            StringAssert.Contains("Comet", issue.Message);
            StringAssert.Contains("200 triangles", issue.Message);
        }
    }
}
