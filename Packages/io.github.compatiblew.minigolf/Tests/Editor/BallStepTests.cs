using NUnit.Framework;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The spec's (#23) seam B: the ball's static per-step function (GolfBall.StepBall), driven by a small
    /// stand-in for PhysX (BallRun) that only moves the ball and keeps it on the ground and
    /// out of rails. The expected values are the sign-off checks from #13 and the spec (#23),
    /// on the default green unless a test says otherwise.
    /// </summary>
    public class BallStepTests
    {
        // VRChat ties the fixed step to the display rate, so every distance check runs at a
        // fast and a slow step.
        private const float Quest = 1f / 90f;
        private const float Unity = 0.02f;

        [TestCase(Quest)]
        [TestCase(Unity)]
        public void A_2_5_m_per_s_putt_travels_2_8_to_3_4_m_of_which_0_3_to_0_6_m_is_skid(float dt)
        {
            BallRun run = BallRun.Flat(dt);
            run.Putt(new Vector3(0f, 0f, 2.5f));

            Assert.IsTrue(run.EndedWith(GolfBall.BallAtRest), "comes to rest");
            Assert.That(run.Distance, Is.InRange(2.8f, 3.4f), "distance");
            Assert.That(run.SkidDistance, Is.InRange(0.3f, 0.6f), "skid");
        }

        [TestCase(0.46f)]   // fast (Stimp 12 ft)
        [TestCase(0.85f)]   // slow (Stimp 6.5 ft)
        public void The_distance_of_a_2_5_m_per_s_putt_scales_with_green_speed(float greenSpeed)
        {
            BallRun run = BallRun.Flat(Quest).WithGreenSpeed(greenSpeed);
            run.Putt(new Vector3(0f, 0f, 2.5f));

            float scale = GolfBall.DefaultGreenSpeed / greenSpeed;
            Assert.IsTrue(run.EndedWith(GolfBall.BallAtRest), "comes to rest");
            Assert.That(run.Distance, Is.InRange(2.8f * scale, 3.4f * scale));
        }

        [Test]
        public void A_putt_rolls_at_five_sevenths_of_its_launch_speed()
        {
            BallRun run = BallRun.Flat(Quest);
            run.Putt(new Vector3(0f, 0f, 2.5f));

            Assert.That(run.RollingStartSpeed, Is.EqualTo(2.5f * 5f / 7f).Within(0.03f));
        }

        [TestCase(Quest)]
        [TestCase(Unity)]
        public void A_1_6_m_per_s_putt_into_a_rail_at_45_degrees_bounces_back(float dt)
        {
            // A rail with the shipped Wall surface 0.3 m to the left.
            BallRun run = BallRun.Flat(dt).WithRail(new Vector3(-0.3f, 0f, 0f), Vector3.right, 0.65f, 0.25f);
            float along = 1.6f * Mathf.Sqrt(0.5f);
            run.Putt(new Vector3(-along, 0f, along));

            Assert.IsTrue(run.Had(GolfBall.BallWallHit), "hits the rail");
            // It skids ~0.18 m, then rolls at 5/7 of 1.6 m/s for ~0.21 m: about 1.03 m/s at
            // the rail, 0.73 m/s of it into the rail.
            Assert.That(run.WallHitStrength, Is.InRange(0.65f, 0.8f), "hit strength: its speed into the rail");
            Assert.That(run.VelocityOffRail.x, Is.GreaterThan(0.4f), "comes back off the rail");
            Assert.That(run.Position.x, Is.GreaterThan(-0.3f + run.Radius + 0.05f), "and rolls away from it");
        }

        [Test]
        public void A_ball_that_hits_both_rails_of_a_corner_in_one_step_bounces_off_both()
        {
            // Into the corner of rails facing +x and +z, at 1 m/s on each axis.
            Vector3 into = new Vector3(-1f, 0f, -1f);
            Vector3[] ball = GolfBall.LaunchedBall(new Vector3(0f, GolfBall.DefaultBallRadius, 0f), into);
            Vector3[] touch = GolfBall.Touch(Vector3.up, 0.35f, GolfBall.ZoneInPlay);
            touch = GolfBall.AddWallHit(touch, Vector3.right, 0.65f, 0.25f);
            touch = GolfBall.AddWallHit(touch, Vector3.forward, 0.65f, 0.25f);

            ball = GolfBall.StepBall(ball, new Vector3(0f, GolfBall.DefaultBallRadius, 0f), Vector3.zero, touch, GolfBall.DefaultSettings(), 1e-6f);

            // Each rail sends back 0.65 of the speed into it and keeps 0.69 of the speed along
            // it, one after the other: 0.65 × 0.69 ≈ 0.45 m/s out along each axis.
            Vector3 v = GolfBall.BallVelocity(ball);
            Assert.That(v.x, Is.EqualTo(0.45f).Within(0.01f), "off the first rail");
            Assert.That(v.z, Is.EqualTo(0.45f).Within(0.01f), "off the second rail");
            Assert.That(GolfBall.BallWallHitStrength(ball), Is.EqualTo(1f).Within(0.01f));
        }

        // ---- Rails across joins (#69) ----------------------------------------------------------
        //
        // A ball rolling along a rail (to its left, facing +x) at 2 m/s, which it met side on, too
        // gently to bounce. At a join PhysX meets it with the next piece's rail at a slight angle,
        // and pushes it off, back against its way.

        private static readonly float R = GolfBall.DefaultBallRadius;
        private static readonly Vector3 Along = new Vector3(0f, 0f, 2f);

        private static Vector3[] RollingAlongARail()
        {
            var at = new Vector3(0f, R, 0f);
            Vector3[] ball = GolfBall.LaunchedBall(at, Along + new Vector3(-0.01f, 0f, 0f));
            Vector3[] touch = GolfBall.AddWallHit(GolfBall.Touch(Vector3.up, 0.35f, GolfBall.ZoneInPlay), Vector3.right, 0.65f, 0.25f);
            return GolfBall.StepBall(ball, at, Along, touch, GolfBall.DefaultSettings(), Quest);
        }

        /// <summary>The next step, a step further along, PhysX's velocity and any wall hit given.</summary>
        private static Vector3[] NextStep(Vector3[] ball, Vector3 offTheRail, Vector3 physX, Vector3 hit)
        {
            Vector3[] touch = GolfBall.Touch(Vector3.up, 0.35f, GolfBall.ZoneInPlay);
            if (hit != Vector3.zero) touch = GolfBall.AddWallHit(touch, hit, 0.65f, 0.25f);
            Vector3 at = new Vector3(0f, R, 0f) + Along * Quest + offTheRail;
            return GolfBall.StepBall(ball, at, physX, touch, GolfBall.DefaultSettings(), Quest);
        }

        /// <summary>A wall's normal turned by some degrees from the rail's, back against the ball's way.</summary>
        private static Vector3 Turned(float degrees)
        {
            return Quaternion.Euler(0f, degrees, 0f) * Vector3.right;
        }

        [Test]
        public void A_ball_rolling_along_a_rail_rolls_on_along_the_next_pieces_rail_as_if_there_were_no_join()
        {
            Vector3[] ball = RollingAlongARail();
            Vector3 plain = GolfBall.BallVelocity(NextStep(ball, Vector3.zero, GolfBall.BallVelocity(ball), Vector3.zero));

            // The next rail turned 3° and PhysX's push off it.
            Vector3 pushed = GolfBall.BallVelocity(ball) + 0.1f * Turned(3f);
            Vector3[] next = NextStep(ball, Vector3.zero, pushed, Turned(3f));

            Assert.AreEqual(0, GolfBall.BallEvents(next) & GolfBall.BallWallHit, "no bounce off it");
            Assert.That(Vector3.Distance(GolfBall.BallVelocity(next), plain), Is.LessThan(1e-4f), "rolling on as along one rail");
        }

        [Test]
        public void A_ball_rolling_along_a_rail_still_bounces_off_a_wall_across_its_way()
        {
            // A bank wedge's face, at 45° to the rail.
            Vector3[] next = NextStep(RollingAlongARail(), Vector3.zero, Along, Turned(45f));

            Assert.AreNotEqual(0, GolfBall.BallEvents(next) & GolfBall.BallWallHit, "it bounces");
            Assert.That(GolfBall.BallVelocity(next).x, Is.GreaterThan(0.5f), "away from the rail");
        }

        [Test]
        public void A_ball_that_has_left_a_rail_bounces_off_the_next_as_before()
        {
            // 1 cm off the line it rolled along the rail on.
            Vector3[] next = NextStep(RollingAlongARail(), new Vector3(0.01f, 0f, 0f), Along, Turned(3f));

            Assert.AreNotEqual(0, GolfBall.BallEvents(next) & GolfBall.BallWallHit, "it bounces");
        }

        [Test]
        public void A_putt_that_dies_on_a_5_5_degree_slope_rolls_back_off_it()
        {
            BallRun run = BallRun.Flat(Quest).WithSlope(0.5f, 3f, 5.5f);
            run.Putt(new Vector3(0f, 0f, 2f));

            Assert.That(run.FurthestZ, Is.InRange(0.6f, 3f), "dies on the slope");
            Assert.IsTrue(run.EndedWith(GolfBall.BallAtRest), "comes to rest");
            Assert.That(run.Position.z, Is.LessThan(0.5f), "at the foot of the slope, not on it");
        }

        [Test]
        public void A_putt_that_dies_on_a_3_degree_slope_rests_on_it()
        {
            BallRun run = BallRun.Flat(Quest).WithSlope(0.5f, 3f, 3f);
            run.Putt(new Vector3(0f, 0f, 2f));

            Assert.IsTrue(run.EndedWith(GolfBall.BallAtRest), "comes to rest");
            Assert.That(run.Position.z, Is.InRange(0.5f, 3f), "on the slope");
        }

        [Test]
        public void An_8_m_per_s_putt_starts_rolling_sooner_than_under_v0_1()
        {
            BallRun now = BallRun.Flat(Quest);
            now.Putt(new Vector3(0f, 0f, 8f));
            // v0.1: spin capped at 200 rad/s, so the ball couldn't roll above 4.8 m/s, on
            // averaged ball/green friction of 0.375.
            BallRun v01 = BallRun.Flat(Quest).WithMaxSpin(200f);
            v01.GreenFriction = 0.375f;
            v01.Putt(new Vector3(0f, 0f, 8f));

            Assert.That(now.SkidTime, Is.LessThan(v01.SkidTime), "skids for less time");
            Assert.That(now.SkidDistance, Is.LessThan(v01.SkidDistance), "skids a shorter way");
            Assert.That(now.RollingStartSpeed, Is.EqualTo(8f * 5f / 7f).Within(0.1f), "rolls at 5/7 of launch speed");
        }

        // ---- Cup ----------------------------------------------------------

        private const float Cup = 0.054f;

        [Test]
        public void The_fastest_drop_through_the_dead_centre_is_1_2_to_1_6_m_per_s()
        {
            Assert.That(FastestDrop(0f), Is.InRange(1.2f, 1.6f));
        }

        [Test]
        public void The_fastest_drop_85_percent_off_centre_is_at_most_0_7_m_per_s()
        {
            Assert.That(FastestDrop(0.85f), Is.InRange(0.01f, 0.7f));
        }

        [Test]
        public void The_fastest_drop_95_percent_off_centre_is_at_most_0_35_m_per_s()
        {
            Assert.That(FastestDrop(0.95f), Is.LessThanOrEqualTo(0.35f));
        }

        // The cup's bug from playtests (#68): the rim used to kick a too-fast ball 20–60° away from
        // the cup the instant its centre reached the rim. Over a real cup the ball's centre is over
        // the hole: it starts to drop, and the far rim catches it. Every force the cup puts on it
        // points back toward the cup's middle, so the ball curls around the rim, never away from it.

        [TestCase(0f)]
        [TestCase(0.6f)]
        [TestCase(-0.6f)]
        [TestCase(0.85f)]
        [TestCase(-0.85f)]
        [TestCase(0.95f)]
        [TestCase(-0.95f)]
        public void Reaching_the_rim_too_fast_neither_turns_nor_slows_the_ball(float offset)
        {
            Vector3[] ball = CrossCup(offset, 3f, GolfBall.DefaultSettings());

            Vector3 v = GolfBall.BallVelocity(ball);
            Assert.AreEqual(0, GolfBall.BallEvents(ball) & GolfBall.BallSunk, "too fast to drop");
            Assert.That(v.x, Is.EqualTo(0f).Within(1e-4f), "not turned");
            Assert.That(v.z, Is.EqualTo(3f).Within(1e-3f), "not slowed");
        }

        [Test]
        public void A_ball_too_fast_for_the_cup_curls_around_the_rim_never_away_from_it(
            [Values(-0.95f, -0.85f, -0.6f, -0.3f, 0.3f, 0.6f, 0.85f, 0.95f)] float offset,
            [Values(1.1f, 1.6f, 3f)] float timesItsDropSpeed,
            [Values(Quest, Unity)] float dt)
        {
            float dropSpeed = GolfBall.FastestDrop(Mathf.Abs(offset) * Cup, Cup, GolfBall.DefaultBallRadius, GolfBall.DefaultCupForgiveness);
            float speed = Mathf.Max(0.3f, timesItsDropSpeed * dropSpeed);
            BallRun run = OverTheCup(offset, speed, dt);

            Vector3 v = run.VelocityPastCup;
            Assert.AreNotEqual(Vector3.zero, v, "passed the cup");
            float turn = TurnDegrees(v);
            Assert.That(turn * Mathf.Sign(offset), Is.LessThanOrEqualTo(0.01f), "turned toward the cup's side of its path, or not at all");
            Assert.That(Mathf.Abs(turn), Is.LessThan(35f), "turned " + turn + "°: it rolls on past the rim");
            float kept = new Vector2(v.x, v.z).magnitude / speed;
            Assert.That(kept, Is.InRange(0.25f, 1f), "speed kept");
        }

        [TestCase(0.85f)]
        [TestCase(-0.85f)]
        public void A_too_fast_ball_well_off_centre_lips_out_around_the_rim(float offset)
        {
            BallRun run = OverTheCup(offset, 1f, Quest);

            Assert.IsTrue(run.Had(GolfBall.BallLipOut), "lips out");
            float turn = TurnDegrees(run.VelocityPastCup);
            Assert.That(-turn * Mathf.Sign(offset), Is.InRange(5f, 35f), "curls around the rim, toward the middle of the cup");
        }

        [Test]
        public void Too_fast_through_the_middle_it_hops_visibly_over_the_cup_and_rolls_on_straight(
            [Values(1.6f, 2f, 3f)] float speed,
            [Values(Quest, Unity)] float dt)
        {
            BallRun run = OverTheCup(0f, speed, dt);

            // Visible: at least a tenth of the ball. Never higher than the ball itself, far below a
            // rail top (12 cm).
            Assert.That(run.HighestHopFromCup, Is.InRange(0.004f, 2f * GolfBall.DefaultBallRadius), "hop height");
            Vector3 v = run.VelocityPastCup;
            Assert.That(Mathf.Abs(v.x), Is.LessThan(1e-3f), "straight on");
            Assert.That(v.z / speed, Is.InRange(0.25f, 0.95f), "slowed by the far rim");
            Assert.IsFalse(run.Had(GolfBall.BallLipOut), "a hop over, not a lip-out");
        }

        [TestCase(0f)]
        [TestCase(0.7f)]
        [TestCase(0.99f)]
        public void A_ball_that_stops_with_its_centre_over_the_hole_drops_in(float offset)
        {
            // It rolls slowly over the rim, then stops there: even at 99% off centre, where the
            // hole is too narrow for any moving ball to drop, nothing holds it up.
            float[] settings = CupSettings();
            float r = settings[GolfBall.SettingBallRadius];
            float x = offset * Cup;
            float rimZ = -Cup * Mathf.Sqrt(1f - offset * offset);
            Vector3 overTheHole = new Vector3(x, r, rimZ + 0.002f);
            Vector3[] ball = GolfBall.LaunchedBall(new Vector3(x, r, rimZ - 0.002f), new Vector3(0f, 0f, 0.05f));
            Vector3[] touch = GolfBall.Touch(Vector3.up, 0.35f, GolfBall.ZoneInPlay);
            ball = GolfBall.StepBall(ball, overTheHole, new Vector3(0f, 0f, 0.05f), touch, settings, Quest);

            int events = 0;
            for (int i = 0; i < 100 && (events & (GolfBall.BallSunk | GolfBall.BallAtRest)) == 0; i++)
            {
                ball = GolfBall.StepBall(ball, overTheHole, Vector3.zero, touch, settings, Quest);
                events = GolfBall.BallEvents(ball);
            }

            Assert.AreEqual(GolfBall.BallSunk, events & (GolfBall.BallSunk | GolfBall.BallAtRest));
        }

        [Test]
        public void A_ball_that_leaves_the_cups_level_over_the_hole_is_not_sunk_later_somewhere_else()
        {
            // It reaches the hole, then is thrown up (off a ramp's lip, say) before reaching the
            // far rim, and lands 0.5 m on, rolling slowly on a line through the cup.
            float[] settings = CupSettings();
            float r = settings[GolfBall.SettingBallRadius];
            Vector3 slow = new Vector3(0f, 0f, 0.3f);
            Vector3[] touch = GolfBall.Touch(Vector3.up, 0.35f, GolfBall.ZoneInPlay);
            Vector3[] ball = GolfBall.LaunchedBall(new Vector3(0f, r, -Cup - 0.01f), new Vector3(0f, 0f, 3f));
            ball = GolfBall.StepBall(ball, new Vector3(0f, r, -0.02f), new Vector3(0f, 0f, 3f), touch, settings, Quest);
            ball = GolfBall.StepBall(ball, new Vector3(0f, r + 0.2f, 0f), new Vector3(0f, 1f, 3f), GolfBall.Touch(Vector3.zero, 0f, GolfBall.ZoneInPlay), settings, Quest);
            ball = GolfBall.StepBall(ball, new Vector3(0f, r, 0.5f), slow, touch, settings, Quest);
            ball = GolfBall.StepBall(ball, new Vector3(0f, r, 0.503f), slow, touch, settings, Quest);

            Assert.AreEqual(0, GolfBall.BallEvents(ball) & (GolfBall.BallSunk | GolfBall.BallLipOut));
            Assert.That(GolfBall.BallVelocity(ball).y, Is.LessThan(0.01f), "no hop far from the cup");
        }

        [Test]
        public void A_ball_that_rolls_back_into_the_hole_after_the_rim_caught_it_drops()
        {
            // Caught by the far rim on the way out, then sent straight back (by an upslope or a
            // rail) before it is a ball's width clear of the cup.
            float[] settings = CupSettings();
            float r = settings[GolfBall.SettingBallRadius];
            Vector3[] touch = GolfBall.Touch(Vector3.up, 0.35f, GolfBall.ZoneInPlay);
            Vector3 fast = new Vector3(0f, 0f, 3f);
            Vector3[] ball = GolfBall.LaunchedBall(new Vector3(0f, r, -0.1f), fast);
            ball = GolfBall.StepBall(ball, new Vector3(0f, r, Cup + 0.005f), fast, touch, settings, Quest);
            Assume.That(GolfBall.BallEvents(ball) & GolfBall.BallSunk, Is.EqualTo(0), "too fast to drop the first time");
            ball = GolfBall.StepBall(ball, new Vector3(0f, r, Cup + 0.015f), new Vector3(0f, 0f, 0.5f), touch, settings, Quest);
            Vector3 back = new Vector3(0f, 0f, -0.3f);
            ball = GolfBall.StepBall(ball, new Vector3(0f, r, Cup - 0.01f), back, touch, settings, Quest);

            Assert.AreEqual(GolfBall.BallSunk, GolfBall.BallEvents(ball) & GolfBall.BallSunk);
        }

        /// <summary>The world's default settings with the cup at the origin.</summary>
        private static float[] CupSettings()
        {
            float[] settings = GolfBall.DefaultSettings();
            settings[GolfBall.SettingCupRadius] = Cup;
            return settings;
        }

        /// <summary>How far a velocity has turned from +z, degrees; + is toward +x.</summary>
        private static float TurnDegrees(Vector3 v)
        {
            return Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
        }

        [TestCase(0.97f)]
        [TestCase(-0.97f)]
        public void A_ball_that_only_clips_the_rim_barely_changes_course(float offset)
        {
            BallRun run = OverTheCup(offset, 1f, Quest);

            Vector3 v = run.VelocityPastCup;
            Assert.That(Mathf.Abs(TurnDegrees(v)), Is.LessThan(3f), "turn");
            Assert.That(v.z, Is.GreaterThan(0.95f), "speed");
        }

        /// <summary>
        /// A ball rolling along +z at speed over a cup at z = 0.3 m, its path offset (a fraction
        /// of the cup radius) to +x of the cup's centre. The green has no grip (0 friction), so
        /// the ball reaches the cup at the speed given.
        /// </summary>
        private static BallRun OverTheCup(float offset, float speed, float dt)
        {
            BallRun run = BallRun.Flat(dt).WithCup(-offset * Cup, 0.3f, Cup);
            run.GreenFriction = 0f;
            run.Putt(new Vector3(0f, 0f, speed));
            return run;
        }

        // #68's reference numbers for the regulation ball (k = 1.1). The 48 mm ball dropped at
        // 1.32, 0.52 and 0.15 m/s.
        [TestCase(0f, 1.44f)]
        [TestCase(0.85f, 0.59f)]
        [TestCase(0.95f, 0.21f)]
        public void The_regulation_ball_drops_at_up_to(float offset, float metresPerSecond)
        {
            Assert.That(FastestDrop(offset), Is.EqualTo(metresPerSecond).Within(0.01f));
        }

        [Test]
        public void More_cup_forgiveness_drops_faster_balls()
        {
            float[] generous = GolfBall.DefaultSettings();
            generous[GolfBall.SettingCupForgiveness] = 1.4f;

            Assert.That(FastestDrop(0.5f, generous), Is.GreaterThan(FastestDrop(0.5f) * 1.2f));
        }

        /// <summary>The fastest a ball can cross the cup at this offset (fraction of its radius) and drop in.</summary>
        private static float FastestDrop(float offset, float[] settings = null)
        {
            settings = settings ?? GolfBall.DefaultSettings();
            float lo = 0f, hi = 5f;
            for (int i = 0; i < 40; i++)
            {
                float mid = (lo + hi) / 2f;
                bool sunk = (GolfBall.BallEvents(CrossCup(offset, mid, settings)) & GolfBall.BallSunk) != 0;
                if (sunk) lo = mid; else hi = mid;
            }
            return lo;
        }

        /// <summary>
        /// One step of a ball rolling along +z at speed over a cup at the origin, its path
        /// offset (a fraction of the cup radius) to +x of the centre. The time step is tiny,
        /// so the speed over the cup is the speed given.
        /// </summary>
        private static Vector3[] CrossCup(float offset, float speed, float[] settings)
        {
            float r = settings[GolfBall.SettingBallRadius];
            settings[GolfBall.SettingCupRadius] = Cup;
            settings[GolfBall.SettingCupX] = 0f;
            settings[GolfBall.SettingCupY] = 0f;
            settings[GolfBall.SettingCupZ] = 0f;
            float x = offset * Cup;
            Vector3 velocity = new Vector3(0f, 0f, speed);
            Vector3[] ball = GolfBall.LaunchedBall(new Vector3(x, r, -Cup - 0.01f), velocity);
            Vector3[] touch = GolfBall.Touch(Vector3.up, 0.35f, GolfBall.ZoneInPlay);
            return GolfBall.StepBall(ball, new Vector3(x, r, 0.005f), velocity, touch, settings, 1e-6f);
        }

        // ---- Ball size -------------------------------------------------------

        private const float RegulationBallRadius = 0.02135f;   // 42.7 mm, against the 108 mm cup

        [Test]
        public void The_ball_is_a_regulation_42_7_mm_ball()
        {
            Assert.AreEqual(RegulationBallRadius, GolfBall.DefaultBallRadius, 1e-6f, "the step's default");
            Assert.AreEqual(RegulationBallRadius, GolfBall.DefaultSettings()[GolfBall.SettingBallRadius], 1e-6f, "the step's settings");
            Assert.AreEqual(RegulationBallRadius, NewComponent<GolfBall>().radius, 1e-6f, "a new ball");
        }

        [Test]
        public void The_player_kits_ball_is_a_regulation_ball_and_its_collider_matches()
        {
            GameObject kit = Compatible.MiniGolf.Editor.MiniGolfPrefabs.Load(Compatible.MiniGolf.Editor.MiniGolfPrefabs.PlayerKit);
            GolfBall ball = kit.GetComponentInChildren<GolfBall>(true);
            SphereCollider collider = ball.GetComponent<SphereCollider>();

            Assert.AreEqual(RegulationBallRadius, ball.radius, 1e-6f, "the ball's radius");
            Assert.AreEqual(RegulationBallRadius, collider.radius * ball.transform.lossyScale.x, 1e-5f, "its collider's, at world scale");
        }

        // ---- Per-hole settings ---------------------------------------------

        [Test]
        public void A_new_hole_uses_the_worlds_green_speed_and_cup_forgiveness()
        {
            GolfManager world = NewComponent<GolfManager>();
            GolfHole hole = NewComponent<GolfHole>();
            world.rollingDeceleration = 0.8f;
            world.captureForgiveness = 1.3f;

            Assert.AreEqual(0.8f, hole.GetGreenSpeed(world));
            Assert.AreEqual(1.3f, hole.GetCupForgiveness(world));
        }

        [Test]
        public void A_hole_with_its_own_green_speed_and_cup_forgiveness_uses_them()
        {
            GolfManager world = NewComponent<GolfManager>();
            GolfHole hole = NewComponent<GolfHole>();
            hole.useWorldGreenSpeed = false;
            hole.greenSpeed = 0.46f;
            hole.useWorldCupForgiveness = false;
            hole.cupForgiveness = 1.4f;

            Assert.AreEqual(0.46f, hole.GetGreenSpeed(world));
            Assert.AreEqual(1.4f, hole.GetCupForgiveness(world));
        }

        [Test]
        public void The_world_defaults_are_the_adopted_model()
        {
            GolfManager world = NewComponent<GolfManager>();
            Assert.AreEqual(0.6f, world.rollingDeceleration, "green speed");
            Assert.AreEqual(1.1f, world.captureForgiveness, "cup forgiveness");
        }

        private readonly System.Collections.Generic.List<GameObject> made = new System.Collections.Generic.List<GameObject>();

        private T NewComponent<T>() where T : Component
        {
            GameObject go = new GameObject(typeof(T).Name);
            made.Add(go);
            return go.AddComponent<T>();
        }

        [TearDown]
        public void DestroyMadeObjects()
        {
            foreach (GameObject go in made) Object.DestroyImmediate(go);
            made.Clear();
        }
    }
}
