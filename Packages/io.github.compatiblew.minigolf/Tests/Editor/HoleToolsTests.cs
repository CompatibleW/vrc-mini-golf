using System.Linq;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDKBase.Editor.BuildPipeline;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>The course and hole inspector buttons, and the lists kept in step with the hierarchy.</summary>
    public class HoleToolsTests
    {
        private GolfCourse course;
        private Vector3 groundTop;

        [SetUp]
        public void CourseAndGround()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            course = MiniGolfInstaller.AddToScene();
            // A raised slab well away from the course: the creator's own geometry.
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = new Vector3(40f, 0.25f, 0f);
            ground.transform.localScale = new Vector3(6f, 0.5f, 10f);
            groundTop = new Vector3(40f, 0.5f, 0f);
        }

        [TearDown]
        public void ClearScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test]
        public void Add_Hole_adds_the_working_parts_as_the_last_hole_with_no_validator_errors()
        {
            GolfHole hole = GolfHoleTools.AddHole(course, groundTop + Vector3.up * 0.3f);

            Assert.AreEqual("", InstallerTests.Errors());
            Assert.IsTrue(InstallerTests.IsInstanceOf(hole, "Hole"));
            Assert.AreEqual(2, course.GetHoleCount());
            Assert.AreSame(hole, course.holes[1]);
            Assert.AreEqual("Hole 2", hole.gameObject.name);
            Assert.IsNotNull(hole.tee);
            Assert.IsNotNull(hole.cup);
            Assert.AreEqual(1, hole.bounds.Length);
            Assert.IsTrue(hole.bounds[0].isTrigger);
            GolfPanel teePanel = hole.GetComponentInChildren<GolfPanel>(true);
            Assert.IsTrue(InstallerTests.IsInstanceOf(teePanel, "Tee Panel"));
            StringAssert.StartsWith("Hole 2   Par " + hole.par, teePanel.titleText.text);
        }

        [Test]
        public void Add_Hole_puts_the_tee_and_cup_on_the_surface_under_the_focus_point()
        {
            GolfHole hole = GolfHoleTools.AddHole(course, groundTop + Vector3.up * 0.3f);

            Assert.AreEqual(groundTop.y, hole.tee.position.y, 0.001f);
            Assert.AreEqual(groundTop.y, hole.cup.position.y, 0.001f);
            Assert.AreEqual(groundTop.x, hole.transform.position.x, 0.001f);
            Assert.AreEqual(groundTop.z, hole.transform.position.z, 0.001f);
        }

        [Test]
        public void Snap_to_surface_drops_the_tee_and_cup_onto_the_ground()
        {
            GolfHole hole = GolfHoleTools.AddHole(course, groundTop);
            hole.tee.position += Vector3.up * 0.2f;
            hole.cup.position += Vector3.down * 0.03f;

            GolfHoleTools.SnapToSurface(hole);

            Assert.AreEqual(groundTop.y, hole.tee.position.y, 0.001f);
            Assert.AreEqual(groundTop.y, hole.cup.position.y, 0.001f);
        }

        [Test]
        public void Snap_to_surface_centres_a_cup_put_anywhere_on_a_dished_cup_in_its_dish()
        {
            // A Dished Cup on the slab, turned, its dish's centre 1 m in from its pivot.
            GameObject dish = MiniGolfPrefabs.InstantiatePiece(MiniGolfPrefabs.Pieces.DishedCup, null, "Add piece");
            dish.transform.SetPositionAndRotation(groundTop + new Vector3(1f, 0f, 0f), Quaternion.Euler(0f, 270f, 0f));
            Vector3 centre = groundTop;
            GolfHole hole = GolfHoleTools.AddHole(course, groundTop + new Vector3(-1.5f, 0f, 2f));
            Vector3 tee = hole.tee.position;

            foreach (Vector3 near in new[] { new Vector3(0.2f, 0.05f, -0.1f), new Vector3(-0.6f, 0f, 0.7f), new Vector3(0f, -0.04f, 0f) })
            {
                hole.cup.position = centre + near;
                GolfHoleTools.SnapToSurface(hole);

                Vector3 spot = dish.transform.Find(MiniGolfPrefabs.Pieces.CupSpot).position;
                Assert.That(Vector3.Distance(spot, hole.cup.position), Is.LessThan(1e-4f), "on the dish's cup spot, from " + near);
                Assert.That(Mathf.Abs(spot.x - centre.x) + Mathf.Abs(spot.z - centre.z), Is.LessThan(1e-4f), "the dish's centre");
            }
            Assert.That(Vector3.Distance(tee, hole.tee.position), Is.LessThan(1e-4f), "the tee stays where it was");
        }

        [Test]
        public void Add_Hazard_adds_a_trigger_to_the_holes_hazards()
        {
            GolfHole hole = course.holes[0];

            Collider hazard = GolfHoleTools.AddHazard(hole);

            Assert.IsTrue(hazard.isTrigger);
            Assert.IsTrue(hazard.transform.IsChildOf(hole.transform));
            CollectionAssert.AreEqual(new[] { hazard }, hole.hazards);
            Assert.AreEqual("", InstallerTests.Errors());
        }

        [Test]
        public void Hierarchy_order_is_hole_order()
        {
            GolfHole first = course.holes[0];
            GolfHole second = GolfHoleTools.AddHole(course, groundTop);

            second.transform.SetSiblingIndex(first.transform.GetSiblingIndex());
            GolfRefresh.RefreshAll();

            CollectionAssert.AreEqual(new[] { second, first }, course.holes);
            Assert.AreEqual("Hole 1", second.gameObject.name);
            Assert.AreEqual(0, second.holeIndex);
            StringAssert.StartsWith("Hole 1   Par", second.GetComponentInChildren<GolfPanel>(true).titleText.text);
        }

        [Test]
        public void A_deleted_hole_leaves_the_list_on_refresh()
        {
            GolfHole second = GolfHoleTools.AddHole(course, groundTop);

            Object.DestroyImmediate(second.gameObject);
            GolfRefresh.RefreshAll();

            Assert.AreEqual(1, course.GetHoleCount());
            Assert.AreEqual("", InstallerTests.Errors());
        }

        [Test]
        public void The_lists_are_refreshed_before_a_build()
        {
            GolfHole second = GolfHoleTools.AddHole(course, groundTop);
            second.transform.SetSiblingIndex(course.holes[0].transform.GetSiblingIndex());

            bool build = new GolfRefreshBeforeBuild().OnBuildRequested(VRCSDKRequestedBuildType.Scene);

            Assert.IsTrue(build);
            Assert.AreSame(second, course.holes[0]);
        }

        [Test]
        public void A_new_hole_keeps_its_play_values_in_the_scene()
        {
            GolfHole hole = GolfHoleTools.AddHole(course, groundTop);

            CollectionAssert.IsSubsetOf(new[] { "par", "cupRadius", "useWorldGreenSpeed", "greenSpeed", "useWorldCupForgiveness", "cupForgiveness" },
                InstallerTests.KeptInScene(hole));
        }
    }
}
