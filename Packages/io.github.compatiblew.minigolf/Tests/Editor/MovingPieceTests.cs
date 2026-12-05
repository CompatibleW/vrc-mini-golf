using NUnit.Framework;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// A moving piece's pose is a pure function of the server time, its period and its phase
    /// offset (ADR-0006), so every client already agrees where it is, with nothing synced.
    /// </summary>
    public class MovingPieceTests
    {
        private const float Tolerance = 1e-4f;

        [Test]
        public void A_cycle_is_how_far_through_its_period_the_piece_is()
        {
            Assert.AreEqual(0.125f, GolfMovingPiece.CycleAt(1000.5, 4f, 0f), Tolerance);
            Assert.AreEqual(0.625f, GolfMovingPiece.CycleAt(1000.5, 4f, 0.5f), Tolerance, "the phase offset moves it on");
            Assert.AreEqual(0.0f, GolfMovingPiece.CycleAt(1004.0, 4f, 0f), Tolerance, "a whole number of periods later it starts again");
        }

        [Test]
        public void The_cycle_is_exact_late_into_a_long_running_server_clock()
        {
            // A server clock a year in, where a float could no longer tell milliseconds apart.
            const double yearIn = 365.0 * 24 * 3600;
            Assert.AreEqual(0.25f, GolfMovingPiece.CycleAt(yearIn + 1.5, 6f, 0f), Tolerance);
            Assert.AreEqual(0.2525f, GolfMovingPiece.CycleAt(yearIn + 1.515, 6f, 0f), Tolerance);
        }

        [Test]
        public void A_period_shorter_than_the_shortest_runs_at_the_shortest()
        {
            float shortest = GolfMovingPiece.ShortestPeriod;
            Assert.AreEqual(GolfMovingPiece.CycleAt(10.3, shortest, 0f), GolfMovingPiece.CycleAt(10.3, 0f, 0f), Tolerance);
            Assert.AreEqual(GolfMovingPiece.CycleAt(10.3, shortest, 0f), GolfMovingPiece.CycleAt(10.3, -2f, 0f), Tolerance);
        }

        [Test]
        public void A_pieces_clock_moves_one_physics_step_at_a_time_though_the_server_clock_moves_once_a_frame()
        {
            // A slow frame rate: three physics steps of 0.02 s a frame. The server clock reads the
            // time at the start of each frame, so it stands still across a frame's steps.
            const float dt = 0.02f;
            double frameStart = 5000.0, clock = frameStart, last = clock;
            for (int frame = 0; frame < 50; frame++)
            {
                for (int step = 0; step < 3; step++)
                {
                    clock = GolfMovingPiece.NextClock(clock, dt, frameStart);
                    Assert.AreEqual(dt, clock - last, 0.002, "one step on, frame " + frame + " step " + step);
                    Assert.AreEqual(frameStart, clock, 3 * dt, "and with the server clock");
                    last = clock;
                }
                frameStart += 3 * dt;
            }
        }

        [Test]
        public void A_pieces_clock_jumps_with_a_server_clock_that_jumps()
        {
            double clock = GolfMovingPiece.NextClock(5000.0, 0.02f, 5001.0);
            Assert.AreEqual(5001.0, clock, 1e-6, "a second out is resynced at once");
        }

        [Test]
        public void A_windmill_turns_clockwise_seen_from_the_tee_once_a_period()
        {
            // The blades turn about the part's own z, which points down the lane, away from the tee.
            Quaternion quarter = GolfMovingPiece.PartRotation(GolfMovingPiece.MotionTurn, 0.25f, Quaternion.identity);
            AssertNear(Vector3.right, quarter * Vector3.up, "a blade pointing up points right a quarter period on");
            Quaternion half = GolfMovingPiece.PartRotation(GolfMovingPiece.MotionTurn, 0.5f, Quaternion.identity);
            AssertNear(Vector3.down, half * Vector3.up, "and down half a period on");
            Assert.AreEqual(GolfMovingPiece.PartPosition(GolfMovingPiece.MotionTurn, 0.3f, new Vector3(1f, 2f, 3f), Quaternion.identity, 0.29f),
                new Vector3(1f, 2f, 3f), "a windmill turns in place");
        }

        [Test]
        public void A_slider_slides_its_travel_each_way_and_back_once_a_period()
        {
            var rest = new Vector3(0f, 0.05f, 1f);
            Quaternion yaw = Quaternion.Euler(0f, 90f, 0f);   // its own x is the world's -z
            AssertNear(rest, Slide(0f, rest, Quaternion.identity), "in the middle at the start");
            AssertNear(rest + new Vector3(0.29f, 0f, 0f), Slide(0.25f, rest, Quaternion.identity), "a travel along its own x a quarter in");
            AssertNear(rest, Slide(0.5f, rest, Quaternion.identity), "back in the middle half way");
            AssertNear(rest - new Vector3(0.29f, 0f, 0f), Slide(0.75f, rest, Quaternion.identity), "a travel the other way three quarters in");
            AssertNear(rest + new Vector3(0f, 0f, -0.29f), Slide(0.25f, rest, yaw), "along its own x, however it is turned");
            Assert.AreEqual(Quaternion.identity, GolfMovingPiece.PartRotation(GolfMovingPiece.MotionSlide, 0.3f, Quaternion.identity), "a slider never turns");
        }

        [Test]
        public void A_windmill_blade_tip_moves_round_at_its_circumference_per_period()
        {
            // Hub at the origin, blade tip straight down at 0.35 m, a 6 s period, a quarter turn
            // in: the tip (now pointing left, clockwise from down) moves up at 2π·0.35/6 m/s.
            Vector3 tip = GolfMovingPiece.PartRotation(GolfMovingPiece.MotionTurn, 0.25f, Quaternion.identity) * (Vector3.down * 0.35f);
            AssertNear(Vector3.left * 0.35f, tip, "where the tip is");
            Vector3 v = GolfMovingPiece.PartVelocity(GolfMovingPiece.MotionTurn, 0.25f, 6f, 0f, Vector3.zero, Quaternion.identity, tip);
            AssertNear(Vector3.up * (2f * Mathf.PI * 0.35f / 6f), v, "how fast it moves");
        }

        [Test]
        public void A_slider_moves_fastest_through_the_middle_and_stops_at_each_end()
        {
            Vector3 middle = GolfMovingPiece.PartVelocity(GolfMovingPiece.MotionSlide, 0f, 4f, 0.29f, Vector3.zero, Quaternion.identity, Vector3.zero);
            AssertNear(Vector3.right * (2f * Mathf.PI * 0.29f / 4f), middle, "through the middle");
            Vector3 end = GolfMovingPiece.PartVelocity(GolfMovingPiece.MotionSlide, 0.25f, 4f, 0.29f, Vector3.zero, Quaternion.identity, Vector3.zero);
            AssertNear(Vector3.zero, end, "at the end of its travel");
        }

        // ---- The ball meeting a moving part (the ball step) ------------------------------------

        private const float Dt = 1f / 90f;

        /// <summary>One step of a ball in the air (so only the wall acts on it sideways), hit by a wall moving at wallVelocity.</summary>
        private static Vector3 AfterMovingWallHit(Vector3 ballVelocity, Vector3 normal, Vector3 wallVelocity)
        {
            Vector3[] ball = GolfBall.LaunchedBall(Vector3.up, ballVelocity);
            Vector3[] touch = GolfBall.AddMovingWallHit(GolfBall.Touch(Vector3.zero, 0f, GolfBall.ZoneInPlay), normal, 0.65f, 0.25f, wallVelocity);
            ball = GolfBall.StepBall(ball, Vector3.up, ballVelocity, touch, GolfBall.DefaultSettings(), Dt);
            Assert.IsTrue((GolfBall.BallEvents(ball) & GolfBall.BallWallHit) != 0, "a wall hit");
            Vector3 v = GolfBall.BallVelocity(ball);
            return new Vector3(v.x, 0f, v.z);
        }

        [Test]
        public void A_still_ball_struck_by_a_moving_part_leaves_faster_than_the_part()
        {
            // At restitution e, a ball at rest struck square-on by a wall moving at u leaves at (1 + e)·u.
            Vector3 v = AfterMovingWallHit(Vector3.zero, Vector3.right, new Vector3(0.5f, 0f, 0f));
            AssertNear(new Vector3(0.825f, 0f, 0f), v, "pushed off at 1.65 × 0.5 m/s");
        }

        [Test]
        public void A_ball_that_catches_up_with_a_part_moving_away_follows_it_slowly()
        {
            // Rolling at 1 m/s into a part moving away at 0.5 m/s: it meets it at 0.5 m/s, and comes
            // off at the part's 0.5 less 0.65 × 0.5, still going the same way.
            Vector3 v = AfterMovingWallHit(new Vector3(0f, 0f, 1f), Vector3.back, new Vector3(0f, 0f, 0.5f));
            AssertNear(new Vector3(0f, 0f, 0.175f), v, "0.175 m/s on, behind the part");
        }

        [Test]
        public void A_still_wall_bounces_a_ball_as_it_always_has()
        {
            Vector3 v = AfterMovingWallHit(new Vector3(0f, 0f, 1f), Vector3.back, Vector3.zero);
            AssertNear(new Vector3(0f, 0f, -0.65f), v, "straight back at 0.65 of its speed");
        }

        [Test]
        public void A_ball_beside_a_part_sliding_past_it_is_not_bounced()
        {
            Vector3[] ball = GolfBall.LaunchedBall(Vector3.up, Vector3.zero);
            Vector3[] touch = GolfBall.AddMovingWallHit(GolfBall.Touch(Vector3.zero, 0f, GolfBall.ZoneInPlay), Vector3.right, 0.65f, 0.25f, new Vector3(0f, 0f, 0.5f));
            ball = GolfBall.StepBall(ball, Vector3.up, Vector3.zero, touch, GolfBall.DefaultSettings(), Dt);
            Assert.AreEqual(0, GolfBall.BallEvents(ball) & GolfBall.BallWallHit, "moving along its face, not into it");
        }

        // ---- Replays catch up with the owner (ADR-0006) ---------------------------------------

        [Test]
        public void A_replay_that_is_behind_runs_at_twice_real_time_until_it_has_caught_up()
        {
            float behind = 0.3f, realTime = 0f, replayTime = 0f;
            while (behind > 0f && realTime < 5f)
            {
                float speed = GolfBall.ReplaySpeed(behind, Dt);
                Assert.That(speed, Is.InRange(1f, GolfBall.FastestReplay), "never faster than the fastest replay");
                behind = GolfBall.StillBehind(behind, speed, Dt);
                realTime += Dt;
                replayTime += speed * Dt;
            }
            Assert.AreEqual(2f, GolfBall.FastestReplay, "twice real time at most");
            Assert.AreEqual(0.3f, realTime, 1.5f * Dt, "caught up after as long again as it was behind (to a step)");
            Assert.AreEqual(realTime + 0.3f, replayTime, 1e-4f, "and has played the time it was behind");
        }

        [Test]
        public void A_replay_that_is_not_behind_runs_at_real_time()
        {
            Assert.AreEqual(1f, GolfBall.ReplaySpeed(0f, Dt));
            Assert.AreEqual(0f, GolfBall.StillBehind(0f, 1f, Dt));
        }

        [Test]
        public void A_replay_starts_as_far_behind_as_the_putt_was_struck_before_it_arrived()
        {
            Assert.AreEqual(0.25f, GolfBall.ReplayBehind(5000.0, 5000.25), 1e-5f);
            Assert.AreEqual(0f, GolfBall.ReplayBehind(5000.25, 5000.0), "a clock a little ahead never runs a replay backwards");
            Assert.AreEqual(GolfBall.DefaultStuckTimeout, GolfBall.ReplayBehind(0.0, 5000.0), "never further behind than any putt can roll");
        }

        // ---- Pushes ----------------------------------------------------------------------------

        [Test]
        public void A_push_to_a_new_rest_spot_adds_no_stroke_and_saves_the_spot()
        {
            int[] round = GolfPlayerKit.StepRound(GolfPlayerKit.NewRound(3), GolfPlayerKit.EventStartRound, 10, true);
            round = GolfPlayerKit.StepRound(round, GolfPlayerKit.EventPutt, 10, true);
            round = GolfPlayerKit.StepRound(round, GolfPlayerKit.EventBallAtRest, 10, true);

            // A moving piece pushes the resting ball; the owner reports where it comes to rest.
            int[] pushed = GolfPlayerKit.StepRound(round, GolfPlayerKit.EventBallAtRest, 10, true);

            Assert.AreEqual(1, GolfPlayerKit.RoundStrokes(pushed), "still the one putt");
            Assert.AreEqual(GolfPlayerKit.PhasePlaying, GolfPlayerKit.RoundPhase(pushed), "still on the hole");
            Assert.IsTrue(GolfPlayerKit.HasOutcome(pushed, GolfPlayerKit.OutcomeSaveNow), "the new rest spot is saved");
            Assert.IsFalse(GolfPlayerKit.RestartsStrokeClock(round, pushed), "and a push is no stroke for the abandon clock");
        }

        [Test]
        public void A_ball_woken_for_a_push_that_never_came_is_not_a_new_rest_spot()
        {
            var woke = new Vector3(1f, 0.07f, 2f);
            Assert.IsFalse(GolfBall.WasMovedByPush(woke, woke + new Vector3(0.001f, 0f, 0f)), "a millimetre is the same spot");
            Assert.IsTrue(GolfBall.WasMovedByPush(woke, woke + new Vector3(0f, 0f, 0.05f)), "five centimetres is a new one");
        }

        private static Vector3 Slide(float cycle, Vector3 rest, Quaternion rotation)
        {
            return GolfMovingPiece.PartPosition(GolfMovingPiece.MotionSlide, cycle, rest, rotation, 0.29f);
        }

        private static void AssertNear(Vector3 expected, Vector3 actual, string what)
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(Tolerance), what + ": expected " + expected.ToString("F4") + ", got " + actual.ToString("F4"));
        }
    }
}
