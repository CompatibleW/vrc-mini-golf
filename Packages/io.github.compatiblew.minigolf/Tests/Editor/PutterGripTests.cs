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
    /// The Player Kit's putter as VRChat holds it. VRChat's Grip orientation (VRC Pickup docs,
    /// "Orientation: Grip") lines the Exact Grip up with the hand: not in VR its +X faces down
    /// and +Z forward; in VR its +X faces forward and +Z up, then the pickup is pitched forward
    /// 30 degrees. Both hands use those two axes; only the side-to-side axis (+Y) is mirrored.
    /// </summary>
    public class PutterGripTests
    {
        private static readonly Quaternion DesktopHand = Quaternion.LookRotation(Vector3.forward, Vector3.right);
        private static readonly Quaternion VrHand = Quaternion.Euler(30f, 0f, 0f) * Quaternion.LookRotation(Vector3.up, Vector3.right);

        private GolfPutter putter;

        [SetUp]
        public void PlaceKit()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var kitGo = (GameObject)PrefabUtility.InstantiatePrefab(MiniGolfPrefabs.Load(MiniGolfPrefabs.PlayerKit));
            putter = kitGo.GetComponent<GolfPlayerKit>().putter;
        }

        [TearDown]
        public void ClearScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        /// <summary>The pickup's Exact Grip, checked to be the one VRChat uses (Grip orientation).</summary>
        private Transform ExactGrip()
        {
            var pickup = putter.GetComponent<VRCPickup>();
            Assert.AreEqual(VRC_Pickup.PickupOrientation.Grip, pickup.orientation);
            Assert.IsNotNull(pickup.ExactGrip, "Exact Grip");
            return pickup.ExactGrip;
        }

        /// <summary>The Exact Grip's rotation within the putter.</summary>
        private Quaternion GripInPutter()
        {
            return Quaternion.Inverse(putter.transform.rotation) * ExactGrip().rotation;
        }

        /// <summary>From the Exact Grip (where the hand goes) to the head, within the putter.</summary>
        private Vector3 GripToHeadInPutter()
        {
            Transform root = putter.transform;
            return root.InverseTransformPoint(putter.head.position) - root.InverseTransformPoint(ExactGrip().position);
        }

        private Vector3 FaceInPutter()
        {
            return putter.transform.InverseTransformDirection(putter.face.forward);
        }

        /// <summary>The putter's rotation once VRChat has lined its Exact Grip up with this hand.</summary>
        private Quaternion HeldRotation(Quaternion hand)
        {
            return hand * Quaternion.Inverse(GripInPutter());
        }

        private Vector3 HandToHead(Quaternion hand)
        {
            return HeldRotation(hand) * GripToHeadInPutter();
        }

        private Vector3 FaceDirection(Quaternion hand)
        {
            return HeldRotation(hand) * FaceInPutter();
        }

        [Test]
        public void On_desktop_the_held_putter_hangs_straight_down_from_the_hand_with_the_face_forward()
        {
            Vector3 toHead = HandToHead(DesktopHand);

            Assert.Less(Vector3.Angle(toHead, Vector3.down), 1f, "head straight below the hand, was " + toHead);
            Assert.Greater(toHead.magnitude, 0.5f, "the hand is on the grip, a shaft's length from the head");
            Assert.Less(Vector3.Angle(FaceDirection(DesktopHand), Vector3.forward), 1f, "face towards where the player looks");
        }

        [Test]
        public void In_VR_the_held_putter_runs_down_and_ahead_from_the_hand()
        {
            Vector3 toHead = HandToHead(VrHand);

            Assert.Less(toHead.y, -0.4f * toHead.magnitude, "head below the hand, was " + toHead);
            Assert.Greater(toHead.z, 0f, "head ahead of the hand, was " + toHead);
            Assert.Less(Mathf.Abs(toHead.x), 0.01f, "not off to one side, was " + toHead);
        }

        [Test]
        public void The_fixed_grip_holds_the_putter_where_Fit_expects_the_hand()
        {
            // Fit lengthens the putter by the stretch above the hand, so the head reaches the ground.
            float below = putter.transform.InverseTransformPoint(ExactGrip().position).y;
            Assert.AreEqual(-GolfPutter.FixedGripFromTop, below, 1e-4f);
        }

        [Test]
        public void Either_hand_holds_it_the_same_way_up()
        {
            // VRChat mirrors only the Exact Grip's side-to-side axis (+Y) between the hands, so
            // the shaft and the face must not lean along it or one hand holds the putter upside down.
            Quaternion putterToGrip = Quaternion.Inverse(GripInPutter());
            Vector3 shaft = putterToGrip * GripToHeadInPutter();
            Vector3 face = putterToGrip * FaceInPutter();

            Assert.Less(Mathf.Abs(shaft.normalized.y), 0.01f, "shaft along the grip's side-to-side axis, was " + shaft);
            Assert.Less(Mathf.Abs(face.y), 0.01f, "face along the grip's side-to-side axis, was " + face);
        }
    }
}
