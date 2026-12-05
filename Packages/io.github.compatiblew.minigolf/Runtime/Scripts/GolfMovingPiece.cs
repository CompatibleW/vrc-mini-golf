using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// A moving piece (a windmill or a slider): a piece with one part that moves on a fixed cycle.
    /// Where the part is is a pure function of VRChat's server time, the period and the phase
    /// offset (ADR-0006), so every client already agrees where it is: nothing is synced, and a
    /// late joiner sees it where everyone else does. Nothing moves under a ball: the part is a
    /// blade or a block the ball meets from the side, never a floor.
    ///
    /// The part has a kinematic Rigidbody, so PhysX pushes a rolling ball out of its way. A
    /// resting ball is kinematic too, which PhysX doesn't push, so the piece wakes any resting
    /// ball its part is about to reach (GolfBall._WakeToBePushed); the ball then plays out and
    /// its owner reports where it came to rest, with no stroke added.
    /// </summary>
    [HelpURL("https://github.com/CompatibleW/vrc-mini-golf/blob/main/Packages/io.github.compatiblew.minigolf/Documentation~/building-holes.md#moving-pieces")]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfMovingPiece : UdonSharpBehaviour
    {
        /// <summary>The part turns about its own z axis, clockwise seen from where z points away (a windmill).</summary>
        public const int MotionTurn = 0;
        /// <summary>The part slides to and fro along its own x axis (a slider).</summary>
        public const int MotionSlide = 1;

        /// <summary>No piece cycles faster than this, seconds: a shorter period runs at this one.</summary>
        public const float ShortestPeriod = 1f;

        [Tooltip("Period: seconds for one full cycle (a whole turn of a windmill, there and back for a slider). The same for every player. At least 1 s.")]
        public float period = 6f;
        [Tooltip("Phase offset: where in its cycle the piece is when the server clock starts one, as a fraction of a cycle (0 to 1). Give pieces on a course different offsets so they don't all move together.")]
        [Range(0f, 1f)] public float phaseOffset = 0f;

        [Tooltip("The part that moves: a kinematic Rigidbody, posed in the prefab where it is at the start of its cycle.")]
        public Rigidbody movingPart;
        // How the part moves (Motion*), and for a slider how far it slides each way from where it
        // starts, in metres. Set by the piece: a slider's travel leaves room for the ball at each end.
        [HideInInspector] public int motion = MotionTurn;
        [HideInInspector] public float travel = 0.29f;

        private bool initialised;
        // The part's pose at the start of its cycle, in its parent's space.
        private Vector3 restPosition;
        private Quaternion restRotation;
        private Collider[] partColliders;
        // The farthest any of the part's colliders reaches from the part's pivot.
        private float reach;
        private int ballMask;
        private Collider[] nearBalls;
        // Where in its cycle the part was last put.
        private float cycle;
        // The server time of this physics step (NextClock).
        private double clock;
        private bool clockStarted;

        private void Start()
        {
            EnsureInit();
        }

        private void EnsureInit()
        {
            if (initialised) return;
            initialised = true;
            nearBalls = new Collider[8];
            int layer = LayerMask.NameToLayer(GolfBall.BallLayerName);
            ballMask = layer >= 0 ? 1 << layer : 0;
            if (movingPart == null) return;
            Transform part = movingPart.transform;
            restPosition = part.localPosition;
            restRotation = part.localRotation;
            partColliders = movingPart.GetComponentsInChildren<Collider>(true);
            reach = 0f;
            foreach (Collider c in partColliders)
            {
                if (c == null) continue;
                Bounds b = c.bounds;
                reach = Mathf.Max(reach, Vector3.Distance(b.center, part.position) + b.extents.magnitude);
            }
        }

        private void FixedUpdate()
        {
            double server = Networking.GetServerTimeInSeconds();
            if (!clockStarted)
            {
                clock = server;
                clockStarted = true;
            }
            else
            {
                clock = NextClock(clock, Time.fixedDeltaTime, server);
            }
            PoseAt(clock);
            WakeBallsInReach();
        }

        // ---- Commands ------------------------------------------------------

        /// <summary>Move the part to where it is at this server time (in the next physics step).</summary>
        public void PoseAt(double serverTime)
        {
            EnsureInit();
            if (movingPart == null) return;
            cycle = CycleAt(serverTime, period, phaseOffset);
            Vector3 position = PartPosition(motion, cycle, restPosition, restRotation, travel);
            Quaternion rotation = PartRotation(motion, cycle, restRotation);
            Transform parent = movingPart.transform.parent;
            if (parent != null)
            {
                position = parent.TransformPoint(position);
                rotation = parent.rotation * rotation;
            }
            movingPart.MovePosition(position);
            movingPart.MoveRotation(rotation);
        }

        /// <summary>
        /// Wake every resting ball the part is about to reach, so PhysX pushes it. The part may
        /// move up to two steps before the push lands, so it looks that far ahead.
        /// </summary>
        private void WakeBallsInReach()
        {
            if (movingPart == null || ballMask == 0) return;
            float dt = Time.fixedDeltaTime;
            float slide = motion == MotionSlide ? travel : 0f;
            float around = reach + slide + WakeDistance(FastestPartSpeed(motion, period, reach, travel), dt);
            int n = Physics.OverlapSphereNonAlloc(RestPivot(), around, nearBalls, ballMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider c = nearBalls[i];
                if (c == null) continue;
                GolfBall ball = c.GetComponent<GolfBall>();
                if (ball == null || !ball.IsAtRest()) continue;
                if (IsAboutToReach(ball.GetCentre(), ball.radius, dt)) ball._WakeToBePushed();
            }
        }

        // ---- Queries -------------------------------------------------------

        /// <summary>
        /// Whether the part, where it is now, could reach a ball resting here within the next two
        /// physics steps of dt (see WakeDistance), so the ball must be woken to be pushed.
        /// </summary>
        public bool IsAboutToReach(Vector3 ballCentre, float ballRadius, float dt)
        {
            EnsureInit();
            return IsWithin(ballCentre, ballRadius + WakeDistance(FastestPartSpeed(motion, period, reach, travel), dt));
        }

        /// <summary>
        /// Whether any of the part's colliders comes within distance of a point. (The part's
        /// colliders are boxes, or any collider Collider.ClosestPoint works on.)
        /// </summary>
        public bool IsWithin(Vector3 point, float distance)
        {
            EnsureInit();
            if (partColliders == null) return false;
            float sq = distance * distance;
            foreach (Collider own in partColliders)
            {
                if (own != null && (own.ClosestPoint(point) - point).sqrMagnitude <= sq) return true;
            }
            return false;
        }

        /// <summary>Whether a collider belongs to this piece's moving part.</summary>
        public bool IsPart(Collider c)
        {
            EnsureInit();
            if (partColliders == null || c == null) return false;
            foreach (Collider own in partColliders)
            {
                if (own == c) return true;
            }
            return false;
        }

        /// <summary>How fast the part's surface moves at a point on it, where it was last put.</summary>
        public Vector3 PartVelocityAt(Vector3 point)
        {
            EnsureInit();
            if (movingPart == null) return Vector3.zero;
            Transform parent = movingPart.transform.parent;
            Quaternion restWorld = parent != null ? parent.rotation * restRotation : restRotation;
            return PartVelocity(motion, cycle, period, travel, RestPivot(), restWorld, point);
        }

        private Vector3 RestPivot()
        {
            Transform parent = movingPart.transform.parent;
            return parent != null ? parent.TransformPoint(restPosition) : restPosition;
        }

        // ---- The pose (ADR-0005, ADR-0006) ----------------------------------
        // Static and side-effect free, so every caller at the same server time gets the same pose.

        /// <summary>
        /// How far through its cycle a piece is at a server time, from 0 up to 1. Worked out in
        /// double precision, because the server clock runs far past where a float keeps milliseconds.
        /// </summary>
        public static float CycleAt(double serverTime, float period, float phaseOffset)
        {
            double cycles = serverTime / Mathf.Max(period, ShortestPeriod) + phaseOffset;
            cycles = cycles % 1.0;
            if (cycles < 0.0) cycles += 1.0;
            float c = (float)cycles;
            return c >= 1f ? 0f : c;
        }

        /// <summary>
        /// Where the part is at a point of its cycle, in its parent's space: a slider is travel
        /// along its own x from its rest position at a quarter cycle, and as far the other way at
        /// three quarters, easing at each end; a windmill turns in place.
        /// </summary>
        public static Vector3 PartPosition(int motion, float cycle, Vector3 restPosition, Quaternion restRotation, float travel)
        {
            if (motion != MotionSlide) return restPosition;
            return restPosition + restRotation * Vector3.right * (travel * Mathf.Sin(2f * Mathf.PI * cycle));
        }

        /// <summary>How the part is turned at a point of its cycle: a windmill turns once a cycle about its own z.</summary>
        public static Quaternion PartRotation(int motion, float cycle, Quaternion restRotation)
        {
            if (motion != MotionTurn) return restRotation;
            return restRotation * Quaternion.AngleAxis(-360f * cycle, Vector3.forward);
        }

        /// <summary>
        /// How fast a point on the part moves at a point of its cycle. pivot and restRotation are
        /// the part's rest pose in the same space as point.
        /// </summary>
        public static Vector3 PartVelocity(int motion, float cycle, float period, float travel, Vector3 pivot, Quaternion restRotation, Vector3 point)
        {
            float rate = CycleRate(period);
            if (motion == MotionSlide)
                return restRotation * Vector3.right * (travel * rate * Mathf.Cos(2f * Mathf.PI * cycle));
            Vector3 spin = restRotation * Vector3.forward * -rate;
            return Vector3.Cross(spin, point - pivot);
        }

        /// <summary>The fastest any point on the part moves: its farthest reach round a turn, or through the middle of a slide.</summary>
        public static float FastestPartSpeed(int motion, float period, float reach, float travel)
        {
            return CycleRate(period) * (motion == MotionSlide ? travel : reach);
        }

        /// <summary>Radians of cycle a second.</summary>
        private static float CycleRate(float period)
        {
            return 2f * Mathf.PI / Mathf.Max(period, ShortestPeriod);
        }

        /// <summary>How far the piece's clock may be off the server's before it jumps to it, seconds.</summary>
        private const double ClockSlip = 0.25;
        /// <summary>The share of the difference from the server's clock made up each physics step.</summary>
        private const double ClockFollow = 0.02;

        /// <summary>
        /// The server time of the next physics step of dt. The server clock moves once a frame, and
        /// a slow frame runs several physics steps, so a piece posed straight from it would stand
        /// still for some steps and jump on others: then it would meet a ball differently from one
        /// frame rate to another. So the piece's clock moves on one step at a time and eases toward
        /// the server's, and jumps to it if they are more than a quarter second apart.
        /// </summary>
        public static double NextClock(double clock, float dt, double serverTime)
        {
            double next = clock + dt;
            double behind = serverTime - next;
            if (behind > ClockSlip || behind < -ClockSlip) return serverTime;
            return next + behind * ClockFollow;
        }

        /// <summary>
        /// How close the part may come to a resting ball before the ball is woken: as far as the
        /// part moves in two physics steps, and half a centimetre more.
        /// </summary>
        public static float WakeDistance(float fastestPartSpeed, float dt)
        {
            return 2f * fastestPartSpeed * dt + 0.005f;
        }
    }
}
