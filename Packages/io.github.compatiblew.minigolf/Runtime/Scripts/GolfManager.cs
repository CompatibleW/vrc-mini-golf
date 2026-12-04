using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// One per scene. Holds every course and the world-wide tuning values.
    /// Nothing here changes at runtime; everything else reads from it.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfManager : UdonSharpBehaviour
    {
        [Header("Courses (filled by Refresh in the inspector)")]
        public GolfCourse[] courses;

        [Header("Player kits")]
        [Tooltip("The kit in the scene that VRChat clones for each player (has a VRCPlayerObject).")]
        public GolfPlayerKit kitTemplate;

        [Header("Rules")]
        [Tooltip("A hole ends at this many strokes and is scored as this number.")]
        public int maxStrokesPerHole = 10;
        [Tooltip("Seconds between sinking a putt and moving to the next tee.")]
        public float sinkAdvanceDelay = 2f;
        [Tooltip("A skipped hole scores max strokes. Off = left blank (casual worlds).")]
        public bool skipScoresMax = true;

        [Header("Putting (VR)")]
        [Tooltip("Ball speed = putter face speed x this.")]
        public float powerMultiplier = 1.5f;
        [Tooltip("Hardest possible putt, metres per second.")]
        public float maxBallSpeed = 8f;
        [Tooltip("Slower swings than this (m/s) are ignored.")]
        public float minHitSpeed = 0.08f;
        [Tooltip("Seconds after a stroke before another can count.")]
        public float hitCooldown = 0.5f;
        [Tooltip("Putter speed is averaged over this many seconds so frame rate doesn't change power.")]
        public float speedWindow = 0.1f;
        [Tooltip("Free swing only: 1 = ball goes where the face points, 0 = where the swing goes.")]
        [Range(0f, 1f)] public float freeSwingFaceWeight = 0.7f;

        [Header("Putting (desktop)")]
        [Tooltip("Seconds for the power meter to go from empty to full.")]
        public float desktopChargeTime = 1.2f;
        [Tooltip("Ball speed at a full meter.")]
        public float desktopMaxBallSpeed = 6.5f;
        [Tooltip("How close a desktop player must stand to their ball to putt.")]
        public float desktopReach = 3f;

        // Values and their sources: docs/research/ball-physics.md
        [Header("Ball: rolling")]
        [Tooltip("Green speed: the rolling resistance of the green, m/s², for every hole that uses the world value. 0.6 ≈ a medium-fast real green (Stimp ~9 ft); 0.46 fast, 0.85 slow. The one honest knob: nothing else slows a rolling ball.")]
        public float rollingDeceleration = GolfBall.DefaultGreenSpeed;
        [Tooltip("Below this speed the ball starts counting toward rest.")]
        public float stopSpeed = GolfBall.DefaultStopSpeed;
        [Tooltip("Seconds below stop speed before the ball is at rest.")]
        public float stopTime = GolfBall.DefaultStopTime;
        [Tooltip("A ball still moving after this many seconds is returned with a penalty.")]
        public float stuckTimeout = GolfBall.DefaultStuckTimeout;
        [Tooltip("A ball this far below its tee is out of bounds.")]
        public float killDepth = 5f;

        [Header("Ball: cup")]
        [Tooltip("Cup forgiveness, for every hole that uses the world value. 1 = physical capture speeds (about 1.3 m/s through the centre for the regulation ball, much less near the rim). Higher is more forgiving.")]
        public float captureForgiveness = GolfBall.DefaultCupForgiveness;
        [Tooltip("Past this fraction of the cup radius off-centre, a too-fast ball that curls around the rim counts as a lip-out; nearer the middle it hops over. Names the event only: the rim catches every ball the same way.")]
        [Range(0f, 1f)] public float lipOutFrom = GolfBall.DefaultLipOutFrom;

        [Header("Ball: walls")]
        [Tooltip("Bounciness used when a wall's collider has no physic material. Each wall's own material bounciness wins (0.6 brick, 0.65 wood, 0.75 rubber).")]
        [Range(0f, 1f)] public float defaultWallRestitution = 0.7f;
        [Tooltip("Sideways speed kept after hitting a wall straight on (a gripping ball comes off a little steeper than a mirror bounce).")]
        [Range(0f, 1f)] public float wallTangentKeep = GolfBall.DefaultWallTangentKeep;
        [Tooltip("Wall friction used for glancing hits when the collider has no material.")]
        public float defaultWallFriction = 0.25f;

        [Header("Putter size")]
        [Tooltip("Auto length = avatar eye height x this.")]
        public float lengthPerEyeHeight = 0.5f;
        public float minLength = 0.3f;
        public float maxLength = 1.6f;
        public float minHeadScale = 0.75f;
        public float maxHeadScale = 1.5f;

        [Header("Aim guide")]
        [Tooltip("Off = nobody in this world can show the aim line.")]
        public bool allowAimGuide = true;
        public float aimGuideLength = 1.2f;

        private void Start()
        {
            // VRChat sets the physics step from the display rate and Udon can't change it;
            // the ball step depends on it, so the log says what this client runs at.
            Debug.Log("[VRC Mini Golf] Physics step (Time.fixedDeltaTime): " + Time.fixedDeltaTime + " s");
        }

        /// <summary>The local player's own kit, or null before VRChat has made it.</summary>
        public GolfPlayerKit GetLocalKit()
        {
            return GetKit(Networking.LocalPlayer);
        }

        public GolfPlayerKit GetKit(VRCPlayerApi player)
        {
            if (player == null || !Utilities.IsValid(player) || kitTemplate == null) return null;
            Component c = Networking.FindComponentInPlayerObjects(player, kitTemplate);
            if (c == null) return null;
            return (GolfPlayerKit)c;
        }

        public int GetCourseIndex(GolfCourse course)
        {
            if (course == null || courses == null) return -1;
            for (int i = 0; i < courses.Length; i++)
            {
                if (courses[i] == course) return i;
            }
            return -1;
        }

        /// <summary>The course whose putter rack is closest to a point, or null if no course has one.</summary>
        public GolfCourse GetCourseWithNearestRack(Vector3 point)
        {
            GolfCourse best = null;
            float bestDist = float.MaxValue;
            if (courses == null) return null;
            foreach (GolfCourse c in courses)
            {
                if (c == null || c.putterRack == null) continue;
                float d = (c.putterRack.position - point).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = c;
                }
            }
            return best;
        }

        /// <summary>The course whose first tee is closest to a point, or null.</summary>
        public GolfCourse GetNearestCourse(Vector3 point)
        {
            GolfCourse best = null;
            float bestDist = float.MaxValue;
            if (courses == null) return null;
            foreach (GolfCourse c in courses)
            {
                if (c == null || c.holes == null || c.holes.Length == 0) continue;
                GolfHole first = c.holes[0];
                if (first == null || first.tee == null) continue;
                float d = (first.tee.position - point).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = c;
                }
            }
            return best;
        }
    }
}
