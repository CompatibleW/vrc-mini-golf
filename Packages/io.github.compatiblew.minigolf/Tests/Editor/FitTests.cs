using System.Linq;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Fit (ADR-0005): the putter's length set from where the player holds their hand, sitting
    /// or standing, kept as a proportion of eye height so it follows avatar size afterwards.
    /// Auto is 0.5 of eye height. Lengths are measured along the straight shaft, from the top
    /// of the putter to the bottom of its head.
    /// </summary>
    public class FitTests
    {
        private const float Min = 0.1f;
        private const float Max = 2f;
        private const float WorldAuto = 0.5f;

        // ---- Fit from the hand ------------------------------------------------------------

        [Test]
        public void Fit_makes_a_putter_hanging_straight_down_from_the_hand_reach_the_ground()
        {
            // Hand 0.8 m above the feet, held 6 cm below the putter's top: 0.86 m along the shaft.
            Assert.AreEqual(0.86f, GolfPutter.FitLength(0.8f, 0.06f, 0f), 1e-4f);
        }

        [Test]
        public void Fit_allows_for_a_putter_leaning_out_from_the_hand()
        {
            // At 20 degrees from upright, 0.8 m of height takes 0.851 m of shaft.
            Assert.AreEqual(0.9113f, GolfPutter.FitLength(0.8f, 0.06f, 20f), 1e-3f);
        }

        [Test]
        public void A_hand_at_or_below_the_feet_fits_nothing()
        {
            Assert.AreEqual(0f, GolfPutter.FitLength(0f, 0.06f, 0f));
            Assert.AreEqual(0f, GolfPutter.FitLength(-0.2f, 0.06f, 20f));
        }

        [Test]
        public void Fit_measures_the_hand_holding_the_putter_or_else_the_lower_hand()
        {
            Assert.AreEqual(0.9f, GolfPutter.FitHandHeight(0.7f, 0.9f, GolfPutter.HandRight), "the hand holding it");
            Assert.AreEqual(0.7f, GolfPutter.FitHandHeight(0.7f, 0.9f, GolfPutter.HandLeft), "the hand holding it");
            Assert.AreEqual(0.6f, GolfPutter.FitHandHeight(1.2f, 0.6f, GolfPutter.HandNone), "not held: the lower hand");
        }

        // ---- Kept as a proportion of eye height ---------------------------------------------

        [Test]
        public void A_fitted_length_is_kept_as_a_proportion_of_eye_height()
        {
            Assert.AreEqual(0.55f, GolfPutter.LengthPerEyeHeight(0.88f, 1.6f), 1e-4f);
        }

        [Test]
        public void With_no_eye_height_there_is_no_proportion()
        {
            Assert.AreEqual(0f, GolfPutter.LengthPerEyeHeight(0.88f, 0f));
        }

        [Test]
        public void A_fitted_length_follows_the_avatar_when_its_eye_height_changes()
        {
            float fit = 0.55f;
            Assert.AreEqual(0.88f, GolfPutter.PutterLength(false, fit, 0.9f, WorldAuto, 1.6f, Min, Max), 1e-4f, "as fitted");
            Assert.AreEqual(0.44f, GolfPutter.PutterLength(false, fit, 0.9f, WorldAuto, 0.8f, Min, Max), 1e-4f, "a smaller avatar");
            Assert.AreEqual(1.1f, GolfPutter.PutterLength(false, fit, 0.9f, WorldAuto, 2f, Min, Max), 1e-4f, "scaled up");
        }

        [Test]
        public void Auto_is_half_the_eye_height_whatever_was_fitted()
        {
            Assert.AreEqual(0.8f, GolfPutter.PutterLength(true, 0.3f, 0.9f, WorldAuto, 1.6f, Min, Max), 1e-4f);
            Assert.AreEqual(0.5f, GolfPutter.PutterLength(true, 0f, 0.9f, WorldAuto, 1f, Min, Max), 1e-4f);
        }

        [Test]
        public void The_length_stays_within_the_world_limits()
        {
            Assert.AreEqual(Max, GolfPutter.PutterLength(true, 0f, 0.9f, WorldAuto, 6f, Min, Max), 1e-4f, "a giant");
            Assert.AreEqual(Min, GolfPutter.PutterLength(false, 0.5f, 0.9f, WorldAuto, 0.1f, Min, Max), 1e-4f, "a tiny avatar");
            Assert.AreEqual(Max, GolfPutter.PutterLength(false, 0f, 3f, WorldAuto, 1.6f, Min, Max), 1e-4f, "a fixed length");
        }

        [Test]
        public void A_fixed_length_from_before_Fit_stays_fixed()
        {
            // A length saved before Fit, with nothing fitted: it doesn't follow the avatar.
            Assert.AreEqual(1.15f, GolfPutter.PutterLength(false, 0f, 1.15f, WorldAuto, 1.6f, Min, Max), 1e-4f);
            Assert.AreEqual(1.15f, GolfPutter.PutterLength(false, 0f, 1.15f, WorldAuto, 0.8f, Min, Max), 1e-4f);
        }

        [Test]
        public void With_no_eye_height_yet_the_putter_keeps_its_fixed_length()
        {
            Assert.AreEqual(0.9f, GolfPutter.PutterLength(true, 0f, 0.9f, WorldAuto, 0f, Min, Max), 1e-4f, "auto");
            Assert.AreEqual(0.9f, GolfPutter.PutterLength(false, 0.55f, 0.9f, WorldAuto, 0f, Min, Max), 1e-4f, "fitted");
        }

        [Test]
        public void Longer_and_Shorter_fine_tune_a_length_that_still_follows_the_avatar()
        {
            // 0.8 m on a 1.6 m avatar, 5 cm longer: 0.85 m, kept as a proportion.
            float fit = GolfPutter.NudgedLengthPerEyeHeight(0.8f, 0.05f, 1.6f, Min, Max);
            Assert.AreEqual(0.85f, GolfPutter.PutterLength(false, fit, 0.9f, WorldAuto, 1.6f, Min, Max), 1e-4f, "5 cm longer");
            Assert.AreEqual(0.425f, GolfPutter.PutterLength(false, fit, 0.9f, WorldAuto, 0.8f, Min, Max), 1e-4f, "then a half-size avatar");
            Assert.AreEqual(Min / 1.6f, GolfPutter.NudgedLengthPerEyeHeight(0.12f, -0.05f, 1.6f, Min, Max), 1e-4f, "never shorter than the limit");
        }

        // ---- On the start station -----------------------------------------------------------

        [Test]
        public void The_start_stations_main_page_has_a_plainly_labelled_Fit_button_a_seated_player_can_reach()
        {
            UploadedLayouts.FilePath = FileUtil.GetUniqueTempPathInProject();
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                GolfCourse course = MiniGolfInstaller.AddToScene();
                GolfPanel station = course.GetComponentsInChildren<GolfPanel>(true).Single(p => p.course == course);
                GolfButton[] buttons = station.mainPage.GetComponentsInChildren<GolfButton>(true);
                GolfButton fit = buttons.Single(b => b.action == GolfPanel.ActFit);
                Assert.AreSame(station, fit.panel, "presses the station");

                TextMeshPro label = station.mainPage.GetComponentsInChildren<TextMeshPro>(true).Single(t => t.name == "Label Fit");
                StringAssert.Contains("Fit putter", label.text);
                StringAssert.Contains("to your hand", label.text);
                StringAssert.Contains("sitting or standing", label.text);
                Physics.SyncTransforms();
                Bounds box = fit.GetComponent<Collider>().bounds;
                Assert.IsTrue(box.Contains(new Vector3(label.transform.position.x, label.transform.position.y, box.center.z)), "the label is on its button");
                Assert.That(box.center.y - station.transform.position.y, Is.LessThanOrEqualTo(1f), "low on the board, within a seated player's reach");
                foreach (GolfButton other in buttons)
                {
                    if (other == fit) continue;
                    Bounds b = other.GetComponent<Collider>().bounds;
                    Assert.IsFalse(box.min.x < b.max.x && b.min.x < box.max.x && box.min.y < b.max.y && b.min.y < box.max.y, "clear of " + other.name);
                }
            }
            finally
            {
                FileUtil.DeleteFileOrDirectory(UploadedLayouts.FilePath);
                UploadedLayouts.FilePath = UploadedLayouts.ProjectFile;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        [Test]
        public void While_Fit_counts_down_the_station_says_where_to_hold_the_hand()
        {
            string text = GolfPanel.FitText(3, 0f);
            StringAssert.Contains("3", text);
            StringAssert.Contains("hold your hand where you grip the putter", text);
            Assert.That(text.Length, Is.LessThanOrEqualTo(55), "one line of the station's text");
        }

        [Test]
        public void Once_fitted_the_station_says_the_new_length()
        {
            StringAssert.Contains("86 cm", GolfPanel.FitText(0, 0.86f));
        }

        [Test]
        public void A_fit_that_could_not_measure_says_so()
        {
            StringAssert.Contains("try again", GolfPanel.FitText(0, -1f));
        }

        [Test]
        public void With_no_fit_under_way_the_station_says_nothing_about_it()
        {
            Assert.AreEqual("", GolfPanel.FitText(0, 0f));
        }

        // ---- World limits -------------------------------------------------------------------

        [Test]
        public void A_new_world_allows_putters_from_10_cm_to_2_m_and_heads_from_75_to_150_percent()
        {
            var manager = new GameObject("Manager").AddComponent<GolfManager>();
            try
            {
                Assert.AreEqual(0.1f, manager.minLength, 1e-6f, "shortest");
                Assert.AreEqual(2f, manager.maxLength, 1e-6f, "longest");
                Assert.AreEqual(0.5f, manager.lengthPerEyeHeight, 1e-6f, "Auto: half the eye height");
                Assert.AreEqual(0.75f, manager.minHeadScale, 1e-6f, "smallest head");
                Assert.AreEqual(1.5f, manager.maxHeadScale, 1e-6f, "largest head");
            }
            finally
            {
                Object.DestroyImmediate(manager.gameObject);
            }
        }
    }
}
