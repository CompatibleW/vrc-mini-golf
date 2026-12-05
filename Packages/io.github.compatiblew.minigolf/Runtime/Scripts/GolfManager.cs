using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// One per scene. Holds every course and the world-wide tuning values.
    /// Nothing here changes at runtime; everything else reads from it.
    /// </summary>
    [HelpURL("https://github.com/CompatibleW/vrc-mini-golf/blob/main/Packages/io.github.compatiblew.minigolf/Documentation~/course-settings.md#world-settings")]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfManager : UdonSharpBehaviour
    {
        [Header("Courses (kept in step with the hierarchy)")]
        [Tooltip("Every course in the world, in hierarchy order. Kept up to date for you on every hierarchy change and before every build: don't edit it.")]
        public GolfCourse[] courses;

        [Header("Player kits")]
        [Tooltip("The kit in the scene that VRChat clones for each player (has a VRCPlayerObject).")]
        public GolfPlayerKit kitTemplate;

        [Header("Cosmetics")]
        [Tooltip("The world's catalog: the colours, patterns, trails and putter heads every player can pick. One per world; Add to Scene places it.")]
        public GolfCatalog catalog;
        [Tooltip("Off = the catalog's trail slot is off in this world: no ball draws a trail and the cosmetics page leaves the slot out. Players' saved trail choices are kept.")]
        public bool allowTrails = true;

        [Header("Sound")]
        [Tooltip("The world's sound set: the clips for every moment that has a sound. A course can use its own instead. Empty: the game is silent. Add to Scene places one with the starter sounds.")]
        public GolfSoundSet soundSet;
        [Tooltip("How loud the whole game plays in this world, 0 to 1. Each player can turn it down further with their own volume.")]
        [Range(0f, 1f)] public float masterVolume = 1f;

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
        [Tooltip("Ball speed at a full meter, and with the Putt panel's power slider at full.")]
        public float desktopMaxBallSpeed = 6.5f;
        [Tooltip("How close a desktop or phone player must stand to their ball to putt (and for the Putt panel to show), metres.")]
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
        [Tooltip("Bounciness when the ball hits a collider with no surface, such as your own geometry before you give it one. A surface's own bounciness wins: the shipped Wall 0.65 and Bumper 0.75 (the Green is ground, so the ball never bounces off it).")]
        [Range(0f, 1f)] public float defaultWallRestitution = 0.7f;
        [Tooltip("Sideways speed kept after hitting a wall straight on (a gripping ball comes off a little steeper than a mirror bounce).")]
        [Range(0f, 1f)] public float wallTangentKeep = GolfBall.DefaultWallTangentKeep;
        [Tooltip("Wall friction used for glancing hits when the wall's collider has no surface.")]
        public float defaultWallFriction = 0.25f;

        [Header("Other players' balls")]
        [Tooltip("Replay distance, metres: another player's putt is replayed with physics only when their ball is this close to you; farther away it skips the roll and appears where it comes to rest. Your own ball always rolls. 0 replays no one else's. Raise it in a world with long sightlines (a balcony over the course); lower it to save frame rate.")]
        [Min(0f)] public float replayDistance = GolfBall.DefaultReplayDistance;

        [Header("Flag")]
        [Tooltip("Flag hide distance, metres: on each player's own screen, a hole's flag fades out while their own ball is this close to its cup, so it doesn't block the last putt, and fades back in when the ball leaves or the hole is finished. Other players' balls never hide it. 0 = flags never hide.")]
        [Min(0f)] public float flagHideDistance = GolfHole.DefaultFlagHideDistance;

        [Header("Putter size")]
        [Tooltip("Auto length = avatar eye height x this. A player's Fit replaces it with their own share of their eye height; both follow the avatar's size.")]
        public float lengthPerEyeHeight = 0.5f;
        [Tooltip("Shortest putter a player can have (Auto, Fit or Shorter), metres.")]
        public float minLength = 0.1f;
        [Tooltip("Longest putter a player can have (Auto, Fit or Longer), metres.")]
        public float maxLength = 2f;
        [Tooltip("Smallest putter head, as a scale (the player sets it by hand).")]
        public float minHeadScale = 0.75f;
        [Tooltip("Largest putter head, as a scale (the player sets it by hand).")]
        public float maxHeadScale = 1.5f;

        [Header("Aim guide")]
        [Tooltip("Off = nobody in this world can show the aim guide.")]
        public bool allowAimGuide = true;
        [Tooltip("The aim guide's full length, metres. With a power meter or a Putt panel slider it shows the power, reaching this length at full power.")]
        public float aimGuideLength = 1.2f;

        private void Start()
        {
            // VRChat sets the physics step from the display rate and Udon can't change it;
            // the ball step depends on it, so the log says what this client runs at.
            Debug.Log("[VRC Mini Golf] Physics step (Time.fixedDeltaTime): " + Time.fixedDeltaTime + " s");
        }

        // ---- Sound and haptics (local player) --------------------------------

        // The local player's own volume setting: everything they hear plays at it, other
        // players' balls included. Their kit sets it.
        private float listenerVolume = 1f;

        /// <summary>The local player's kit: the volume they hear the game at (0 to 1).</summary>
        public void SetListenerVolume(float value) { listenerVolume = Mathf.Clamp01(value); }

        // The local player's own setting: whether other players' balls draw their trails. Their
        // kit sets it; a ball reads it when it starts to roll.
        private bool showOtherTrails = true;

        /// <summary>The local player's kit: whether they see other players' trails.</summary>
        public void SetShowOtherTrails(bool value) { showOtherTrails = value; }

        /// <summary>Whether the local player sees other players' trails.</summary>
        public bool ShowsOtherTrails() { return showOtherTrails; }

        /// <summary>How loud a sound of this volume (0 to 1) plays for the local player: the master volume, their volume, and its own.</summary>
        public float LoudnessFor(float soundVolume)
        {
            return GolfSoundSet.Loudness(masterVolume, listenerVolume, soundVolume);
        }

        /// <summary>How strong a putt launched at this velocity was, 0 to 1: a full meter or Putt panel slider is full strength.</summary>
        public float PuttStrength(Vector3 launch)
        {
            return GolfSoundSet.StrengthOf(launch.magnitude, desktopMaxBallSpeed);
        }

        // The hand the local player last pressed Use with, and when: in VR, that is the hand
        // that pressed a panel button (Interact says nothing about the hand).
        private VRC_Pickup.PickupHand lastUseHand = VRC_Pickup.PickupHand.None;
        private float lastUseTime = -1f;

        /// <summary>Seconds a Use press still counts as the one that pressed a panel button.</summary>
        public const float PressHandWindow = 0.5f;

        public override void InputUse(bool value, UdonInputEventArgs args)
        {
            if (!value) return;
            lastUseHand = args.handType == HandType.LEFT ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right;
            lastUseTime = Time.time;
        }

        /// <summary>The hand that pressed a panel button now: the one that last pressed Use, if it did so just now; otherwise the right hand.</summary>
        public static VRC_Pickup.PickupHand PressingHand(VRC_Pickup.PickupHand lastUse, float lastUseAt, float now)
        {
            bool recent = lastUse != VRC_Pickup.PickupHand.None && now - lastUseAt <= PressHandWindow;
            return recent ? lastUse : VRC_Pickup.PickupHand.Right;
        }

        /// <summary>The hand that pressed a panel button just now (see <see cref="PressingHand"/>).</summary>
        public VRC_Pickup.PickupHand GetPressingHand()
        {
            return PressingHand(lastUseHand, lastUseTime, Time.time);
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
