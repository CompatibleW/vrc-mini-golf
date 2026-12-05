using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The aim guide (#73): drawn on one side of the ball only, from the ball the way the putt
    /// would go, in every input mode. In VR that is the way the putter face points, locked or
    /// not; a backhand putt still works, it just isn't drawn.
    /// </summary>
    public class AimGuideTests
    {
        private static void AreSame(Vector3 expected, Vector3 actual, string message)
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(0.0001f), message + ": expected " + expected + ", was " + actual);
        }

        // ---- VR swing: the face's side -------------------------------------------------------

        [Test]
        public void Unlocked_the_guide_runs_the_way_the_face_points_along_the_ground()
        {
            Vector3 faceForward = new Vector3(0.6f, -0.3f, 0.8f);   // tilted down a little

            AreSame(new Vector3(0.6f, 0f, 0.8f), GolfPutter.SwingAimGuideDirection(faceForward, false, Vector3.zero), "the face's aim");
        }

        [Test]
        public void Unlocked_a_face_tilted_past_its_limit_has_no_guide()
        {
            Vector3 faceDown = Quaternion.Euler(80f, 0f, 0f) * Vector3.forward;

            AreSame(Vector3.zero, GolfPutter.SwingAimGuideDirection(faceDown, false, Vector3.zero), "no aim, no guide");
        }

        [Test]
        public void Locked_the_guide_runs_along_the_locked_line_on_the_faces_side()
        {
            Vector3 locked = Vector3.forward;
            Vector3 faceTurnedABit = Quaternion.Euler(0f, 20f, 0f) * Vector3.forward;   // the face wandered after the lock

            AreSame(Vector3.forward, GolfPutter.SwingAimGuideDirection(faceTurnedABit, true, locked), "along the line, not the face");
        }

        [Test]
        public void Locked_with_the_face_turned_round_the_guide_runs_the_other_way_along_the_line()
        {
            // A backhand: the swing would still putt along the line; the guide shows the face's side only.
            Vector3 locked = Vector3.forward;
            Vector3 faceBackwards = Quaternion.Euler(0f, 170f, 0f) * Vector3.forward;

            AreSame(Vector3.back, GolfPutter.SwingAimGuideDirection(faceBackwards, true, locked), "the face's side");
        }

        [Test]
        public void Locked_with_the_face_tilted_past_its_limit_there_is_no_guide()
        {
            // The face has no side to draw on (#67: a face at the ground or the sky shows no aim guide).
            Vector3 locked = Vector3.right;
            Vector3 faceDown = Quaternion.Euler(85f, 0f, 0f) * Vector3.forward;

            AreSame(Vector3.zero, GolfPutter.SwingAimGuideDirection(faceDown, true, locked), "no aim, no guide");
        }

        // ---- The look: tapered, see-through, as the Player Kit ships it ----------------------

        /// <summary>The aim guide of a new Player Kit from the package's prefab.</summary>
        private static LineRenderer KitGuide()
        {
            var kit = (GameObject)PrefabUtility.InstantiatePrefab(MiniGolfPrefabs.Load(MiniGolfPrefabs.PlayerKit));
            return kit.GetComponent<GolfPlayerKit>().putter.aimGuide;
        }

        [TearDown]
        public void ClearScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test]
        public void The_kits_guide_is_widest_at_the_ball_and_comes_to_a_point()
        {
            LineRenderer guide = KitGuide();
            AnimationCurve width = guide.widthCurve;

            Assert.AreEqual(1f, width.Evaluate(0f), 0.001f, "full width at the ball (the line's start)");
            Assert.AreEqual(0f, width.Evaluate(1f), 0.001f, "a point at the far end");
            Assert.That(width.Evaluate(0.5f), Is.InRange(0.4f, 0.6f), "narrowing evenly along it");
            Assert.That(guide.widthMultiplier, Is.InRange(0.008f, 0.02f), "at the ball, no thinner than the old line and narrower than the ball");
        }

        [Test]
        public void The_kits_guide_is_more_see_through_than_before_but_still_readable()
        {
            float alpha = KitGuide().sharedMaterial.color.a;

            Assert.That(alpha, Is.LessThan(0.75f), "more see-through than the old guide's 0.75");
            Assert.That(alpha, Is.GreaterThanOrEqualTo(0.35f), "still readable on a green and in bright worlds");
        }
    }
}
