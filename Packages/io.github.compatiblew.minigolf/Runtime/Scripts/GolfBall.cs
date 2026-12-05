using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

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
    [HelpURL("https://github.com/CompatibleW/vrc-mini-golf/blob/main/Packages/io.github.compatiblew.minigolf/Documentation~/replacing-art.md#the-ball")]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [RequireComponent(typeof(Rigidbody))]
    public class GolfBall : UdonSharpBehaviour
    {
        [Tooltip("The Player Kit this ball belongs to.")]
        public GolfPlayerKit kit;
        [Tooltip("The ball's play radius, metres (0.02135 for the regulation 42.7 mm ball). Must match the SphereCollider radius (world scale); the validator warns when it doesn't (ball-radius-mismatch).")]
        public float radius = DefaultBallRadius;
        [Tooltip("Renderer tinted with the player's colour (optional).")]
        public Renderer ballRenderer;
        [Tooltip("Plays the ball's sounds (putt, wall hits, lip-out, cup drop), 3D at the ball (optional).")]
        public AudioSource ballAudio;

        private GolfManager manager;
        private Rigidbody rb;
        private int groundMask;
        private bool puppet;

        private GolfHole hole;
        private bool isActive;
        private bool isMoving;
        private bool isSunk;
        // Where the last putt was taken from (or where the ball was placed, before
        // any putt, or where it rested before a moving piece pushed it). Penalties and
        // Reset send the ball back here, so coming to rest must not move it.
        private Vector3 puttStartCentre;

        // The ball step's state and settings (StepBall), and the wall hits waiting for
        // the next step: what OnCollisionEnter saw, as AddWallHit adds them to a Touch.
        private Vector3[] state;
        private float[] settings;
        private Vector3[] wallHits;
        private Collider ballCollider;

        // A replay behind the owner's putt runs faster than real time until it catches up
        // (ADR-0006): how far behind it still is, and how much faster the last step ran (PhysX
        // moved the ball that much farther, so the velocity it hands back is that much faster).
        private float behind;
        private float lastReplaySpeed = 1f;

        // A resting ball a moving piece woke to be pushed (_WakeToBePushed), where it was, and
        // where the last putt was taken from before that (kept if the push never came).
        private bool pushed;
        private Vector3 wokeAt;
        private Vector3 startBeforePush;

        // Sink animation
        private float sinkTimer;
        private Vector3 sinkFrom;
        private Vector3 sinkTo;
        /// <summary>Seconds a sunk ball takes to drop to the bottom of the cup.</summary>
        public const float SinkDuration = 0.3f;

        private void Start()
        {
            EnsureInit();
            UpdateTicking();
        }

        // ---- Per-frame work ------------------------------------------------
        // Udon calls FixedUpdate and Update only on an enabled behaviour, so the ball switches
        // itself off whenever it has nothing to do each frame: hidden, or waiting at rest (an idle
        // kit's ball, or one waiting for its player's next putt). Every change of state below
        // ends with UpdateTicking. Calls from the kit and the moving pieces still reach it.

        /// <summary>
        /// Whether a ball runs anything per frame: only while it rolls (the ball step) or drops
        /// into the cup (sinkTime seconds after it went in).
        /// </summary>
        public static bool NeedsTick(bool active, bool moving, bool sunk, float sinkTime)
        {
            if (!active) return false;
            if (sunk) return sinkTime < SinkDuration;
            return moving;
        }

        private void UpdateTicking()
        {
            bool tick = NeedsTick(isActive, isMoving, isSunk, sinkTimer);
            if (enabled != tick) enabled = tick;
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
        /// <summary>The ball's last move was a moving piece pushing it, not a putt.</summary>
        public bool WasPushed() { return pushed; }
        public Vector3 GetCentre() { return transform.position; }
        public GolfHole GetHole() { return hole; }

        /// <summary>
        /// Whether this client plays this ball out from where it is now (PlaysOut): its owner
        /// always does; anyone else only within the world's replay distance of where they stand.
        /// </summary>
        public bool PlaysOutHere()
        {
            EnsureInit();
            VRCPlayerApi viewer = Networking.LocalPlayer;
            // Nobody to measure from (no manager, or no local player yet): play it out.
            if (Manager() == null || viewer == null || !Utilities.IsValid(viewer)) return true;
            return PlaysOut(!puppet, transform.position, viewer.GetPosition(), manager.replayDistance);
        }

        /// <summary>The world's manager, through the kit (it may be set after the ball started).</summary>
        private GolfManager Manager()
        {
            if (manager == null && kit != null) manager = kit.manager;
            return manager;
        }

        // ---- Setup ---------------------------------------------------------

        public void SetPuppet(bool value) { puppet = value; }

        public void SetHole(GolfHole value)
        {
            hole = value;
            settings = null;
            holeFinished = false;
            UpdateFlag();
        }

        private MaterialPropertyBlock lookBlock;

        /// <summary>Show the player's look: their colour, and their pattern's mask (null for Plain, the ball's own art).</summary>
        public void SetLook(Color colour, Texture pattern)
        {
            if (ballRenderer == null) return;
            if (lookBlock == null) lookBlock = new MaterialPropertyBlock();
            ApplyLook(ballRenderer, lookBlock, colour, pattern);
        }

        /// <summary>
        /// Show a look on ball art through per-instance properties, so every ball keeps sharing
        /// one material: the colour tints it, and a pattern's mask replaces its texture.
        /// </summary>
        public static void ApplyLook(Renderer art, MaterialPropertyBlock block, Color colour, Texture pattern)
        {
            if (art == null || block == null) return;
            block.Clear();
            block.SetColor("_Color", colour);
            if (pattern != null) block.SetTexture("_MainTex", pattern);
            art.SetPropertyBlock(block);
        }

        // ---- Trail ---------------------------------------------------------
        // The chosen trail's art is copied under the ball once and kept for when the player picks
        // it again. It draws only while the ball rolls here (ShowsTrail): switched on at each
        // launch, off when the ball comes to rest or drops into the cup (what's drawn fades within
        // the trail's time), and cleared when the ball jumps somewhere, so no streak crosses the course.

        private GameObject[] trailSources = new GameObject[0];
        private GameObject[] trailCopies = new GameObject[0];
        // Each copy's own start and end colours as its art made them, before any player's colour.
        private Color[] trailArtStartColours = new Color[0];
        private Color[] trailArtEndColours = new Color[0];
        private GameObject trailCopy;
        private TrailRenderer trail;

        /// <summary>Use this trail's art (null: No trail), in the player's colour unless the art sets its own.</summary>
        public void SetTrail(GameObject art, Color colour)
        {
            StopTrail(true);
            if (trailCopy != null) trailCopy.SetActive(false);
            trailCopy = null;
            trail = null;
            if (art == null) return;

            int i = GolfPutterHead.IndexOfArt(trailSources, art);
            if (i < 0)
            {
                i = trailSources.Length;
                GameObject copy = GolfPutterHead.CopyUnder(art, transform);
                TrailRenderer t = copy.GetComponentInChildren<TrailRenderer>(true);
                trailSources = GolfPutterHead.Appended(trailSources, art);
                trailCopies = GolfPutterHead.Appended(trailCopies, copy);
                trailArtStartColours = AppendedColour(trailArtStartColours, t != null ? t.startColor : Color.white);
                trailArtEndColours = AppendedColour(trailArtEndColours, t != null ? t.endColor : Color.white);
            }
            trailCopy = trailCopies[i];
            trailCopy.SetActive(true);
            trail = trailCopy.GetComponentInChildren<TrailRenderer>(true);
            if (trail == null) return;
            // Only a change is written: setting a colour would flatten a trail's own gradient (Rainbow's).
            Color[] colours = TrailColours(trailArtStartColours[i], trailArtEndColours[i], colour);
            if (trail.startColor != colours[0]) trail.startColor = colours[0];
            if (trail.endColor != colours[1]) trail.endColor = colours[1];
            StopTrail(true);
        }

        private static Color[] AppendedColour(Color[] list, Color item)
        {
            Color[] longer = new Color[list.Length + 1];
            for (int i = 0; i < list.Length; i++) longer[i] = list[i];
            longer[list.Length] = item;
            return longer;
        }

        /// <summary>The ball starts to roll here: draw the trail if the rules say so (ShowsTrail).</summary>
        private void StartTrail()
        {
            if (trail == null) return;
            bool showOthers = Manager() == null || manager.ShowsOtherTrails();
            trail.emitting = ShowsTrail(!puppet, showOthers, true);
        }

        /// <summary>Stop drawing the trail; a jump (clear) also wipes what was drawn.</summary>
        private void StopTrail(bool clear)
        {
            if (trail == null) return;
            trail.emitting = false;
            if (clear) trail.Clear();
        }

        /// <summary>Whether the ball's trail is drawing now (for tests and checks).</summary>
        public bool IsTrailDrawing()
        {
            return trail != null && trail.emitting;
        }

        // ---- The flag ------------------------------------------------------
        // The player's own ball fades its hole's flag out on their screen while it is near the cup
        // (GolfHole.HidesFlag), and back in when it leaves, the hole is finished or the ball is
        // hidden; other players' balls never touch it, and nothing is synced. Checked each step while
        // the ball rolls and whenever it is placed, comes to rest, drops in or is hidden.

        private GolfHole flagHiddenAt;
        private bool holeFinished;

        /// <summary>The kit: this hole is finished (sunk, capped at max strokes or skipped), so its flag shows again.</summary>
        public void _HoleFinished()
        {
            holeFinished = true;
            UpdateFlag();
        }

        private void UpdateFlag()
        {
            GolfHole hides = null;
            if (!puppet && isActive && hole != null && hole.cup != null && Manager() != null
                && GolfHole.HidesFlag(transform.position, hole.cup.position, manager.flagHideDistance, holeFinished || isSunk))
                hides = hole;
            if (hides == flagHiddenAt) return;
            if (flagHiddenAt != null) flagHiddenAt.SetFlagShown(true);
            flagHiddenAt = hides;
            if (hides != null) hides.SetFlagShown(false);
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
        /// placed (the tee, or a resumed rest spot) if there has been no putt since, or to
        /// where it rested before a moving piece pushed it.
        /// </summary>
        public void _ReturnToLastRest()
        {
            PlaceCentreAt(puttStartCentre);
        }

        /// <summary>Remote correction: rest exactly where the owner says.</summary>
        public void SnapTo(Vector3 centre)
        {
            // A replay that ends a hair from the owner's rest spot keeps its trail fading out.
            PlaceAt(centre, JumpWipesTrail(transform.position, centre));
        }

        public void _Hide()
        {
            EnsureInit();
            isActive = false;
            isMoving = false;
            isSunk = false;
            rb.isKinematic = true;
            StopTrail(true);
            gameObject.SetActive(false);
            UpdateTicking();
            UpdateFlag();
        }

        /// <summary>Launch the ball. Only works while it is at rest.</summary>
        public bool Strike(Vector3 velocity)
        {
            if (!IsAtRest()) return false;
            EnsureInit();
            puttStartCentre = rb.position;
            Launch(velocity);
            // The owner's putt, or another player's replayed: everyone nearby hears it.
            if (Manager() != null)
            {
                float strength = manager.PuttStrength(velocity);
                PlaySound(GolfSoundSet.SoundPutt, GolfSoundSet.StrengthVolume(strength), GolfSoundSet.StrengthPitch(strength));
            }
            return true;
        }

        /// <summary>
        /// Replay another player's putt, struck behindSeconds before it arrived here: it runs
        /// faster than real time until it catches up, so it meets every moving piece at the same
        /// point in its cycle as the owner's ball did (ADR-0006).
        /// </summary>
        public bool Replay(Vector3 velocity, float behindSeconds)
        {
            if (!Strike(velocity)) return false;
            behind = Mathf.Max(0f, behindSeconds);
            return true;
        }

        /// <summary>
        /// A moving piece is about to reach this resting ball: let PhysX push it. It plays out
        /// like a putt, and its owner reports where it comes to rest, with no stroke added. A
        /// penalty on the way (pinned until stuck, knocked out of bounds or into a hazard) sends it
        /// back to where it rested before the push, not to where the last putt was taken from.
        /// Only where the ball plays out (PlaysOutHere).
        /// </summary>
        public void _WakeToBePushed()
        {
            // Beyond the replay distance another player's ball isn't pushed here either: it
            // appears where its owner reports it came to rest (ADR-0008).
            if (!IsAtRest() || !PlaysOutHere()) return;
            EnsureInit();
            wokeAt = rb.position;
            startBeforePush = puttStartCentre;
            puttStartCentre = wokeAt;
            Launch(Vector3.zero);
            pushed = true;
        }

        private void Launch(Vector3 velocity)
        {
            rb.isKinematic = false;
            rb.WakeUp();
            rb.velocity = velocity;
            rb.angularVelocity = Vector3.zero;   // a real putt launches with almost no spin: it skids, then rolls
            isMoving = true;
            pushed = false;
            behind = 0f;
            lastReplaySpeed = 1f;
            state = LaunchedBall(rb.position, velocity);
            settings = null;                     // pick up any change to the hole's or world's settings
            wallHits = Touch(Vector3.zero, 0f, ZoneInPlay);
            StartTrail();
            UpdateTicking();
        }

        public void PlaceCentreAt(Vector3 centre)
        {
            PlaceAt(centre, true);
        }

        /// <summary>Put the ball at rest here; a jump also wipes what its trail drew.</summary>
        private void PlaceAt(Vector3 centre, bool jumped)
        {
            EnsureInit();
            gameObject.SetActive(true);
            isActive = true;
            isSunk = false;
            isMoving = false;
            pushed = false;
            behind = 0f;
            rb.isKinematic = true;
            transform.position = centre;
            rb.position = centre;
            puttStartCentre = centre;
            StopTrail(jumped);
            UpdateTicking();
            UpdateFlag();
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
            if (Manager() == null) return;
            if (settings == null) settings = BuildSettings();

            // We decide when the ball rests, not PhysX (sleepThreshold isn't exposed to
            // Udon, and PhysX would otherwise freeze it below ~0.1 m/s).
            rb.WakeUp();
            Vector3 pos = rb.position;

            int zone = ZoneInPlay;
            if (hole != null)
            {
                bool fellOff = hole.tee != null && pos.y < hole.tee.position.y - manager.killDepth;
                if (fellOff) zone = ZoneOutOfBounds;
                else if (hole.IsInHazard(pos)) zone = ZoneHazard;
                else if (!hole.IsInBounds(pos)) zone = ZoneOutOfBounds;
            }

            // A replay still behind its putt plays this step faster than real time: PhysX moves the
            // ball replaySpeed times as far, so the velocity goes over scaled up and comes back so.
            // (A moving part, which runs at real time, pushes a catching-up ball at only its share;
            // catching up takes a fraction of a second, before a putt reaches any piece.)
            float dt = Time.fixedDeltaTime;
            float replaySpeed = ReplaySpeed(behind, dt);
            behind = StillBehind(behind, replaySpeed, dt);
            Vector3 velocity = rb.velocity / lastReplaySpeed;

            // The ground it touches (FindGround: a ramp tilts it, the loop turns it right round) and its friction.
            Vector3[] touch = FindGround(wallHits, state, pos, radius, groundMask, zone);
            wallHits = Touch(Vector3.zero, 0f, ZoneInPlay);
            state = StepBall(state, pos, velocity, touch, settings, dt * replaySpeed);

            int events = BallEvents(state);
            if ((events & (BallWallHit | BallLipOut | BallSunk)) != 0) PlayStepSounds(events, BallWallHitStrength(state));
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
            rb.velocity = BallVelocity(state) * replaySpeed;
            rb.angularVelocity = BallSpin(state) * replaySpeed;
            lastReplaySpeed = replaySpeed;
            UpdateFlag();
        }

        // ---- Sounds --------------------------------------------------------

        /// <summary>The sounds of a step's events this client plays (GolfSoundSet.PlaysFromBall): an observer's replay never sounds the cup drop.</summary>
        private void PlayStepSounds(int events, float wallSpeed)
        {
            int[] sounds = GolfSoundSet.BallStepSounds(events);
            foreach (int sound in sounds)
            {
                if (!GolfSoundSet.PlaysFromBall(sound, !puppet)) continue;
                if (sound == GolfSoundSet.SoundWallHit)
                {
                    if (!GolfSoundSet.WallHitHeard(wallSpeed)) continue;
                    float strength = GolfSoundSet.WallHitStrength(wallSpeed);
                    PlaySound(sound, GolfSoundSet.StrengthVolume(strength), GolfSoundSet.StrengthPitch(strength));
                }
                else PlaySound(sound, 1f, 1f);
            }
        }

        /// <summary>Play a ball sound (a GolfSoundSet.Sound*) at the ball, with its course's sound set and falloff.</summary>
        public void PlaySound(int sound, float volume, float pitch)
        {
            if (ballAudio == null || kit == null || Manager() == null) return;
            GolfSoundSet set = kit.GetSoundSet();
            if (set == null) return;
            ballAudio.maxDistance = kit.GetSoundFalloff();
            set.Play(ballAudio, sound, manager.LoudnessFor(volume), pitch);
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
            if (Manager() == null) return;

            ContactPoint contact = collision.GetContact(0);
            Vector3 n = contact.normal;
            if (Vector3.Dot(n, contact.point - rb.position) > 0f) n = -n;   // point from the wall to the ball
            if (IsGround(state, n)) return;                                  // floor, ramp or loop, not a wall

            float e = manager.defaultWallRestitution;
            float mu = manager.defaultWallFriction;
            Vector3 wallVelocity = Vector3.zero;
            Collider other = collision.collider;
            if (other != null)
            {
                PhysicMaterial m = other.sharedMaterial;
                if (m != null)
                {
                    e = m.bounciness;
                    mu = m.dynamicFriction;
                }
                // A moving piece's part bounces the ball off as it moves.
                GolfMovingPiece piece = other.GetComponentInParent<GolfMovingPiece>();
                if (piece != null && piece.IsPart(other)) wallVelocity = piece.PartVelocityAt(contact.point);
            }
            wallHits = AddMovingWallHit(wallHits, n, e, mu, wallVelocity);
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
        //   gravity along a slope. "The surface" is the ground it touches, found along that ground's
        //   normal (FindGround), so it rolls up the loop's walls and across its ceiling, keeping its
        //   speed round the curve (RoundTheCurve). The spec's one deviation from #13, #34.
        // - Walls: the rail's restitution; a gripping ball keeps ~0.69 of its sideways speed,
        //   a glancing one slips and loses μ·(1+e)·|vn| instead, whichever leaves more.
        // - Rails: a ball that meets a rail side on, too gently to bounce, rolls along it, and
        //   on along the next piece's rail as if there were no join (#69). Where two pieces' rails
        //   meet, PhysX meets the ball with the next one's at a slight angle (each piece's wall
        //   collider recedes near its joins) and pushes it off, back against its way. So while the
        //   ball keeps to the line it met the rail on: PhysX's push off it is undone, and a wall
        //   hit within ~10° of the rail is the rail carried on, not a bounce. A wall across its way
        //   (a bank wedge, an end) bounces it as ever.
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
        /// <summary>A wall hit slower than this into the wall doesn't bounce: the ball rolls along it.</summary>
        private const float WallSlide = 0.02f;
        /// <summary>How far the ball's centre may get from the line it met a rail on and still roll along it.</summary>
        private const float RailReach = 0.005f;
        /// <summary>A wall hit within about 10° of the rail the ball rolls along is that rail, carried on by the next piece.</summary>
        private const float RailJoinCos = 0.985f;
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
        /// <summary>The layer every ball is on, which the editor's setup creates.</summary>
        public const string BallLayerName = "MiniGolfBall";

        // Ball state slots
        private const int StatePosition = 0;  // centre at this step (the start of the next swept cup test)
        private const int StateVelocity = 1;  // velocity handed to PhysX (also the speed into a wall hit)
        private const int StateSpin = 2;      // angular velocity, rad/s
        private const int StateTimers = 3;    // x: seconds slow, y: seconds moving, z: this pass over the cup (Cup*)
        private const int StateEvents = 4;    // x: events this step (Ball* flags), y: wall hit strength
        private const int StateGround = 5;    // the normal of the ground it touched this step, zero in the air (GroundProbe)
        private const int StateRail = 6;      // the normal of the rail it rolls along, zero when none (see Rails)
        private const int StateRailAt = 7;    // its centre when it met that rail
        private const int StateLength = 8;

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
        private const int TouchWalls = 2;     // up to two wall hits since the last step, in the order they came: the normal
        private const int MaxWallHits = 2;    //   (from the wall to the ball, zero = none), (restitution, friction, 0), then
        private const int WallHitLength = 3;  //   the wall's velocity where the ball met it (zero but for a moving part)
        private const int TouchLength = TouchWalls + WallHitLength * MaxWallHits;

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
            return AddMovingWallHit(touch, normal, restitution, friction, Vector3.zero);
        }

        /// <summary>
        /// The same touch plus a hit from a moving piece's part, whose surface moved at wallVelocity
        /// where the ball met it: the ball bounces off it the way it would off a still wall, seen
        /// from the part.
        /// </summary>
        public static Vector3[] AddMovingWallHit(Vector3[] touch, Vector3 normal, float restitution, float friction, Vector3 wallVelocity)
        {
            Vector3[] next = CopyTouch(touch);
            for (int i = 0; i < MaxWallHits; i++)
            {
                int slot = TouchWalls + WallHitLength * i;
                if (next[slot] != Vector3.zero) continue;
                next[slot] = normal;
                next[slot + 1] = new Vector3(restitution, friction, 0f);
                next[slot + 2] = wallVelocity;
                break;
            }
            return next;
        }

        public static Vector3 BallVelocity(Vector3[] ball) { return ball[StateVelocity]; }
        public static Vector3 BallSpin(Vector3[] ball) { return ball[StateSpin]; }
        public static int BallEvents(Vector3[] ball) { return (int)ball[StateEvents].x; }
        /// <summary>How fast the ball was moving into the wall it hit this step, m/s.</summary>
        public static float BallWallHitStrength(Vector3[] ball) { return ball[StateEvents].y; }

        // ---- Ground ---------------------------------------------------------
        //
        // The ball is grounded on the surface it touches, not by a straight-down raycast (the spec's
        // one deviation, #34): it looks for its ground along the normal of the ground it touched last
        // step, so it stays grounded right round the loop, up its walls and across its ceiling. A putt
        // or a ball in the air looks straight down. Everything it looks along comes from the ball's
        // state, so a replay finds the same ground the owner's ball did (ADR-0001).

        /// <summary>How far past the ball's surface it still counts as touching the ground.</summary>
        public const float GroundReach = 0.01f;

        /// <summary>Which way the ball looks for its ground next step: into the ground it touched this step, or down.</summary>
        public static Vector3 GroundProbe(Vector3[] ball)
        {
            Vector3 n = ball[StateGround];
            return n == Vector3.zero ? Vector3.down : -n;
        }

        /// <summary>
        /// Whether something the ball meets, with this normal (from it to the ball), is ground rather
        /// than a wall: it faces up (a floor, a ramp), or it faces the way the ground the ball rolls on
        /// does (the loop's green, met afresh on its walls or ceiling).
        /// </summary>
        public static bool IsGround(Vector3[] ball, Vector3 normal)
        {
            return Mathf.Abs(normal.y) > 0.7f || Vector3.Dot(normal, ball[StateGround]) > 0.9f;
        }

        /// <summary>
        /// The touch with the ground the ball at centre touches next step (see GroundProbe) and that
        /// ground's friction, or with no ground if it touches none within GroundReach; mask is the
        /// layers that can be ground. Not a rule but the gathering FixedUpdate does for StepBall: it
        /// reads the scene, and lives here so the PhysX tests gather the ground exactly the same way.
        /// </summary>
        public static Vector3[] FindGround(Vector3[] touch, Vector3[] ball, Vector3 centre, float radius, int mask, int zone)
        {
            Vector3 probe = GroundProbe(ball);
            RaycastHit hit;
            bool found = Physics.Raycast(centre, probe, out hit, radius + GroundReach, mask, QueryTriggerInteraction.Ignore);
            // Off the edge of a wall or ceiling it rolled on: the ground under it, if there is any.
            if (!found && probe != Vector3.down)
                found = Physics.Raycast(centre, Vector3.down, out hit, radius + GroundReach, mask, QueryTriggerInteraction.Ignore);
            if (!found) return WithGround(touch, Vector3.zero, 0f, zone);
            float friction = DefaultSurfaceFriction;
            PhysicMaterial m = hit.collider != null ? hit.collider.sharedMaterial : null;
            if (m != null) friction = m.dynamicFriction;
            return WithGround(touch, hit.normal, friction, zone);
        }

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

            // Walls: bounce the speed the ball had going into each, one after the other. A moving
            // part bounces it the same way as seen from the part, so the ball goes with the part.
            Vector3 vIn = ball[StateVelocity];
            // Rails: a ball rolling along one rolls on along the next piece's (see Rails).
            Vector3 rail = ball[StateRail];
            Vector3 railAt = ball[StateRailAt];
            if (rail != Vector3.zero && Mathf.Abs(Vector3.Dot(position - railAt, rail)) > RailReach) rail = Vector3.zero;
            if (rail != Vector3.zero)
            {
                float off = Vector3.Dot(v, rail) - Mathf.Max(0f, Vector3.Dot(vIn, rail));
                if (off > 0f)
                {
                    // PhysX pushed it off the rail: it met the next piece's rail at the join. Undo
                    // the push, off the rail and back along it (on the ground it rolls on).
                    v -= off * rail;
                    Vector3 ground = touch[TouchGround] != Vector3.zero ? touch[TouchGround] : Vector3.up;
                    Vector3 along = Vector3.Cross(rail, ground).normalized;
                    v += Vector3.Dot(vIn - v, along) * along;
                }
            }
            for (int i = 0; i < MaxWallHits; i++)
            {
                int slot = TouchWalls + WallHitLength * i;
                Vector3 wn = touch[slot];
                if (wn == Vector3.zero) break;
                Vector3 wallVelocity = touch[slot + 2];
                bool still = wallVelocity == Vector3.zero;
                if (still && rail != Vector3.zero && Vector3.Dot(wn, rail) > RailJoinCos && Vector3.Dot(vIn, rail) >= -WallSlide) continue;   // the rail, carried on
                Vector3 vRel = vIn - wallVelocity;
                float vn = Vector3.Dot(vRel, wn);
                if (vn >= -WallSlide)
                {
                    // Not moving into it: rolling along it, if it's still and not moving away.
                    if (still && vn <= WallSlide)
                    {
                        rail = wn;
                        railAt = position;
                    }
                    continue;
                }
                float e = touch[slot + 1].x;
                float mu = touch[slot + 1].y;
                Vector3 vt = vRel - vn * wn;
                float vtMag = vt.magnitude;
                float keep = settings[SettingWallTangentKeep];
                if (vtMag > 1e-4f) keep = Mathf.Max(keep, 1f - mu * (1f + e) * (-vn) / vtMag);
                keep = Mathf.Clamp01(keep);
                Vector3 vOut = wallVelocity + vt * keep - e * vn * wn;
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
                if ((events & BallWallHit) == 0) vt = RoundTheCurve(vt, ball[StateVelocity], w, ball[StateGround], n, r);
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
                    // Never on a wall or ceiling (the loop's): only on ground below it, gentle enough to hold it.
                    bool canRestHere = cosT > 0f && (5f / 7f) * Gravity * sinT <= greenSpeed;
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
            next[StateGround] = n;
            next[StateRail] = rail;
            next[StateRailAt] = railAt;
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
        /// A ball rolling into a green that curves up into its way (the loop, a ramp's foot) keeps its
        /// speed round the curve. PhysX keeps it out of the green by stopping the part of its velocity
        /// that goes into it, a little at each step, which would cost a fifth of its speed by the top
        /// of the loop; the green does no work on the ball, so that part is turned along the green
        /// instead: along this ground it keeps the speed it had along the last one. vt is its velocity
        /// along the ground n now (from PhysX), handed what the last step gave PhysX, spin its spin
        /// then, and lastGround the ground it touched then (zero in the air: it landed). Only a
        /// rolling ball: a skidding one plays as it always has (the ramp's no-hop checks, #33, are
        /// set on that). Over a crest or on the level nothing goes into the green, so nothing changes.
        /// </summary>
        private static Vector3 RoundTheCurve(Vector3 vt, Vector3 handed, Vector3 spin, Vector3 lastGround, Vector3 n, float r)
        {
            if (lastGround == Vector3.zero) return vt;
            Vector3 along = handed - Vector3.Dot(handed, lastGround) * lastGround;   // what it had along the last ground
            if ((along - r * Vector3.Cross(spin, lastGround)).magnitude > RollingSlip) return vt;
            float had = along.magnitude, speed = vt.magnitude;
            if (Vector3.Dot(along, n) > -1e-4f * had) return vt;
            if (speed < 1e-4f || speed >= had) return vt;
            return vt * (had / speed);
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

        // ---- Replays and pushes (ADR-0006) ---------------------------------

        /// <summary>How much faster than real time a replay behind its putt may run: briefly, and not so fast that it looks wrong.</summary>
        public const float FastestReplay = 2f;

        /// <summary>
        /// How far behind the owner's putt a replay starts: from the server time it was struck
        /// to the server time it arrived, never negative (clocks differ a little), and never more
        /// than any putt can roll before it counts as stuck.
        /// </summary>
        public static float ReplayBehind(double struckAt, double arrivedAt)
        {
            double behind = arrivedAt - struckAt;
            if (behind <= 0.0) return 0f;
            return behind >= DefaultStuckTimeout ? DefaultStuckTimeout : (float)behind;
        }

        /// <summary>How much faster than real time a replay plays its next step of dt, while it is behind seconds behind.</summary>
        public static float ReplaySpeed(float behind, float dt)
        {
            if (behind <= 0f || dt <= 0f) return 1f;
            return Mathf.Min(FastestReplay, 1f + behind / dt);
        }

        /// <summary>How far behind a replay still is after a step of dt played at speed.</summary>
        public static float StillBehind(float behind, float speed, float dt)
        {
            float left = behind - (speed - 1f) * dt;
            return left > 1e-5f ? left : 0f;   // what rounding leaves over is caught up
        }

        // ---- Replay distance (ADR-0008) ------------------------------------

        /// <summary>The world's replay distance unless the creator sets another (GolfManager.replayDistance, which starts from it like the other world defaults here), metres.</summary>
        public const float DefaultReplayDistance = 25f;

        /// <summary>
        /// Whether this client plays a ball's putts out with physics: always its own ball; another
        /// player's only within the replay distance of the viewer (the local player). Farther away
        /// it skips the roll and appears at its rest spot when the owner reports it.
        /// </summary>
        public static bool PlaysOut(bool ownBall, Vector3 ballCentre, Vector3 viewer, float replayDistance)
        {
            if (ownBall) return true;
            if (replayDistance <= 0f) return false;
            return (ballCentre - viewer).sqrMagnitude <= replayDistance * replayDistance;
        }

        // ---- Trails (the catalog's trail slot) ------------------------------

        /// <summary>
        /// Whether a ball draws its trail now: only while it rolls here (played out on this client:
        /// the player's own, or another player's replayed within the replay distance; a ball that
        /// jumps to its rest spot never rolls here), and another player's only while the local
        /// player shows other players' trails.
        /// </summary>
        public static bool ShowsTrail(bool ownBall, bool showOtherPlayersTrails, bool rollingHere)
        {
            if (!rollingHere) return false;
            return ownBall || showOtherPlayersTrails;
        }

        /// <summary>
        /// A trail's start and end colours: a white trail (its art sets no colour) takes the ball's
        /// colour, keeping its own fade (alpha); one whose art sets a colour keeps it.
        /// </summary>
        public static Color[] TrailColours(Color artStart, Color artEnd, Color ball)
        {
            Color[] colours = new Color[2];
            if (IsWhite(artStart) && IsWhite(artEnd))
            {
                colours[0] = new Color(ball.r, ball.g, ball.b, artStart.a);
                colours[1] = new Color(ball.r, ball.g, ball.b, artEnd.a);
            }
            else
            {
                colours[0] = artStart;
                colours[1] = artEnd;
            }
            return colours;
        }

        /// <summary>How far a ball may be moved and its trail still fade where it is, rather than be wiped, metres.</summary>
        public const float TrailJump = 0.05f;

        /// <summary>
        /// Whether moving a ball from one spot to another is a jump that wipes what its trail drew
        /// (so no streak crosses the course), rather than the small correction to a rest spot at
        /// the end of a replay.
        /// </summary>
        public static bool JumpWipesTrail(Vector3 from, Vector3 to)
        {
            return (to - from).sqrMagnitude > TrailJump * TrailJump;
        }

        private static bool IsWhite(Color c)
        {
            return c.r >= 0.99f && c.g >= 0.99f && c.b >= 0.99f;
        }

        /// <summary>
        /// Whether a ball woken for a push came to rest anywhere new: moved less than 2 mm, it was
        /// only woken, never pushed, and its rest spot stands.
        /// </summary>
        public static bool WasMovedByPush(Vector3 wokeAt, Vector3 restedAt)
        {
            return (restedAt - wokeAt).sqrMagnitude > 0.002f * 0.002f;
        }

        // ---- Dropping into the cup (#76) -----------------------------------
        // Once the ball step (or the owner's report) has sunk the ball, it drops into the cup: a
        // short scripted fall, purely a look, the same on every client. The owner's ball and a replay
        // that sank drop from where they are; a ball that never rolled to the cup here (beyond the
        // replay distance, a late joiner's, or a replay that ended elsewhere) appears at the cup and
        // drops in. Every one comes to rest on the bottom of the cup, under its centre. The cup's art
        // shows the inside of the hole (see the Hole prefab's Cup Hole); the drop needs nothing of it.

        /// <summary>
        /// Where a sunk ball's drop starts: where it is, when it is at the cup (its centre over the
        /// hole or touching its rim, at the green's level), or else at the cup's centre on the green.
        /// </summary>
        public static Vector3 SinkDropFrom(Vector3 ballCentre, Vector3 cupCentre, float cupRadius, float ballRadius)
        {
            float dx = ballCentre.x - cupCentre.x;
            float dz = ballCentre.z - cupCentre.z;
            float dy = ballCentre.y - cupCentre.y;
            float reach = cupRadius + ballRadius;
            bool atCup = dx * dx + dz * dz <= reach * reach && dy >= -ballRadius && dy <= ballRadius * 2.5f;
            return atCup ? ballCentre : cupCentre + Vector3.up * ballRadius;
        }

        /// <summary>Where a sunk ball comes to rest: on the bottom of the cup (GolfHole.CupDepth down), under its centre.</summary>
        public static Vector3 SunkRestCentre(Vector3 cupCentre, float ballRadius)
        {
            return cupCentre + Vector3.up * (ballRadius - GolfHole.CupDepth);
        }

        /// <summary>
        /// Where the ball is a share t (0 to 1) of the way through its drop from one spot to the
        /// other: it carries on across the opening, slowing (ease out), as it falls ever faster
        /// (ease in), so it is over the middle of the hole before it is below the green.
        /// </summary>
        public static Vector3 SinkDropAt(Vector3 from, Vector3 to, float t)
        {
            t = Mathf.Clamp01(t);
            float across = 1f - (1f - t) * (1f - t);
            float down = t * t;
            return new Vector3(
                Mathf.Lerp(from.x, to.x, across),
                Mathf.Lerp(from.y, to.y, down),
                Mathf.Lerp(from.z, to.z, across));
        }

        private void Update()
        {
            StepSink(Time.deltaTime);
        }

        /// <summary>Carry a sunk ball's drop into the cup this many seconds further (each frame, while it drops).</summary>
        public void StepSink(float seconds)
        {
            if (!isSunk || sinkTimer >= SinkDuration) return;
            sinkTimer += seconds;
            transform.position = SinkDropAt(sinkFrom, sinkTo, sinkTimer / SinkDuration);
            if (sinkTimer >= SinkDuration) UpdateTicking();   // down in the cup: nothing more to do
        }

        private void Settle()
        {
            rb.velocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
            isMoving = false;
            StopTrail(false);
            UpdateTicking();
            if (pushed && !WasMovedByPush(wokeAt, rb.position))
            {
                // Woken for a push that never came: back where it was, as it was, with nothing to report.
                transform.position = wokeAt;
                rb.position = wokeAt;
                puttStartCentre = startBeforePush;
                UpdateFlag();
                return;
            }
            UpdateFlag();   // where it came to rest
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
            Vector3 c = hole.cup.position;
            sinkFrom = SinkDropFrom(transform.position, c, hole.cupRadius, radius);
            sinkTo = SunkRestCentre(c, radius);
            // A ball that never rolled to the cup here appears there: what its trail drew is wiped.
            StopTrail(sinkFrom != transform.position);
            transform.position = sinkFrom;
            UpdateTicking();
            UpdateFlag();
        }
    }
}
