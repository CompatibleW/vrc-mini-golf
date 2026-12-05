using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The Example course (#47): a package sample a creator imports from the Package Manager. It
    /// is imported here the way the Package Manager imports it (into Assets/Samples), opened, and
    /// checked as a creator would get it: about six holes built only from starter pieces, every
    /// piece and both moving pieces, per-hole settings and a small catalog, no validator errors or
    /// warnings, and within the per-course budget.
    /// </summary>
    public class ExampleCourseTests
    {
        private const string PackageName = "io.github.compatiblew.minigolf";
        private const string SampleName = "Example Course";
        private const string SampleFolder = MiniGolfSetup.PackageRoot + "/Samples~/" + SampleName;

        /// <summary>A GUID as Unity's YAML writes it, in a .meta file or a reference.</summary>
        private static readonly Regex GuidLine = new Regex(@"guid: ([0-9a-f]{32})");
        /// <summary>A behaviour's compiled Udon program, set on it or as a prefab override.</summary>
        private static readonly Regex CompiledProgramReference = new Regex(
            @"serializedProgramAsset\s*(?::|\n\s*value:[^\n]*\n\s*objectReference:)\s*\{fileID: \d+, guid: ([0-9a-f]{32})");

        private static Sample sample;
        private static bool imported;
        private static string importedScene;

        private static Sample FindSample()
        {
            return Sample.FindByPackage(PackageName, null).FirstOrDefault(s => s.displayName == SampleName);
        }

        [OneTimeSetUp]
        public void ImportTheSample()
        {
            imported = false;
            sample = FindSample();
            Assert.IsNotNull(sample.resolvedPath, "package.json declares no sample called '" + SampleName + "'.");
            // Never overwrite or delete an import someone made to look at the course.
            Assert.IsFalse(sample.isImported, "The Example course sample is already imported at " + ProjectPath(sample.importPath) +
                ". Delete that import and run the tests again: they import the sample themselves, and delete their import afterwards.");
            imported = true;
            Assert.IsTrue(sample.Import(Sample.ImportOptions.OverridePreviousImports | Sample.ImportOptions.HideImportWindow), "The sample didn't import.");
            AssetDatabase.Refresh();
            importedScene = AssetDatabase.FindAssets("t:Scene", new[] { ProjectPath(sample.importPath) })
                .Select(AssetDatabase.GUIDToAssetPath).SingleOrDefault();
            Assert.IsNotNull(importedScene, "The imported sample has no scene.");
            EditorSceneManager.OpenScene(importedScene, OpenSceneMode.Single);
        }

        [OneTimeTearDown]
        public void RemoveTheImport()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!imported) return;
            // Assets/Samples/<package>/<version>/<sample>: remove it, then any folder it leaves empty.
            string folder = ProjectPath(sample.importPath);
            AssetDatabase.DeleteAsset(folder);
            for (string parent = Parent(folder); parent != "Assets"; parent = Parent(parent))
            {
                if (!AssetDatabase.IsValidFolder(parent) || AssetDatabase.FindAssets("", new[] { parent }).Length > 0) break;
                AssetDatabase.DeleteAsset(parent);
            }
        }

        private static string Parent(string path) => Path.GetDirectoryName(path).Replace('\\', '/');

        private static string FullPath(string path) => Path.GetFullPath(path).Replace('\\', '/');

        /// <summary>An absolute path inside the project as an asset path ("Assets/...").</summary>
        private static string ProjectPath(string absolute)
        {
            string full = FullPath(absolute), project = FullPath(".") + "/";
            return full.StartsWith(project) ? full.Substring(project.Length) : full;
        }

        [Test]
        public void The_sample_is_the_package_folder_the_Package_Manager_imports_from()
        {
            Assert.AreEqual(FullPath(SampleFolder), FullPath(sample.resolvedPath));
            StringAssert.StartsWith("Assets/Samples/", ProjectPath(sample.importPath));
        }

        [Test]
        public void The_imported_course_has_no_validator_errors_or_warnings()
        {
            List<MiniGolfValidator.Issue> issues = MiniGolfValidator.Validate();
            CollectionAssert.IsEmpty(issues.Select(i => i.ToString()));
            Assert.AreEqual(1, Object.FindObjectsOfType<GolfCourse>(true).Length, "one course");
        }

        // ---- Built from starter pieces ---------------------------------------------------------

        private static GolfCourse Course() => Object.FindObjectsOfType<GolfCourse>(true).Single();

        /// <summary>The package prefab an object in the scene comes from ("" when it is the creator's own).</summary>
        private static string SourcePrefab(Object o)
        {
            Object source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(o);
            return source != null ? AssetDatabase.GetAssetPath(source) : "";
        }

        [Test]
        public void The_course_has_six_holes()
        {
            Assert.AreEqual(6, Course().GetHoleCount());
        }

        [Test]
        public void Its_holes_use_every_starter_piece_and_both_moving_pieces()
        {
            var used = new HashSet<string>(Course().GetComponentsInChildren<Transform>(true)
                .Where(t => PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject))
                .Select(t => PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject)));

            foreach (string piece in MiniGolfPrefabs.Pieces.All)
                CollectionAssert.Contains(used, MiniGolfPrefabs.PiecesFolder + "/" + piece + ".prefab", piece);
            Assert.AreEqual(MiniGolfPrefabs.Pieces.Moving.Length, Course().GetComponentsInChildren<GolfMovingPiece>(true).Length, "one of each moving piece");
        }

        [Test]
        public void Its_holes_are_built_only_from_the_packages_pieces_and_prefabs()
        {
            // Everything the ball meets or a player sees on a hole comes from the package, so the
            // course shows what the starter pieces alone can do.
            foreach (GolfHole hole in Course().holes)
            {
                IEnumerable<Component> parts = hole.GetComponentsInChildren<Renderer>(true).Cast<Component>()
                    .Concat(hole.GetComponentsInChildren<Collider>(true));
                foreach (Component part in parts)
                    StringAssert.StartsWith(MiniGolfSetup.PackageRoot + "/Runtime/", SourcePrefab(part), hole.name + ": " + part.name + " (" + part.GetType().Name + ")");
            }
        }

        // ---- Per-hole settings and the catalog -------------------------------------------------

        [Test]
        public void Its_holes_set_their_own_par_green_speed_and_cup_forgiveness()
        {
            GolfManager manager = Object.FindObjectOfType<GolfManager>(true);
            GolfHole[] holes = Course().holes;

            Assert.Greater(holes.Select(h => h.par).Distinct().Count(), 1, "pars differ from hole to hole");
            Assert.IsTrue(holes.Any(h => !h.useWorldGreenSpeed && h.greenSpeed != manager.rollingDeceleration), "a hole with its own green speed");
            Assert.IsTrue(holes.Any(h => !h.useWorldCupForgiveness && h.cupForgiveness != manager.captureForgiveness), "a hole with its own cup forgiveness");
            Assert.IsTrue(holes.Any(h => h.useWorldGreenSpeed && h.useWorldCupForgiveness), "and holes that use the world's values");
        }

        [Test]
        public void Its_catalog_is_a_small_one_the_creator_curated()
        {
            GolfCatalog catalog = Object.FindObjectOfType<GolfManager>(true).catalog;
            Assert.IsNotNull(catalog);
            var starterIds = new HashSet<string>(GolfCatalogTools.StarterSet.Select(s => s.Id));
            string[] ids = Enumerable.Range(0, GolfCatalog.SlotCount).SelectMany(slot => catalog.SlotIds(slot).Skip(1)).ToArray();

            for (int slot = 0; slot < GolfCatalog.SlotCount; slot++)
                Assert.Greater(catalog.SlotIds(slot).Length, 1, GolfCatalogTools.SlotTitles[slot] + ": something to choose besides the default");
            Assert.Less(ids.Count(starterIds.Contains), starterIds.Count, "some starter cosmetics removed");
            Assert.IsTrue(ids.Any(id => !starterIds.Contains(id)), "an entry of the creator's own");
            CollectionAssert.IsEmpty(GolfCatalogTools.NewStarterCosmetics(catalog), "Add new starter cosmetics brings back none of the removed ones");
        }

        // ---- The budget ------------------------------------------------------------------------

        private static bool IsPiece(Renderer r) => SourcePrefab(r).StartsWith(MiniGolfPrefabs.PiecesFolder + "/");

        [Test]
        public void The_course_is_within_the_per_course_budget()
        {
            GolfCourse course = Course();
            Renderer[] all = course.GetComponentsInChildren<Renderer>(true);

            PerformanceBudget.Cost own = PerformanceBudget.Of(all.Where(r => r.GetComponentInParent<GolfHole>(true) == null));
            TestContext.WriteLine("Course (start station, putter rack, scoreboard): " + own);
            Assert.IsTrue(own.Within(PerformanceBudget.CourseLimit), "the course's own art: " + own);
            foreach (GolfHole hole in course.holes)
            {
                PerformanceBudget.Cost holeArt = PerformanceBudget.Of(hole.GetComponentsInChildren<Renderer>(true).Where(r => !IsPiece(r)));
                Assert.IsTrue(holeArt.Within(PerformanceBudget.HoleLimit), hole.name + "'s own art: " + holeArt);
            }
            // The pieces and holes are static and share their materials, so with all six holes and
            // their pieces the course draws in a built course's calls.
            PerformanceBudget.Cost everything = PerformanceBudget.Of(all);
            TestContext.WriteLine("With its six holes and their pieces: " + everything);
            Assert.That(everything.DrawCalls, Is.LessThanOrEqualTo(PerformanceBudget.BuiltCourseDrawCalls), "draw calls, with the holes and pieces");
        }

        // ---- What it takes from the creator's project -----------------------------------------

        [Test]
        public void The_scene_uses_only_assets_every_world_project_with_the_package_has()
        {
            // The package and its dependencies, Unity's built-in resources, and TextMesh Pro's
            // essentials, which the VRChat SDK imports into every world project. Nothing from this
            // dev project's own Assets but the compiled Udon programs, which every project makes
            // for itself: the SDK points each behaviour at its own project's copy when the scene
            // opens, and writes the reference into the scene whenever it is saved.
            // That copy's GUID differs from project to project (this checkout's may not match the one
            // the scene was saved with), so a compiled program the scene names may be missing here.
            string scene = File.ReadAllText(importedScene);
            var compiledPrograms = new HashSet<string>(CompiledProgramReference.Matches(scene).Cast<Match>().Select(m => m.Groups[1].Value));
            var guids = GuidLine.Matches(scene).Cast<Match>().Select(m => m.Groups[1].Value).Distinct();
            foreach (string guid in guids)
            {
                if (compiledPrograms.Contains(guid)) continue;
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Assert.IsNotEmpty(path, "The scene refers to a missing asset, " + guid + ".");
                bool available = path.StartsWith("Packages/") || path.StartsWith("Assets/TextMesh Pro/") || path.StartsWith("Assets/SerializedUdonPrograms/")
                    || path == "Resources/unity_builtin_extra" || path == "Library/unity default resources";
                Assert.IsTrue(available, "The scene refers to " + path + ", which a creator's project doesn't have.");
            }
        }

        [Test]
        public void The_samples_GUIDs_are_its_own()
        {
            // Had one been taken (by the package or anything in the project), the import would have
            // given the copy a new GUID and every reference to it would break.
            string importFolder = ProjectPath(sample.importPath);
            foreach (string meta in Directory.GetFiles(SampleFolder, "*.meta", SearchOption.AllDirectories))
            {
                string guid = GuidLine.Match(File.ReadAllText(meta)).Groups[1].Value;
                string file = meta.Replace('\\', '/').Substring(SampleFolder.Length, meta.Length - SampleFolder.Length - ".meta".Length);
                Assert.AreEqual(importFolder + file, AssetDatabase.GUIDToAssetPath(guid), Path.GetFileName(meta));
            }
        }
    }
}
