using System.Collections.Generic;
using System.Linq;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>Add to Scene, the installer: a playable course from real prefabs.</summary>
    public class InstallerTests
    {
        [SetUp]
        public void EmptyScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [TearDown]
        public void ClearScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        internal static string Errors()
        {
            List<MiniGolfValidator.Issue> errors = MiniGolfValidator.Validate().Where(i => i.IsError).ToList();
            return string.Join("\n", errors);
        }

        internal static bool IsInstanceOf(Component c, string prefabName)
        {
            if (!PrefabUtility.IsAnyPrefabInstanceRoot(c.gameObject)) return false;
            string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(c.gameObject);
            return path == MiniGolfPrefabs.PrefabsFolder +"/" + prefabName + ".prefab";
        }

        [Test]
        public void Add_to_Scene_in_an_empty_scene_gives_a_course_with_no_validator_errors()
        {
            GolfCourse course = MiniGolfInstaller.AddToScene();

            Assert.AreEqual("", Errors());
            Assert.IsFalse(string.IsNullOrEmpty(course.courseId), "the new course has a Course ID");
            Assert.AreEqual(1, course.GetHoleCount(), "one placeholder hole");
        }

        [Test]
        public void Add_to_Scene_places_a_manager_the_kit_template_and_a_course_from_the_prefabs()
        {
            GolfCourse course = MiniGolfInstaller.AddToScene();

            GolfManager manager = Object.FindObjectsOfType<GolfManager>(true).Single();
            CollectionAssert.AreEqual(new[] { course }, manager.courses);
            Assert.IsTrue(IsInstanceOf(manager.kitTemplate, "Player Kit"), "kit template");
            Assert.AreEqual(LayerMask.NameToLayer("MiniGolfBall"), manager.kitTemplate.ball.gameObject.layer);
            Assert.IsTrue(IsInstanceOf(course, "Course"), "course");
            Assert.IsTrue(IsInstanceOf(course.holes[0], "Hole"), "hole");

            GolfPanel station = course.GetComponentsInChildren<GolfPanel>(true).Single(p => p.course == course);
            Assert.IsTrue(IsInstanceOf(station, "Start Station"), "start station");
            Assert.AreSame(manager, station.manager);
            GolfScoreboard board = course.GetComponentInChildren<GolfScoreboard>(true);
            Assert.IsTrue(IsInstanceOf(board, "Scoreboard"), "scoreboard");
            Assert.AreSame(manager, board.manager);
            GolfPanel teePanel = course.holes[0].GetComponentInChildren<GolfPanel>(true);
            Assert.IsTrue(IsInstanceOf(teePanel, "Tee Panel"), "tee panel");
            Assert.AreSame(manager, teePanel.manager);
        }

        [Test]
        public void Add_to_Scenes_placeholder_hole_is_built_from_starter_pieces()
        {
            GolfHole hole = MiniGolfInstaller.AddToScene().holes[0];

            GameObject[] pieces = hole.GetComponentsInChildren<Transform>(true)
                .Select(t => t.gameObject).Where(PrefabUtility.IsAnyPrefabInstanceRoot)
                .Where(go => PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go).StartsWith(MiniGolfPrefabs.PiecesFolder + "/"))
                .ToArray();
            CollectionAssert.IsNotEmpty(pieces, "pieces");
            foreach (Collider c in hole.GetComponentsInChildren<Collider>(true).Where(c => !c.isTrigger && c.GetComponentInParent<GolfPanel>(true) == null))
                Assert.IsTrue(pieces.Any(p => c.transform.IsChildOf(p.transform)), "'" + c.name + "' belongs to a piece");
            CollectionAssert.IsEmpty(MiniGolfValidator.Validate(), "no errors or warnings");
        }

        [Test]
        public void The_start_station_has_a_settings_page_and_the_tee_panel_only_Reset_and_Skip()
        {
            GolfCourse course = MiniGolfInstaller.AddToScene();
            GolfPanel station = course.GetComponentsInChildren<GolfPanel>(true).Single(p => p.course == course);
            Assert.IsNotNull(station.mainPage, "main page");
            Assert.IsNotNull(station.settingsPage, "settings page");

            CollectionAssert.AreEquivalent(
                new[] { GolfPanel.ActStartCourse, GolfPanel.ActResume, GolfPanel.ActShowSettings },
                Actions(station.mainPage));
            CollectionAssert.AreEquivalent(
                new[]
                {
                    GolfPanel.ActToggleSwing, GolfPanel.ActToggleGuide, GolfPanel.ActPutterAuto, GolfPanel.ActPutterLonger,
                    GolfPanel.ActPutterShorter, GolfPanel.ActHeadBigger, GolfPanel.ActHeadSmaller, GolfPanel.ActShowMain,
                },
                Actions(station.settingsPage));
            Assert.IsTrue(station.GetComponentsInChildren<GolfButton>(true).All(b => b.panel == station), "every button presses the station");

            GolfPanel teePanel = course.holes[0].GetComponentInChildren<GolfPanel>(true);
            CollectionAssert.AreEquivalent(new[] { GolfPanel.ActResetBall, GolfPanel.ActSkipHole }, Actions(teePanel.gameObject));
        }

        [Test]
        public void The_start_station_has_a_putter_rack_a_seated_player_can_reach()
        {
            GolfCourse course = MiniGolfInstaller.AddToScene();
            GolfPanel station = course.GetComponentsInChildren<GolfPanel>(true).Single(p => p.course == course);
            Transform rack = course.putterRack;

            Assert.IsNotNull(rack, "the course knows its putter rack");
            Assert.IsTrue(rack.IsChildOf(station.transform), "the rack is part of the start station");
            float ground = station.transform.position.y;
            Assert.That(rack.position.y - ground, Is.InRange(0f, 0.1f), "the putter stands on a low base, so its grip is about one putter-length up");
            Assert.That(Vector3.Angle(rack.up, Vector3.up), Is.LessThan(1f), "the putter stands upright");
            Renderer[] art = rack.GetComponentsInChildren<Renderer>(true);
            CollectionAssert.IsNotEmpty(art, "the rack has art");
            foreach (Renderer r in art)
                Assert.That(r.bounds.max.y - ground, Is.LessThanOrEqualTo(1f), "'" + r.name + "' is within a seated player's reach");
            Bounds board = station.transform.Find("Board").GetComponent<Renderer>().bounds;
            Assert.IsFalse(board.Contains(rack.position + Vector3.up * 0.9f), "a default-length putter on the rack stands clear of the board");
        }

        [Test]
        public void The_putter_can_be_taken_from_a_generous_distance()
        {
            MiniGolfInstaller.AddToScene();
            GolfPutter putter = Object.FindObjectOfType<GolfManager>(true).kitTemplate.putter;
            var pickup = putter.GetComponent<VRC.SDK3.Components.VRCPickup>();

            Assert.That(pickup.proximity, Is.GreaterThanOrEqualTo(1f), "VR");
            Assert.That(putter.desktopGrabRange, Is.GreaterThanOrEqualTo(2f), "desktop, grabbing by looking at it");
        }

        private static int[] Actions(GameObject page)
        {
            return page.GetComponentsInChildren<GolfButton>(true).Select(b => b.action).ToArray();
        }

        [Test]
        public void Add_to_Scene_again_adds_only_another_course()
        {
            GolfCourse first = MiniGolfInstaller.AddToScene();
            GolfCourse second = MiniGolfInstaller.AddToScene();

            Assert.AreEqual(1, Object.FindObjectsOfType<GolfManager>(true).Length, "managers");
            Assert.AreEqual(1, Object.FindObjectsOfType<GolfPlayerKit>(true).Length, "kits");
            GolfManager manager = Object.FindObjectOfType<GolfManager>(true);
            CollectionAssert.AreEqual(new[] { first, second }, manager.courses);
            Assert.AreNotEqual(first.courseId, second.courseId);
            Assert.IsFalse(Footprint(first).Intersects(Footprint(second)), "the new course is placed beside the first");
            Assert.AreEqual("", Errors());
        }

        [Test]
        public void What_Add_to_Scene_places_is_still_there_after_saving_and_reopening_the_scene()
        {
            MiniGolfInstaller.AddToScene();
            MiniGolfInstaller.AddToScene();
            const string path = "Assets/InstallerTestScene.unity";
            try
            {
                EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), path);
                EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

                GolfCourse[] courses = Object.FindObjectOfType<GolfManager>(true).courses;
                Assert.AreEqual(2, courses.Length);
                Assert.AreEqual("Course 2", courses[1].gameObject.name);
                Assert.AreEqual("Course 2", courses[1].courseName);
                Assert.AreEqual("Hole 1", courses[1].holes[0].gameObject.name);
                Assert.IsFalse(Footprint(courses[0]).Intersects(Footprint(courses[1])), "the second course stays beside the first");
                Assert.AreEqual("", Errors());
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void A_new_course_and_the_kit_keep_their_play_values_in_the_scene()
        {
            GolfCourse course = MiniGolfInstaller.AddToScene();
            GolfPlayerKit kit = Object.FindObjectOfType<GolfManager>(true).kitTemplate;

            CollectionAssert.Contains(KeptInScene(course), "layoutVersion");
            CollectionAssert.IsSubsetOf(new[] { "par", "greenSpeed", "cupForgiveness" }, KeptInScene(course.holes[0]));
            CollectionAssert.Contains(KeptInScene(kit.ball), "radius");
            CollectionAssert.Contains(KeptInScene(kit), "freeSwing");
        }

        internal static string[] KeptInScene(Component instance)
        {
            Object source = PrefabUtility.GetCorrespondingObjectFromSource(instance);
            return PrefabUtility.GetPropertyModifications(instance.gameObject)
                .Where(m => m.target == source).Select(m => m.propertyPath).ToArray();
        }

        internal static Bounds Footprint(GolfCourse course)
        {
            Renderer[] renderers = course.GetComponentsInChildren<Renderer>(true);
            Bounds b = renderers[0].bounds;
            foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
