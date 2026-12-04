using UdonSharp;
using UnityEngine;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// A player's ball. Its physics is one static step (StepBall): skid and roll,
    /// rolling resistance, rail bounces, the cup, rest, out of bounds and hazards.
    /// PhysX only keeps it out of the geometry and reports what it touches.
    ///
    /// On the owner's machine it reports everything to its kit, which scores.
    /// Everywhere else it is a puppet: it replays putts the same way but
    /// reports nothing except "came to rest", so the kit can correct drift.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [RequireComponent(typeof(Rigidbody))]
    public class GolfBall : UdonSharpBehaviour
    {
        public GolfPlayerKit kit;
        [Tooltip("Must match the SphereCollider radius (world scale).")]
        public float radius = DefaultBallRadius;
        [Tooltip("Renderer tinted with the player's colour (optional).")]
        public Renderer ballRenderer;

        private GolfManager manager;
        private Rigidbody rb;
        private int groundMask;
        private bool puppet;

        private GolfHole hole;
        private bool isActive;
        private bool isMoving;
        private bool isSunk;
        // Where the last putt was taken from (or where the ball was placed, before
        // any putt). Penalties and Reset send the ball back here, so coming to rest
        // must not move it.
        private Vector3 puttStartCentre;

        // The ball step's state and settings (StepBall), and the wall hits waiting for
        // the next step: what OnCollisionEnter saw, as AddWallHit adds them to a Touch.
        private Vector3[] state;
        private float[] settings;
        private Vector3[] wallHits;
        private Collider ballCollider;

        // Sink animation
        private float sinkTimer;
        private Vector3 sinkFrom;
        private Vector3 sinkTo;
        private const float SinkDuration = 0.3f;

        private void Start()
        {
            EnsureInit();
        }

        private void EnsureInit()
        {
            if (rb != null) return;
            rb = GetComponent<Rigidbody>();
            // StepBall caps the spin; PhysX's own cap must not be lower.
            rb.maxAngularVelocity = DefaultMaxSpin;
            rb.angularDrag = 0f;                 // StepBall applies every force on the ball
            rb.useGravity = false;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            ballCollider = GetComponent<Collider>();
            if (ballCollider != null)
            {
                ballCollider.contactOffset = 0.004f;   // default 1 cm is 42% of our radius
                PhysicMaterial m = ballCollider.sharedMaterial;
                if (m == null || m.dynamicFriction > 0f || m.bounciness > 0f)
                {
                    Debug.LogWarning("[VRC Mini Golf] The ball's physic material should have zero friction and bounciness, " +
                        "combined by Minimum: StepBall applies the friction and the bounces itself.");
                }
            }
            groundMask = ~(1 << gameObject.layer);
            if (kit != null) manager = kit.manager;
        }

        // ---- Queries -------------------------------------------------------

        public bool IsAtRest() { return isActive && !isMoving && !isSunk; }
        public bool IsSunk() { return isSunk; }
        public bool IsMovingNow() { return isActive && isMoving; }
        public Vector3 GetCentre() { return transform.position; }
        public GolfHole GetHole() { return hole; }

        // ---- Setup ---------------------------------------------------------

        public void SetPuppet(bool value) { puppet = value; }

        public void SetHole(GolfHole value)
        {
            hole = value;
            settings = null;
        }

        /// <summary>Give each player's ball its own colour, from their player id.</summary>
        public void SetColour(int playerId)
        {
            if (ballRenderer == null) return;
            float hue = (playerId * 0.618034f) % 1f;
            ballRenderer.material.color = Color.HSVToRGB(hue, 0.45f, 1f);
        }

        // ---- Commands ------------------------------------------------------

        /// <summary>Put the ball at rest on a surface point (e.g. a tee) for a hole.</summary>
        public void PlaceOnSurface(Vector3 surfacePoint, GolfHole forHole)
        {
            SetHole(forHole);
            PlaceCentreAt(surfacePoint + Vector3.up * radius);
        }

        /// <summary>
        /// Return to where the last putt was taken from, or to where the ball was
        /// placed (the tee, or a resumed rest spot) if there has been no putt since.
        /// </summary>
        public void _ReturnToLastRest()
        {
            PlaceCentreAt(puttStartCentre);
        }

        /// <summary>Remote correction: rest exactly where the owner says.</summary>
        public void SnapTo(Vector3 centre)
        {
            PlaceCentreAt(centre);
        }

        public void _Hide()
        {
            EnsureInit();
            isActive = false;
            isMoving = false;
            isSunk = false;
            rb.isKinematic = true;
            gameObject.SetActive(false);
        }

        /// <summary>Launch the ball. Only works while it is at rest.</summary>
        public bool Strike(Vector3 velocity)
        {
            if (!IsAtRest()) return false;
            EnsureInit();
            puttStartCentre = rb.position;
            rb.isKinematic = false;
            rb.WakeUp();
            rb.velocity = velocity;
            rb.angularVelocity = Vector3.zero;   // a real putt launches with almost no spin: it skids, then rolls
            isMoving = true;
            state = LaunchedBall(rb.position, velocity);
            settings = null;                     // pick up any change to the hole's or world's settings
            wallHits = Touch(Vector3.zero, 0f, ZoneInPlay);
            return true;
        }

        public void PlaceCentreAt(Vector3 centre)
        {
            EnsureInit();
            gameObject.SetActive(true);
            isActive = true;
            isSunk = false;
            isMoving = false;
            rb.isKinematic = true;
            transform.position = centre;
            rb.position = centre;
            puttStartCentre = centre;
        }

        /// <summary>Remote: the owner says it went in; drop it into the cup.</summary>
        public void _ForceSink()
        {
            if (hole == null || hole.cup == null) return;
            EnsureInit();
            gameObject.SetActive(true);
            isActive = true;
            StartSink();
        }

        // ---- Simulation ----------------------------------------------------

        /// <summary>
        /// Gathers what PhysX knows (where the ball is, how fast it moves, the ground under
        /// it, a wall it hit, which zone it is in), runs one StepBall and applies the result.
        /// PhysX itself only keeps the ball out of the geometry: the ball has no gravity and
        /// a frictionless material, so every force on it comes from the step.
        /// </summary>
        private void FixedUpdate()
        {
            if (!isActive || isSunk || !isMoving) return;
            if (manager == null && kit != null) manager = kit.manager;
            if (manager == null) return;
            if (settings == null) settings = BuildSettings();

            // We decide when the ball rests, not PhysX (sleepThreshold isn't exposed to
            // Udon, and PhysX would otherwise freeze it below ~0.1 m/s).
            rb.WakeUp();
            Vector3 pos = rb.position;

            // Ground and its normal (ramps tilt it), and the green's friction.
            RaycastHit groundHit;
            Vector3 groundNormal = Vector3.zero;
            float groundFriction = DefaultSurfaceFriction;
            if (Physics.Raycast(pos, Vector3.down, out groundHit, radius + 0.01f, groundMask, QueryTriggerInteraction.Ignore))
            {
                groundNormal = groundHit.normal;
                PhysicMaterial m = groundHit.collider != null ? groundHit.collider.sharedMaterial : null;
                if (m != null) groundFriction = m.dynamicFriction;
            }

            int zone = ZoneInPlay;
            if (hole != null)
            {
                bool fellOff = hole.tee != null && pos.y < hole.tee.position.y - manager.killDepth;
                if (fellOff) zone = ZoneOutOfBounds;
                else if (hole.IsInHazard(pos)) zone = ZoneHazard;
                else if (!hole.IsInBounds(pos)) zone = ZoneOutOfBounds;
            }

            Vector3[] touch = WithGround(wallHits, groundNormal, groundFriction, zone);
            wallHits = Touch(Vector3.zero, 0f, ZoneInPlay);
            state = StepBall(state, pos, rb.velocity, touch, settings, Time.fixedDeltaTime);

            int events = BallEvents(state);
            if ((events & BallSunk) != 0)
            {
                StartSink();
                if (!puppet && kit != null) kit._OnBallSunk();
                return;
            }
            int penalty = -1;
            if ((events & BallOutOfBounds) != 0) penalty = GolfPlayerKit.EventOutOfBounds;
            else if ((events & BallHazard) != 0) penalty = GolfPlayerKit.EventHazard;
            else if ((events & BallStuck) != 0) penalty = GolfPlayerKit.EventStuck;
            if (penalty >= 0)
            {
                _ReturnToLastRest();
                if (!puppet && kit != null) kit._OnBallPenalty(penalty);
                return;
            }
            if ((events & BallAtRest) != 0)
            {
                Settle();
                return;
            }
            rb.velocity = BallVelocity(state);
            rb.angularVelocity = BallSpin(state);
        }

        /// <summary>This hole's and the world's settings, as StepBall takes them.</summary>
        private float[] BuildSettings()
        {
            float[] s = DefaultSettings();
            s[SettingBallRadius] = radius;
            s[SettingGreenSpeed] = hole != null ? hole.GetGreenSpeed(manager) : manager.rollingDeceleration;
            s[SettingCupForgiveness] = hole != null ? hole.GetCupForgiveness(manager) : manager.captureForgiveness;
            s[SettingStopSpeed] = manager.stopSpeed;
            s[SettingStopTime] = manager.stopTime;
            s[SettingStuckTimeout] = manager.stuckTimeout;
            s[SettingLipOutFrom] = manager.lipOutFrom;
            s[SettingWallTangentKeep] = manager.wallTangentKeep;
            if (hole != null && hole.cup != null)
            {
                Vector3 c = hole.cup.position;
                s[SettingCupRadius] = hole.cupRadius;
                s[SettingCupX] = c.x;
                s[SettingCupY] = c.y;
                s[SettingCupZ] = c.z;
            }
            return s;
        }

        // ---- Walls ---------------------------------------------------------

        /// <summary>
        /// Records a wall or bumper hit for the next StepBall, which works out the bounce:
        /// the ball's own material has zero bounciness and friction (combine: Minimum), so
        /// PhysX only stops it at the wall, and Unity's world-wide bounce threshold (2 m/s,
        /// which killed most bank shots) doesn't matter. Each wall's material bounciness is
        /// its restitution. OnCollisionEnter runs after a physics step and before the next
        /// FixedUpdate, so the bounce lands on the very next step.
        /// </summary>
        private void OnCollisionEnter(Collision collision)
        {
            if (!isActive || !isMoving || isSunk || rb.isKinematic) return;
            if (collision.contactCount == 0) return;
            if (manager == null && kit != null) manager = kit.manager;
            if (manager == null) return;

            ContactPoint contact = collision.GetContact(0);
            Vector3 n = contact.normal;
            if (Vector3.Dot(n, contact.point - rb.position) > 0f) n = -n;   // point from the wall to the ball
            if (Mathf.Abs(n.y) > 0.7f) return;                               // floor or ramp, not a wall

            float e = manager.defaultWallRestitution;
            float mu = manager.defaultWallFriction;
            Collider other = collision.collider;
            if (other != null)
            {
                PhysicMaterial m = other.sharedMaterial;
                if (m != null)
                {
                    e = m.bounciness;
                    mu = m.dynamicFriction;
                }
            }
            wallHits = AddWallHit(wallHits, n, e, mu);
        }

        // ---- The ball step (ADR-0005; the spec's (#23) seam B) -------------
        //
        // One physics step of the ball as a static, side-effect-free function: the ball's
        // state, what it touches, the hole's and world's settings and the time step in; the
        // new state and any events out. Model and sources: docs/research/ball-physics.md,
        // adopted for 1.0 (#13), with #68's approved deviation: a regulation ball and the cup below.
        //
        // - Skid, then roll: kinetic friction μ·g·cosθ slows a slipping ball and spins it up
        //   (solid sphere, I = 2/5·m·r²) until it rolls, at 5/7 of a spinless launch speed.
        //   Only friction acts while it skids; rolling resistance starts once it rolls.
        //   The spin is capped (500 rad/s lets the ball roll up to 10.7 m/s).
        // - Rolling: one constant resistance, the green speed, along the surface, plus 5/7 of
        //   gravity along a slope.
        // - Walls: the rail's restitution; a gripping ball keeps ~0.69 of its sideways speed,
        //   a glancing one slips and loses μ·(1+e)·|vn| instead, whichever leaves more.
        // - Cup: a swept test. While the ball's centre is over the hole it drops if it is slower
        //   than k·(chord − r)·√(g/2r), which depends on how far off-centre its path crosses
        //   (it must fall its own radius before the far rim), so a ball that slows or stops over
        //   the hole drops too. Faster than that, it rolls on to the far rim, which catches it
        //   (RimCatch): it curls around the rim (a lip-out, past lipOutFrom of the radius) or
        //   hops over it nearer the middle. Approved deviation from #13, #68.
        // - Rest: slow, on the ground, and on a slope gentle enough to hold it
        //   ((5/7)·g·sinθ <= green speed, about 5° on the default green).
        //
        // A step does not move the ball; PhysX does that with the velocity it returns.

        private const float Gravity = 9.81f;
        /// <summary>Slip speed at the contact below which the ball counts as rolling.</summary>
        private const float RollingSlip = 0.01f;

        /// <summary>World defaults (GolfManager's fields start from these).</summary>
        public const float DefaultGreenSpeed = 0.6f;
        public const float DefaultCupForgiveness = 1.1f;
        public const float DefaultStopSpeed = 0.02f;
        public const float DefaultStopTime = 0.15f;
        public const float DefaultStuckTimeout = 20f;
        public const float DefaultLipOutFrom = 0.6f;
        public const float DefaultWallTangentKeep = 0.69f;
        /// <summary>The spin cap, rad/s: rolling at v needs v / r. World-wide, and PhysX's own cap is set to it.</summary>
        public const float DefaultMaxSpin = 500f;
        /// <summary>A regulation 42.7 mm ball, against the 108 mm cup.</summary>
        public const float DefaultBallRadius = 0.02135f;
        /// <summary>Friction of a surface with no physic material: PhysX's default material.</summary>
        public const float DefaultSurfaceFriction = 0.6f;

        // Ball state slots
        private const int StatePosition = 0;  // centre at this step (the start of the next swept cup test)
        private const int StateVelocity = 1;  // velocity handed to PhysX (also the speed into a wall hit)
        private const int StateSpin = 2;      // angular velocity, rad/s
        private const int StateTimers = 3;    // x: seconds slow, y: seconds moving, z: this pass over the cup (Cup*)
        private const int StateEvents = 4;    // x: events this step (Ball* flags), y: wall hit strength
        private const int StateLength = 5;

        // A pass over the cup
        private const int CupClear = 0;       // not over it
        private const int CupOverHole = 1;    // its centre is over the hole: it drops if slow enough, or the far rim catches it
        private const int CupPastRim = 2;     // caught by the far rim; waiting to be clear of the cup

        // Events, as flags
        public const int BallSunk = 1;
        public const int BallLipOut = 2;
        public const int BallWallHit = 4;
        public const int BallAtRest = 8;
        public const int BallOutOfBounds = 16;
        public const int BallHazard = 32;
        public const int BallStuck = 64;

        // What the ball touches (Touch)
        public const int ZoneInPlay = 0;
        public const int ZoneHazard = 1;
        public const int ZoneOutOfBounds = 2;
        private const int TouchGround = 0;    // ground normal, or zero in the air
        private const int TouchGreen = 1;     // x: ground friction, y: Zone*
        private const int TouchWalls = 2;     // up to two wall hits since the last step, in the order they came:
        private const int MaxWallHits = 2;    //   the normal (from the wall to the ball, zero = none), then (restitution, friction, 0)
        private const int TouchLength = TouchWalls + 2 * MaxWallHits;

        // Hole and world settings slots
        public const int SettingGreenSpeed = 0;
        public const int SettingCupForgiveness = 1;
        public const int SettingCupRadius = 2;      // 0 = no cup
        public const int SettingCupX = 3;
        public const int SettingCupY = 4;
        public const int SettingCupZ = 5;
        public const int SettingBallRadius = 6;
        public const int SettingStopSpeed = 7;
        public const int SettingStopTime = 8;
        public const int SettingStuckTimeout = 9;
        public const int SettingLipOutFrom = 10;
        public const int SettingWallTangentKeep = 11;
        public const int SettingMaxSpin = 12;
        private const int SettingsLength = 13;

        /// <summary>The world's default settings, with no cup.</summary>
        public static float[] DefaultSettings()
        {
            float[] s = new float[SettingsLength];
            s[SettingGreenSpeed] = DefaultGreenSpeed;
            s[SettingCupForgiveness] = DefaultCupForgiveness;
            s[SettingBallRadius] = DefaultBallRadius;
            s[SettingStopSpeed] = DefaultStopSpeed;
            s[SettingStopTime] = DefaultStopTime;
            s[SettingStuckTimeout] = DefaultStuckTimeout;
            s[SettingLipOutFrom] = DefaultLipOutFrom;
            s[SettingWallTangentKeep] = DefaultWallTangentKeep;
            s[SettingMaxSpin] = DefaultMaxSpin;
            return s;
        }

        /// <summary>A ball just putted from centre: moving, with no spin (it skids first).</summary>
        public static Vector3[] LaunchedBall(Vector3 centre, Vector3 velocity)
        {
            Vector3[] ball = new Vector3[StateLength];
            ball[StatePosition] = centre;
            ball[StateVelocity] = velocity;
            return ball;
        }

        /// <summary>
        /// What the ball touches this step, with no wall hits yet (see AddWallHit).
        /// groundNormal is zero in the air; zone is one of the Zone* values.
        /// </summary>
        public static Vector3[] Touch(Vector3 groundNormal, float groundFriction, int zone)
        {
            Vector3[] touch = new Vector3[TouchLength];
            touch[TouchGround] = groundNormal;
            touch[TouchGreen] = new Vector3(groundFriction, zone, 0f);
            return touch;
        }

        private static Vector3[] CopyTouch(Vector3[] touch)
        {
            Vector3[] copy = new Vector3[TouchLength];
            for (int i = 0; i < TouchLength; i++) copy[i] = touch[i];
            return copy;
        }

        /// <summary>The same touch, with the ground and zone replaced.</summary>
        public static Vector3[] WithGround(Vector3[] touch, Vector3 groundNormal, float groundFriction, int zone)
        {
            Vector3[] next = CopyTouch(touch);
            next[TouchGround] = groundNormal;
            next[TouchGreen] = new Vector3(groundFriction, zone, 0f);
            return next;
        }

        /// <summary>
        /// The same touch plus a wall hit since the last step; normal points from the wall to the
        /// ball. A corner can give two in one step, and they bounce in the order they came; any
        /// more are left out.
        /// </summary>
        public static Vector3[] AddWallHit(Vector3[] touch, Vector3 normal, float restitution, float friction)
        {
            Vector3[] next = CopyTouch(touch);
            for (int i = 0; i < MaxWallHits; i++)
            {
                int slot = TouchWalls + 2 * i;
                if (next[slot] != Vector3.zero) continue;
                next[slot] = normal;
                next[slot + 1] = new Vector3(restitution, friction, 0f);
                break;
            }
            return next;
        }

        public static Vector3 BallVelocity(Vector3[] ball) { return ball[StateVelocity]; }
        public static Vector3 BallSpin(Vector3[] ball) { return ball[StateSpin]; }
        public static int BallEvents(Vector3[] ball) { return (int)ball[StateEvents].x; }
        /// <summary>How fast the ball was moving into the wall it hit this step, m/s.</summary>
        public static float BallWallHitStrength(Vector3[] ball) { return ball[StateEvents].y; }

        /// <summary>
        /// One physics step. position and velocity are where PhysX has the ball now; the
        /// returned state holds the velocity and spin to hand back to PhysX, and the events.
        /// </summary>
        public static Vector3[] StepBall(Vector3[] ball, Vector3 position, Vector3 velocity, Vector3[] touch, float[] settings, float dt)
        {
            float r = settings[SettingBallRadius];
            float greenSpeed = settings[SettingGreenSpeed];
            Vector3 lastPosition = ball[StatePosition];
            Vector3 w = ball[StateSpin];
            Vector3 timers = ball[StateTimers];
            float slowTime = timers.x;
            float moveTime = timers.y + dt;
            int cupPass = Mathf.RoundToInt(timers.z);
            int events = 0;
            float wallStrength = 0f;
            Vector3 v = velocity;

            // Walls: bounce the speed the ball had going into each, one after the other.
            Vector3 vIn = ball[StateVelocity];
            for (int i = 0; i < MaxWallHits; i++)
            {
                Vector3 wn = touch[TouchWalls + 2 * i];
                if (wn == Vector3.zero) break;
                float vn = Vector3.Dot(vIn, wn);
                if (vn >= -0.02f) continue;                     // not moving into it
                float e = touch[TouchWalls + 2 * i + 1].x;
                float mu = touch[TouchWalls + 2 * i + 1].y;
                Vector3 vt = vIn - vn * wn;
                float vtMag = vt.magnitude;
                float keep = settings[SettingWallTangentKeep];
                if (vtMag > 1e-4f) keep = Mathf.Max(keep, 1f - mu * (1f + e) * (-vn) / vtMag);
                keep = Mathf.Clamp01(keep);
                Vector3 vOut = vt * keep - e * vn * wn;
                vOut.y = Mathf.Min(vOut.y, vIn.y);              // walls never launch the ball upward
                vIn = vOut;
                v = vOut;
                events |= BallWallHit;
                wallStrength = Mathf.Max(wallStrength, -vn);
            }

            // Gravity, friction and rolling resistance.
            Vector3 g = new Vector3(0f, -Gravity, 0f);
            Vector3 n = touch[TouchGround];
            bool grounded = n != Vector3.zero;
            float speedOnGround = 0f;
            if (grounded)
            {
                float vAlongN = Vector3.Dot(v, n);
                Vector3 vt = v - vAlongN * n;
                float gAlongN = Vector3.Dot(g, n);
                Vector3 gt = g - gAlongN * n;
                float load = Mathf.Max(0f, -gAlongN);          // g·cosθ
                Vector3 u = r * Vector3.Cross(w, n);           // the speed the spin would roll at
                Vector3 slip = vt - u;
                float slipMag = slip.magnitude;
                if (slipMag > RollingSlip)
                {
                    // Skid: friction slows the centre and spins the ball up.
                    Vector3 s = slip / slipMag;
                    float f = touch[TouchGreen].x * load;
                    Vector3 vt2 = vt - f * dt * s + gt * dt;
                    Vector3 w2 = w + (2.5f * f * dt / r) * Vector3.Cross(n, s);
                    if (Vector3.Dot(vt2 - r * Vector3.Cross(w2, n), slip) <= 0f)
                    {
                        // The slip would reverse within this step: it rolls from here.
                        vt2 = (5f * vt + 2f * u) / 7f + (5f / 7f) * gt * dt;
                        w2 = Vector3.Cross(n, vt2) / r;
                    }
                    vt = vt2;
                    w = w2;
                }
                else
                {
                    // Roll: constant resistance along the surface, 5/7 of gravity down a slope.
                    float sp = vt.magnitude;
                    if (sp > 1e-6f) vt -= vt * (Mathf.Min(greenSpeed * dt, sp) / sp);
                    vt += (5f / 7f) * gt * dt;
                    w = Vector3.Cross(n, vt) / r;
                }
                speedOnGround = vt.magnitude;
                v = vt + vAlongN * n + gAlongN * n * dt;        // gravity still presses it into the ground
            }
            else
            {
                v += g * dt;
            }
            float maxSpin = settings[SettingMaxSpin];
            float spin = w.magnitude;
            if (spin > maxSpin) w *= maxSpin / spin;

            // Cup.
            float cupR = settings[SettingCupRadius];
            if (cupR > 0f)
            {
                Vector3 c = new Vector3(settings[SettingCupX], settings[SettingCupY], settings[SettingCupZ]);
                // Only a ball at the cup's level, at both ends of this step, is over the hole; one
                // that flies over it or is thrown up before the far rim leaves the pass.
                float dy = position.y - c.y;
                float dyLast = lastPosition.y - c.y;
                bool atCupLevel = dy >= -r && dy <= r * 2.5f && dyLast >= -r && dyLast <= r * 2.5f;
                if (!atCupLevel)
                {
                    cupPass = CupClear;
                }
                else
                {
                    // Horizontal segment travelled since the last step.
                    Vector2 a = new Vector2(lastPosition.x - c.x, lastPosition.z - c.z);
                    Vector2 b = new Vector2(position.x - c.x, position.z - c.z);
                    Vector2 ab = b - a;
                    float abLenSq = ab.sqrMagnitude;
                    float t = abLenSq > 1e-8f ? Mathf.Clamp01(-Vector2.Dot(a, ab) / abLenSq) : 0f;
                    float segDist = (a + ab * t).magnitude;
                    if (cupPass == CupClear && segDist <= cupR) cupPass = CupOverHole;
                    if (cupPass == CupOverHole)
                    {
                        Vector2 vh = new Vector2(v.x, v.z);
                        float speed = vh.magnitude;
                        Vector2 dir = speed > 1e-4f ? vh / speed : (abLenSq > 1e-8f ? ab.normalized : Vector2.zero);
                        // The path's line, and δ: how far it passes from the cup centre.
                        Vector2 nearest = b - dir * Vector2.Dot(b, dir);
                        float delta = Mathf.Min(nearest.magnitude, cupR);
                        float dropSpeed = FastestDrop(delta, cupR, r, settings[SettingCupForgiveness]);
                        if (speed <= dropSpeed)
                        {
                            // Checked every step over the hole, so a ball that slows over it drops too.
                            events |= BallSunk;
                            v = Vector3.zero;
                            w = Vector3.zero;
                        }
                        else if (b.magnitude >= cupR)
                        {
                            // Reached the far rim without dropping: the rim catches it.
                            Vector2 rim = (nearest + dir * Mathf.Sqrt(cupR * cupR - delta * delta)) / cupR;
                            float dip = RimDip(speed, dropSpeed);
                            Vector2 vhOut = RimCatch(vh, rim, dip);
                            // It hops back up out of its dip: as high as it dipped.
                            v = new Vector3(vhOut.x, Mathf.Max(0f, v.y) + Mathf.Sqrt(2f * Gravity * dip * r), vhOut.y);
                            w = Vector3.Cross(Vector3.up, v) / r;
                            if (delta / cupR > settings[SettingLipOutFrom]) events |= BallLipOut;
                            cupPass = CupPastRim;
                        }
                    }
                    else if (cupPass == CupPastRim && segDist > cupR)
                    {
                        // Off the hole: coming back over it is a fresh pass.
                        cupPass = CupClear;
                    }
                }
            }

            if ((events & BallSunk) == 0)
            {
                int zone = (int)touch[TouchGreen].y;
                if (zone == ZoneOutOfBounds) events |= BallOutOfBounds;
                else if (zone == ZoneHazard) events |= BallHazard;
                else if (moveTime > settings[SettingStuckTimeout]) events |= BallStuck;
                else
                {
                    float cosT = grounded ? Mathf.Clamp(Vector3.Dot(n, Vector3.up), -1f, 1f) : 1f;
                    float sinT = Mathf.Sqrt(1f - cosT * cosT);
                    bool canRestHere = (5f / 7f) * Gravity * sinT <= greenSpeed;
                    if (grounded && canRestHere && speedOnGround < settings[SettingStopSpeed])
                    {
                        slowTime += dt;
                        if (slowTime >= settings[SettingStopTime]) events |= BallAtRest;
                    }
                    else
                    {
                        slowTime = 0f;
                    }
                }
            }
            if ((events & (BallSunk | BallOutOfBounds | BallHazard | BallStuck | BallAtRest)) != 0)
            {
                v = Vector3.zero;
                w = Vector3.zero;
            }

            Vector3[] next = new Vector3[StateLength];
            next[StatePosition] = position;
            next[StateVelocity] = v;
            next[StateSpin] = w;
            next[StateTimers] = new Vector3(slowTime, moveTime, cupPass);
            next[StateEvents] = new Vector3(events, wallStrength, 0f);
            return next;
        }

        /// <summary>
        /// The fastest a ball can cross the cup and still drop in, when its path passes delta
        /// from the centre: k·(2√(R²−δ²) − r)·√(g/2r) (it must drop its own radius before it
        /// reaches the far rim), and nothing when the chord is shorter than the ball's radius.
        /// </summary>
        public static float FastestDrop(float delta, float cupRadius, float ballRadius, float forgiveness)
        {
            float chord = 2f * Mathf.Sqrt(Mathf.Max(0f, cupRadius * cupRadius - delta * delta));
            if (chord <= ballRadius) return 0f;
            return forgiveness * (chord - ballRadius) * Mathf.Sqrt(Gravity / (2f * ballRadius));
        }

        /// <summary>
        /// How deep a ball too fast to drop dipped while crossing the hole, as a share of its
        /// radius: (dropSpeed / speed)², from the same fall the drop rule uses (a ball at exactly
        /// the drop speed has fallen its own radius by the far rim). 0 when it only clips the rim,
        /// where nothing drops (dropSpeed 0), however slowly it creeps.
        /// </summary>
        private static float RimDip(float speed, float dropSpeed)
        {
            if (dropSpeed <= 0f) return 0f;
            float q = dropSpeed / Mathf.Max(speed, 1e-4f);
            return Mathf.Clamp01(q * q);
        }

        /// <summary>
        /// The far rim catching a ball too fast to drop, horizontally: vh is its velocity, rim
        /// the unit direction from the cup centre to where its path meets the rim, dip its RimDip.
        /// A rolling ball meeting an edge as high as its dip keeps 1 − (5/7)·dip of its speed into
        /// the edge (angular momentum about the edge, solid sphere), and the rim leaves its speed
        /// along the rim alone. So it never turns away from the cup: it curls around the rim, most
        /// when it dipped deep, not at all through the middle, and barely when it only clipped it.
        /// </summary>
        private static Vector2 RimCatch(Vector2 vh, Vector2 rim, float dip)
        {
            float into = Mathf.Max(0f, Vector2.Dot(vh, rim));
            return vh - rim * (into * (5f / 7f) * dip);
        }

        private void Update()
        {
            if (!isSunk || sinkTimer >= SinkDuration) return;
            sinkTimer += Time.deltaTime;
            float t = Mathf.Clamp01(sinkTimer / SinkDuration);
            transform.position = Vector3.Lerp(sinkFrom, sinkTo, t * t);
        }

        private void Settle()
        {
            rb.velocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
            isMoving = false;
            if (kit == null) return;
            if (puppet) kit._OnPuppetRest();
            else kit._OnBallRest();
        }

        private void StartSink()
        {
            isSunk = true;
            isMoving = false;
            if (!rb.isKinematic)
            {
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            rb.isKinematic = true;
            sinkTimer = 0f;
            sinkFrom = transform.position;
            Vector3 c = hole.cup.position;
            sinkTo = new Vector3(c.x, c.y - radius * 3f, c.z);
        }
    }
}
