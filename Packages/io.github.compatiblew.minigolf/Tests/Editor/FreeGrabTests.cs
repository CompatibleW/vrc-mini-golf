using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Free grab (#67): a VR player holds the putter wherever they grab it, in the pose it had in
    /// their hand at that moment (VRChat's Any orientation); desktop and phone players keep the
    /// fixed grip (#64, VRChat's Grip orientation, see PutterGripTests). A pickup's orientation
    /// is read by each player's own game when they grab, and only the owner grabs their putter,
    /// so the owner's game picks it. Putting, the aim guide and Fit work from wherever the
    /// putter is held.
    /// </summary>
    public class FreeGrabTests
    {
        // ---- Who grabs freely ---------------------------------------------------------------

        [Test]
        public void A_VR_player_holds_the_putter_the_way_they_grabbed_it()
        {
            Assert.AreEqual(VRC_Pickup.PickupOrientation.Any, GolfPutter.GripOrientation(true));
        }

        [Test]
        public void Desktop_and_phone_players_snap_to_the_fixed_grip()
        {
            Assert.AreEqual(VRC_Pickup.PickupOrientation.Grip, GolfPutter.GripOrientation(false));
        }

        // ---- The Player Kit's putter ---------------------------------------------------------

        private GolfPutter PlaceKitPutter()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var kitGo = (GameObject)PrefabUtility.InstantiatePrefab(MiniGolfPrefabs.Load(MiniGolfPrefabs.PlayerKit));
            return kitGo.GetComponent<GolfPlayerKit>().putter;
        }

        private static GolfPutter PrefabPutter()
        {
            return MiniGolfPrefabs.Load(MiniGolfPrefabs.PlayerKit).GetComponent<GolfPlayerKit>().putter;
        }

        [TearDown]
        public void ClearScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test]
        public void In_VR_the_putter_is_held_as_grabbed_and_still_stays_in_the_hand_when_let_go_of()
        {
            GolfPutter putter = PlaceKitPutter();
            putter.UseGrip(true);

            var pickup = putter.GetComponent<VRCPickup>();
            Assert.AreEqual(VRC_Pickup.PickupOrientation.Any, pickup.orientation);
            Assert.IsTrue(VRC_Pickup.IsGlobalAutoHoldPickup(pickup.AutoHold, pickup.orientation),
                "auto hold: no squeezing the grip button the whole round");
        }

        [Test]
        public void On_desktop_and_phone_the_putter_keeps_the_fixed_grip()
        {
            GolfPutter putter = PlaceKitPutter();
            Transform gripPoint = putter.GetComponent<VRCPickup>().ExactGrip;
            putter.UseGrip(false);

            var pickup = putter.GetComponent<VRCPickup>();
            Assert.AreEqual(VRC_Pickup.PickupOrientation.Grip, pickup.orientation);
            Assert.AreSame(gripPoint, pickup.ExactGrip, "the #64 Grip Point");
            Assert.IsTrue(VRC_Pickup.IsGlobalAutoHoldPickup(pickup.AutoHold, pickup.orientation), "auto hold");
        }

        [Test]
        public void In_VR_the_putter_can_be_grabbed_anywhere_from_the_top_of_its_grip_to_its_head()
        {
            GolfPutter putter = PlaceKitPutter();
            putter.UseGrip(true);
            foreach (float length in new[] { 0.5f, 1.2f, 2f })
            {
                putter.ApplyRemoteSize(length, 1f);
                Physics.SyncTransforms();
                Bounds grab = putter.GetComponent<BoxCollider>().bounds;
                Vector3 top = putter.transform.position;

                Assert.IsTrue(grab.Contains(top + Vector3.down * 0.02f), "high, at the top of the grip (" + length + " m)");
                Assert.IsTrue(grab.Contains(top + Vector3.down * (length * 0.5f)), "half way down the shaft (" + length + " m)");
                Assert.IsTrue(grab.Contains(putter.head.position + Vector3.up * 0.01f), "low, at the head (" + length + " m)");
                Assert.GreaterOrEqual(grab.min.y, putter.head.position.y - 0.05f, "not reaching below the head (" + length + " m)");
            }
        }

        [Test]
        public void On_desktop_and_phone_the_grab_area_stays_on_the_grip()
        {
            GolfPutter putter = PlaceKitPutter();
            putter.UseGrip(true);
            putter.UseGrip(false);
            putter.ApplyRemoteSize(1.2f, 1f);

            BoxCollider grab = putter.GetComponent<BoxCollider>();
            BoxCollider asShipped = PrefabPutter().GetComponent<BoxCollider>();
            Assert.AreEqual(asShipped.center, grab.center);
            Assert.AreEqual(asShipped.size, grab.size);
        }

        // ---- Where the hand holds it ---------------------------------------------------------

        [Test]
        public void The_grabbed_point_is_how_far_down_the_shaft_the_hand_closed()
        {
            // Upright putter, its top 1 m up; the hand 40 cm lower and 3 cm off to the side.
            Assert.AreEqual(0.4f, GolfPutter.GrabbedFromTop(new Vector3(0f, 1f, 0f), Vector3.down, new Vector3(0.03f, 0.6f, 0f), 0.9f), 1e-4f);
        }

        [Test]
        public void The_grabbed_point_is_the_same_however_the_putter_is_turned()
        {
            Vector3 top = new Vector3(2f, 1f, -1f);
            Vector3 leaning = new Vector3(0f, -1f, 1f).normalized;
            Vector3 aside = new Vector3(1f, 0f, 0f);
            Assert.AreEqual(0.3f, GolfPutter.GrabbedFromTop(top, leaning, top + leaning * 0.3f + aside * 0.02f, 0.9f), 1e-4f, "leaning 45 degrees");
            Assert.AreEqual(0.25f, GolfPutter.GrabbedFromTop(top, Vector3.right, top + new Vector3(0.25f, 0.02f, -0.01f), 0.9f), 1e-4f, "lying level");
            Assert.AreEqual(0.7f, GolfPutter.GrabbedFromTop(top, Vector3.up, top + Vector3.up * 0.7f, 0.9f), 1e-4f, "upside down");
        }

        [Test]
        public void A_hand_past_either_end_of_the_putter_holds_that_end()
        {
            Vector3 top = new Vector3(0f, 1f, 0f);
            Assert.AreEqual(0f, GolfPutter.GrabbedFromTop(top, Vector3.down, top + Vector3.up * 0.05f, 0.9f), 1e-4f, "above the top");
            Assert.AreEqual(0.9f, GolfPutter.GrabbedFromTop(top, Vector3.down, top + Vector3.down * 1.1f, 0.9f), 1e-4f, "below the head");
        }

        // ---- Fit from where the hand holds it ------------------------------------------------

        [Test]
        public void Fit_measures_from_where_a_VR_player_grabbed_the_putter()
        {
            // Grabbed 40 cm down the shaft, the hand 0.8 m above the feet, leaning 20 degrees:
            // 0.851 m of shaft below the hand, and the 0.4 m above it.
            float grip = GolfPutter.FitGripFromTop(true, true, 0.4f);
            Assert.AreEqual(0.4f, grip, 1e-6f);
            Assert.AreEqual(1.2513f, GolfPutter.FitLength(0.8f, grip, 20f), 1e-3f);
        }

        [Test]
        public void Fit_measures_from_the_fixed_grip_on_desktop_and_phone()
        {
            Assert.AreEqual(0.06f, GolfPutter.FitGripFromTop(true, false, 0.4f), 1e-6f, "the fixed grip, 6 cm below the top");
        }

        [Test]
        public void Fit_without_the_putter_in_hand_expects_it_held_at_the_grip()
        {
            Assert.AreEqual(0.06f, GolfPutter.FitGripFromTop(false, true, 0.4f), 1e-6f, "the fixed grip, 6 cm below the top");
        }

        // ---- Aim and strike for any pose ----------------------------------------------------

        [Test]
        public void A_face_leaning_or_turned_in_the_hand_aims_the_way_it_points_along_the_ground()
        {
            AssertDirection(Vector3.forward, GolfPutter.FaceAim(Vector3.forward), "level");
            AssertDirection(Vector3.forward, GolfPutter.FaceAim(new Vector3(0f, -0.5f, 0.866f)), "tilted 30 degrees down");
            AssertDirection(Vector3.forward, GolfPutter.FaceAim(new Vector3(0f, 0.9f, 0.4f)), "tilted 66 degrees up");
            AssertDirection(new Vector3(1f, 0f, 1f).normalized, GolfPutter.FaceAim(new Vector3(1f, -1f, 1f)), "diagonal, tilted down");
        }

        [Test]
        public void A_face_pointing_at_the_ground_or_the_sky_has_no_aim()
        {
            Assert.AreEqual(Vector3.zero, GolfPutter.FaceAim(Vector3.down), "straight down");
            Assert.AreEqual(Vector3.zero, GolfPutter.FaceAim(new Vector3(0.1f, -1f, 0f)), "84 degrees down");
            Assert.AreEqual(Vector3.zero, GolfPutter.FaceAim(new Vector3(0f, 1f, 0.15f)), "81 degrees up");
        }

        private static Vector3 Launch(Vector3 faceForward)
        {
            // A free swing straight along +Z at 2 m/s, the face sweeping into the ball.
            return GolfPutter.SwingLaunch(new Vector3(0f, 0f, 2f), new Vector3(0f, 0f, 0.1f), faceForward, false, Vector3.zero,
                0.5f, 0.1f, 1f, 10f);
        }

        [Test]
        public void A_swing_putts_the_same_however_far_the_putter_leans_in_the_hand()
        {
            Vector3 face = new Vector3(0.3f, 0f, 1f).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, face);
            Vector3 level = Launch(face);
            Assert.AreNotEqual(Vector3.zero, level);
            foreach (float lean in new[] { -60f, -20f, 20f, 60f })
            {
                Vector3 leaning = Launch(Quaternion.AngleAxis(lean, right) * face);
                Assert.Less((leaning - level).magnitude, 1e-4f, "leaning " + lean + " degrees: " + leaning + " vs " + level);
            }
        }

        [Test]
        public void A_swing_with_the_face_pointing_at_the_ground_goes_along_the_swing()
        {
            Vector3 launch = Launch(new Vector3(0.1f, -1f, 0f));
            AssertDirection(Vector3.forward, launch.normalized, "along the swing");
        }

        private static void AssertDirection(Vector3 expected, Vector3 actual, string what)
        {
            Assert.Less((actual - expected).magnitude, 1e-3f, what + ": was " + actual);
        }
    }
}
