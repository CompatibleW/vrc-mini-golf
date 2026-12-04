using UdonSharp;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// The putter. Hits are worked out in script from where the face travelled
    /// each frame, never by Unity collisions (a fast VR swing passes straight
    /// through the ball between physics steps).
    ///
    /// VR, angle lock (default): aim the face, hold the trigger to lock the
    /// direction, swing; only speed along the locked line counts.
    /// VR, free swing: direction comes from the face blended with the swing.
    /// Desktop: hold Use to lock aim (where you look) and charge, release to putt.
    ///
    /// Not held, it stands upright on a course's putter rack or beside the ball (see
    /// PutterPlace); the putter's root is the top of the grip, one putter-length above the
    /// bottom of the head, and faces the way the face points.
    ///
    /// Expected hierarchy (the builder makes it):
    ///   Putter (this, VRCPickup, kinematic Rigidbody, trigger collider on the grip)
    ///     Grip Point (the pickup's Exact Grip: +X down the shaft, +Z the way the face points;
    ///                 VRChat lines those two axes up with either hand, so the head hangs down)
    ///     Shaft  (visual, unit length pointing down from the grip, scaled in Y)
    ///     Head   (moved to the shaft's end, scaled by head size)
    ///       Face (forward = the direction a straight putt goes)
    ///     AimGuide (LineRenderer, world space)
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfPutter : UdonSharpBehaviour
    {
        public GolfPlayerKit kit;
        public Transform shaft;
        public Transform head;
        public Transform face;
        public LineRenderer aimGuide;
        [Tooltip("Half the width of the putter face at head scale 1, metres.")]
        public float faceRadius = 0.035f;

        private GolfManager manager;
        private VRCPickup pickup;
        private bool isHeld;
        private bool isDesktop;

        // Face position history, for frame-rate independent speed.
        private const int HistorySize = 32;
        private Vector3[] histPos = new Vector3[HistorySize];
        private float[] histTime = new float[HistorySize];
        private int histHead;
        private int histCount;

        private float cooldownUntil;
        private bool aimLocked;
        private Vector3 lockedDir;

        // Desktop charge
        private bool charging;
        private float chargeStart;

        private float currentLength = 0.9f;
        private float currentHeadScale = 1f;

        // Ownership: only the kit's owner can hold this putter. When they aren't holding it, the
        // kit stands it on a putter rack or beside the ball (VRCObjectSync shows everyone else
        // where it is).
        private bool ownerIsLocal;
        [Tooltip("Desktop grab range, metres (VR uses the pickup's own proximity). Desktop players grab by looking at the putter, on the rack or beside the ball.")]
        public float desktopGrabRange = 2f;

        private VRCObjectSync objectSync;
        // The putter's art (every renderer but the aim guide), hidden from others while it rests on a rack.
        private Renderer[] art;
        private bool shown = true;

        // ---- Where the putter goes (ADR-0005) ------------------------------
        // A putter rests on its course's putter rack while the player is not in a round. Taking
        // it from the rack starts or resumes a round on that course. Dropped during a round, it
        // waits standing beside the ball, and it goes back to the rack when the round ends or
        // is abandoned.

        /// <summary>Held: it stays in the hand.</summary>
        public const int PlaceInHand = 0;
        /// <summary>On the putter rack nearest the player.</summary>
        public const int PlaceRack = 1;
        /// <summary>Standing beside the ball's rest spot.</summary>
        public const int PlaceBesideBall = 2;

        /// <summary>Where a putter belongs: in the hand while held; beside the ball while a round is under way; otherwise on the rack.</summary>
        public static int PutterPlace(int[] round, bool held)
        {
            if (held) return PlaceInHand;
            return GolfPlayerKit.IsRoundUnderWay(round) ? PlaceBesideBall : PlaceRack;
        }

        /// <summary>Taking the putter from the rack leaves the round as it is.</summary>
        public const int TakeKeepsRound = 0;
        /// <summary>Taking the putter from the rack starts a new round on the rack's course.</summary>
        public const int TakeStarts = 1;
        /// <summary>Taking the putter from the rack resumes the rack's course's saved round.</summary>
        public const int TakeResumes = 2;

        /// <summary>
        /// What taking the putter from a course's rack does: resume that course's saved round, or
        /// start one there if it has none (a round under way on another course is abandoned and
        /// stays resumable there). A round already under way on that course is never restarted.
        /// </summary>
        public static int TakeFromRack(int[] round, bool roundOnRacksCourse, bool racksCourseHasSavedRound)
        {
            if (roundOnRacksCourse && GolfPlayerKit.IsRoundUnderWay(round)) return TakeKeepsRound;
            return racksCourseHasSavedRound ? TakeResumes : TakeStarts;
        }

        /// <summary>How far from the ball's centre a waiting putter stands, metres.</summary>
        public const float WaitGap = 0.25f;

        /// <summary>
        /// Where a putter waiting beside the ball stands: on the green under the ball, WaitGap to
        /// the side of the line from the ball to the cup, on the side the player is on (the right,
        /// when they stand on the line).
        /// </summary>
        public static Vector3 WaitingSpot(Vector3 ballCentre, float ballRadius, Vector3 cup, Vector3 owner)
        {
            Vector3 facing = WaitingFacing(ballCentre, cup, owner);
            Vector3 right = new Vector3(facing.z, 0f, -facing.x);
            Vector3 side = Vector3.Dot(owner - ballCentre, right) < 0f ? -right : right;
            return ballCentre - Vector3.up * ballRadius + side * WaitGap;
        }

        /// <summary>
        /// Which way a waiting putter's face points: level, toward the cup; away from the player
        /// when the ball is over the cup (or the hole has none).
        /// </summary>
        public static Vector3 WaitingFacing(Vector3 ballCentre, Vector3 cup, Vector3 owner)
        {
            Vector3 facing = Flatten(cup - ballCentre);
            if (facing.sqrMagnitude < 0.0001f) facing = Flatten(ballCentre - owner);
            if (facing.sqrMagnitude < 0.0001f) facing = Vector3.forward;
            return facing;
        }

        /// <summary>
        /// Whether a player's putter shows: always to its owner, and to everyone else only during
        /// the owner's round. So each player sees just their own putter on a rack.
        /// </summary>
        public static bool IsShown(bool viewerIsOwner, int[] round)
        {
            return viewerIsOwner || GolfPlayerKit.IsRoundUnderWay(round);
        }

        private void Start()
        {
            Init();
            if (kit != null) manager = kit.manager;
            SetGuideVisible(false);
        }

        private void Init()
        {
            if (pickup == null) pickup = (VRCPickup)GetComponent(typeof(VRCPickup));
            if (objectSync == null) objectSync = (VRCObjectSync)GetComponent(typeof(VRCObjectSync));
            if (art != null) return;
            Renderer[] all = GetComponentsInChildren<Renderer>(true);
            int count = 0;
            foreach (Renderer r in all)
            {
                if (r != aimGuide) count++;
            }
            art = new Renderer[count];
            int i = 0;
            foreach (Renderer r in all)
            {
                if (r != aimGuide) art[i++] = r;
            }
        }

        /// <summary>Called by the kit once it knows who owns it.</summary>
        public void SetOwnerMode(bool isLocalOwner, VRCPlayerApi owner)
        {
            Init();
            ownerIsLocal = isLocalOwner;
            if (pickup != null) pickup.pickupable = isLocalOwner;
            bool ownerOnDesktop = isLocalOwner && owner != null && !owner.IsUserInVR();
            if (ownerOnDesktop && pickup != null) pickup.proximity = desktopGrabRange;
            if (isLocalOwner && kit != null) kit._ApplyPutterSize();
        }

        /// <summary>Show or hide the putter's art on this client (who sees it: <see cref="IsShown"/>).</summary>
        public void SetShown(bool value)
        {
            Init();
            if (shown == value) return;
            shown = value;
            foreach (Renderer r in art)
            {
                if (r != null) r.enabled = value;
            }
        }

        /// <summary>Owner, not holding it: stand the putter upright with its head on a spot and its face pointing one way.</summary>
        public void _StandAt(Vector3 spot, Vector3 facing)
        {
            if (!ownerIsLocal || isHeld) return;
            Init();
            transform.SetPositionAndRotation(spot + Vector3.up * currentLength, Quaternion.LookRotation(facing, Vector3.up));
            // A jump, not a glide: others see it appear there rather than sweep across the world.
            if (objectSync != null) objectSync.FlagDiscontinuity();
        }

        public bool IsHeld()
        {
            return isHeld;
        }

        // ---- Pickup events -------------------------------------------------

        public override void OnPickup()
        {
            isHeld = true;
            VRCPlayerApi local = Networking.LocalPlayer;
            isDesktop = local != null && !local.IsUserInVR();
            ClearHistory();
            aimLocked = false;
            charging = false;
            if (kit != null) kit._ApplyPutterSize();
            if (pickup != null)
            {
                pickup.UseText = isDesktop ? "Hold to aim and charge, release to putt" : "Hold to lock aim";
            }
            if (kit != null) kit._OnPutterTaken();
        }

        /// <summary>Owner: let go of the putter if it is held (the kit then puts it where it belongs).</summary>
        public void _Release()
        {
            if (isHeld && pickup != null) pickup.Drop();
        }

        public override void OnDrop()
        {
            isHeld = false;
            aimLocked = false;
            charging = false;
            SetGuideVisible(false);
            if (kit != null) kit._OnPutterDropped();
        }

        public override void OnPickupUseDown()
        {
            if (isDesktop)
            {
                if (!CanPutt()) return;
                charging = true;
                chargeStart = Time.time;
                lockedDir = Flatten(GetLookForward());
                return;
            }
            if (kit != null && kit.freeSwing) return;
            Vector3 d = Flatten(face.forward);
            if (d.sqrMagnitude < 0.0001f) return;
            lockedDir = d;
            aimLocked = true;
        }

        public override void OnPickupUseUp()
        {
            if (isDesktop)
            {
                if (!charging) return;
                charging = false;
                if (!CanPutt()) return;
                float power = GetChargePower();
                if (power < 0.02f) return;
                kit.TakeStroke(lockedDir * (power * manager.desktopMaxBallSpeed));
                cooldownUntil = Time.time + manager.hitCooldown;
                return;
            }
            aimLocked = false;
        }

        public override void OnAvatarEyeHeightChanged(VRCPlayerApi player, float prevEyeHeightAsMeters)
        {
            if (player != null && player.isLocal && ownerIsLocal && kit != null) kit._ApplyPutterSize();
        }

        // ---- Per-frame -----------------------------------------------------

        public override void PostLateUpdate()
        {
            if (!isHeld) return;   // a putter at rest does nothing per frame (the guide is hidden on drop)
            if (kit == null || face == null) return;
            if (manager == null) manager = kit.manager;
            if (manager == null) return;

            float now = Time.time;
            Vector3 facePos = face.position;
            Vector3 prevPos = histCount > 0 ? histPos[histHead] : facePos;
            PushHistory(facePos, now);

            UpdateAimGuide();

            if (isDesktop) return;
            if (histCount < 2 || now < cooldownUntil) return;

            GolfBall ball = kit.ball;
            if (ball == null || !ball.IsAtRest() || kit.IsHoleFinished()) return;

            Vector3 c = ball.GetCentre();
            float hitR = ball.radius + faceRadius * GetHeadScale();

            // Only a face that was clear of the ball and swept into it counts,
            // so resting the putter against the ball while lining up does nothing.
            if ((prevPos - c).sqrMagnitude <= hitR * hitR) return;
            if (DistancePointSegment(c, prevPos, facePos) > hitR) return;

            Vector3 vel = GetAverageVelocity(now);
            Vector3 flatVel = FlatRaw(vel);
            Vector3 toBall = FlatRaw(c - prevPos);
            if (Vector3.Dot(flatVel, toBall) <= 0f) return;  // moving away from the ball

            Vector3 dir;
            if (aimLocked && !kit.freeSwing)
            {
                // The lock sets the line; the swing picks which way along it,
                // so the blade works from either side (left- or right-handed).
                dir = Vector3.Dot(flatVel, lockedDir) >= 0f ? lockedDir : -lockedDir;
            }
            else
            {
                Vector3 velDir = flatVel.normalized;
                Vector3 faceDir = Flatten(face.forward);
                // A backwards face (hitting with the back) follows the swing instead.
                if (Vector3.Dot(faceDir, velDir) < 0f) faceDir = velDir;
                dir = Vector3.Lerp(velDir, faceDir, manager.freeSwingFaceWeight);
                if (dir.sqrMagnitude < 0.0001f) dir = velDir;
                dir = dir.normalized;
            }

            float swingSpeed = Vector3.Dot(flatVel, dir);  // only speed along the line counts
            if (swingSpeed < manager.minHitSpeed) return;

            float ballSpeed = Mathf.Min(swingSpeed * manager.powerMultiplier, manager.maxBallSpeed);
            kit.TakeStroke(dir * ballSpeed);
            cooldownUntil = now + manager.hitCooldown;
        }

        // ---- Aim guide -----------------------------------------------------

        private void UpdateAimGuide()
        {
            if (aimGuide == null) return;
            GolfBall ball = kit.ball;
            bool allowed = manager.allowAimGuide && kit.showAimGuide;
            if (!allowed || ball == null || !ball.IsAtRest() || kit.IsHoleFinished())
            {
                SetGuideVisible(false);
                return;
            }

            Vector3 dir;
            float len = manager.aimGuideLength;
            float back = 0f;  // how far the line also runs behind the ball
            if (isDesktop)
            {
                if (!CanPutt())
                {
                    SetGuideVisible(false);
                    return;
                }
                dir = charging ? lockedDir : Flatten(GetLookForward());
                if (charging) len *= 0.15f + 0.85f * GetChargePower();
            }
            else if (aimLocked && !kit.freeSwing)
            {
                // Locked: the whole line, both ways, since the swing picks the side.
                dir = lockedDir;
                back = len;
            }
            else
            {
                // Not locked: shorter, so locking reads as "set".
                dir = Flatten(face.forward);
                len *= 0.5f;
                back = len;
            }
            if (dir.sqrMagnitude < 0.0001f)
            {
                SetGuideVisible(false);
                return;
            }

            Vector3 start = ball.GetCentre() - Vector3.up * (ball.radius * 0.8f);
            SetGuideVisible(true);
            aimGuide.SetPosition(0, start - dir * back);
            aimGuide.SetPosition(1, start + dir * len);
        }

        private void SetGuideVisible(bool visible)
        {
            if (aimGuide != null && aimGuide.enabled != visible) aimGuide.enabled = visible;
        }

        // ---- Size ----------------------------------------------------------

        /// <summary>Re-apply length and head size from the kit's settings.</summary>
        public void _ApplySize()
        {
            if (kit == null) return;
            if (manager == null) manager = kit.manager;
            if (manager == null) return;

            float length = kit.manualLength;
            if (kit.autoSize)
            {
                VRCPlayerApi local = Networking.LocalPlayer;
                if (local != null)
                {
                    length = local.GetAvatarEyeHeightAsMeters() * manager.lengthPerEyeHeight;
                }
            }
            float headValue = Mathf.Clamp(kit.headScale, manager.minHeadScale, manager.maxHeadScale);
            SetVisualSize(Mathf.Clamp(length, manager.minLength, manager.maxLength), headValue);
        }

        /// <summary>Everyone else: show the size the owner chose.</summary>
        public void ApplyRemoteSize(float length, float headScaleValue)
        {
            if (ownerIsLocal) return;
            SetVisualSize(length, headScaleValue);
        }

        private void SetVisualSize(float length, float headScaleValue)
        {
            currentLength = length;
            currentHeadScale = headScaleValue;
            if (shaft != null)
            {
                Vector3 s = shaft.localScale;
                shaft.localScale = new Vector3(s.x, currentLength, s.z);
            }
            if (head != null)
            {
                Vector3 hp = head.localPosition;
                head.localPosition = new Vector3(hp.x, -currentLength, hp.z);
                head.localScale = new Vector3(currentHeadScale, currentHeadScale, currentHeadScale);
            }
        }

        public float GetLength()
        {
            return currentLength;
        }

        public float GetHeadScale()
        {
            return currentHeadScale;
        }

        // ---- Helpers -------------------------------------------------------

        private bool CanPutt()
        {
            if (kit == null || manager == null) return false;
            GolfBall ball = kit.ball;
            if (ball == null || !ball.IsAtRest() || kit.IsHoleFinished()) return false;
            if (Time.time < cooldownUntil) return false;
            if (!isDesktop) return true;
            VRCPlayerApi local = Networking.LocalPlayer;
            if (local == null) return false;
            return FlatRaw(ball.GetCentre() - local.GetPosition()).magnitude <= manager.desktopReach;
        }

        private float GetChargePower()
        {
            // Rises to full, then falls back: hold too long and you lose power.
            float t = (Time.time - chargeStart) / Mathf.Max(0.05f, manager.desktopChargeTime);
            return Mathf.PingPong(t, 1f);
        }

        private Vector3 GetLookForward()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            if (local == null) return transform.forward;
            return local.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).rotation * Vector3.forward;
        }

        private void ClearHistory()
        {
            histCount = 0;
            histHead = 0;
        }

        private void PushHistory(Vector3 p, float t)
        {
            histHead = (histHead + 1) % HistorySize;
            histPos[histHead] = p;
            histTime[histHead] = t;
            if (histCount < HistorySize) histCount++;
        }

        /// <summary>Face velocity averaged over the speed window, using real timestamps.</summary>
        private Vector3 GetAverageVelocity(float now)
        {
            Vector3 newest = histPos[histHead];
            int idx = histHead;
            float oldestTime = now;
            Vector3 oldestPos = newest;
            for (int i = 1; i < histCount; i++)
            {
                idx = (histHead - i + HistorySize) % HistorySize;
                oldestTime = histTime[idx];
                oldestPos = histPos[idx];
                if (now - oldestTime >= manager.speedWindow) break;
            }
            float dt = now - oldestTime;
            if (dt <= 0.0001f) return Vector3.zero;
            return (newest - oldestPos) / dt;
        }

        /// <summary>Drop the vertical part, keep the length.</summary>
        private static Vector3 FlatRaw(Vector3 v)
        {
            return new Vector3(v.x, 0f, v.z);
        }

        /// <summary>Drop the vertical part and normalise (zero if straight up/down).</summary>
        private static Vector3 Flatten(Vector3 v)
        {
            Vector3 f = new Vector3(v.x, 0f, v.z);
            float m = f.magnitude;
            return m > 0.0001f ? f / m : Vector3.zero;
        }

        private static float DistancePointSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 0.0000001f) return (p - a).magnitude;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSq);
            return (p - (a + ab * t)).magnitude;
        }
    }
}
