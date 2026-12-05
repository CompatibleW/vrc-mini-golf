using NUnit.Framework;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The ball is grounded on the surface it touches, not by a straight-down raycast (the spec's
    /// one deviation, #23 and #34), so it can roll right round the loop: up its walls and across
    /// its ceiling. Plain StepBall calls (the spec's seam B).
    /// </summary>
    public class GroundingTests
    {
        private const float Dt = 1f / 90f;
        private static readonly float R = GolfBall.DefaultBallRadius;

        [Test]
        public void A_putt_looks_for_its_ground_straight_down()
        {
            Vector3[] ball = GolfBall.LaunchedBall(new Vector3(0f, R, 0f), new Vector3(0f, 0f, 2f));

            Assert.AreEqual(Vector3.down, GolfBall.GroundProbe(ball));
        }

        [Test]
        public void A_ball_rolling_up_a_wall_of_the_loop_looks_for_its_ground_in_that_wall()
        {
            // The loop's far wall, standing across the ball's way: its green faces back along -z.
            Vector3 wall = Vector3.back;
            Vector3[] ball = GolfBall.LaunchedBall(Vector3.zero, new Vector3(0f, 3f, 0f));

            ball = GolfBall.StepBall(ball, Vector3.zero, new Vector3(0f, 3f, 0f), GolfBall.Touch(wall, 0.35f, GolfBall.ZoneInPlay), GolfBall.DefaultSettings(), Dt);

            Assert.AreEqual(Vector3.forward, GolfBall.GroundProbe(ball), "along the wall's normal, into it");
        }

        [Test]
        public void A_ball_in_the_air_looks_for_its_ground_straight_down_again()
        {
            Vector3[] ball = GolfBall.LaunchedBall(Vector3.zero, new Vector3(0f, 3f, 0f));
            ball = GolfBall.StepBall(ball, Vector3.zero, new Vector3(0f, 3f, 0f), GolfBall.Touch(Vector3.back, 0.35f, GolfBall.ZoneInPlay), GolfBall.DefaultSettings(), Dt);

            ball = GolfBall.StepBall(ball, Vector3.zero, GolfBall.BallVelocity(ball), GolfBall.Touch(Vector3.zero, 0f, GolfBall.ZoneInPlay), GolfBall.DefaultSettings(), Dt);

            Assert.AreEqual(Vector3.down, GolfBall.GroundProbe(ball));
        }

        [Test]
        public void Meeting_the_green_it_rolls_on_round_the_loop_again_is_not_hitting_a_wall()
        {
            // Rolling up the loop's far wall (its green faces back along -z), the ball touches it afresh.
            Vector3[] ball = GolfBall.LaunchedBall(Vector3.zero, new Vector3(0f, 3f, 0f));
            ball = GolfBall.StepBall(ball, Vector3.zero, new Vector3(0f, 3f, 0f), GolfBall.Touch(Vector3.back, 0.35f, GolfBall.ZoneInPlay), GolfBall.DefaultSettings(), Dt);

            Assert.IsTrue(GolfBall.IsGround(ball, Quaternion.Euler(-5f, 0f, 0f) * Vector3.back), "the loop's green, a little further round");
            Assert.IsFalse(GolfBall.IsGround(ball, Vector3.right), "a rail beside it");
        }

        [Test]
        public void A_putt_meets_the_ground_facing_up_and_walls_standing_up()
        {
            Vector3[] ball = GolfBall.LaunchedBall(new Vector3(0f, R, 0f), new Vector3(0f, 0f, 2f));

            Assert.IsTrue(GolfBall.IsGround(ball, Quaternion.Euler(14f, 0f, 0f) * Vector3.up), "a ramp");
            Assert.IsFalse(GolfBall.IsGround(ball, Vector3.back), "a wall, or the loop's green met from the air");
        }

        // ---- Rolling round a curve -------------------------------------------------------------

        /// <summary>A ball rolling along +z on a level green at about 3 m/s (putted at 4.2, it has stopped skidding).</summary>
        private static Vector3[] RollingOnTheLevel()
        {
            Vector3[] ball = GolfBall.LaunchedBall(Vector3.zero, new Vector3(0f, 0f, 4.2f));
            Vector3[] level = GolfBall.Touch(Vector3.up, 0.35f, GolfBall.ZoneInPlay);
            for (int i = 0; i < 90; i++)
            {
                Vector3 v = GolfBall.BallVelocity(ball);
                v.y = 0f;   // PhysX: the green holds it up
                ball = GolfBall.StepBall(ball, Vector3.zero, v, level, GolfBall.DefaultSettings(), Dt);
            }
            return ball;
        }

        /// <summary>
        /// One step onto a green tilted some degrees about x (up ahead of the ball when positive), with PhysX's
        /// part done the way it does it: the velocity handed over, less any part of it into the green.
        /// </summary>
        /// <returns>Its speed along the tilted green after the step.</returns>
        private static float StepOntoTilt(Vector3[] ball, float degrees, out float speedBefore)
        {
            Vector3 handed = GolfBall.BallVelocity(ball);
            speedBefore = new Vector3(handed.x, 0f, handed.z).magnitude;   // along the level green
            Vector3 n = Quaternion.Euler(-degrees, 0f, 0f) * Vector3.up;
            float into = Vector3.Dot(handed, n);
            Vector3 fromPhysX = into < 0f ? handed - into * n : handed;
            ball = GolfBall.StepBall(ball, Vector3.zero, fromPhysX, GolfBall.Touch(n, 0.35f, GolfBall.ZoneInPlay), GolfBall.DefaultSettings(), Dt);
            Vector3 v = GolfBall.BallVelocity(ball);
            return (v - Vector3.Dot(v, n) * n).magnitude;
        }

        [Test]
        public void A_ball_rolling_into_a_green_that_curves_up_keeps_its_speed_round_the_curve()
        {
            float after = StepOntoTilt(RollingOnTheLevel(), 8f, out float before);

            // Turned 8° up by the green, it slows only by the green speed and by rolling 8° uphill
            // for one step, as on a smooth curve: PhysX alone would also take the 1% (3 cm/s) of
            // its speed that went into the green.
            float expected = before - (GolfBall.DefaultGreenSpeed + 5f / 7f * 9.81f * Mathf.Sin(8f * Mathf.Deg2Rad)) * Dt;
            Assert.That(after, Is.EqualTo(expected).Within(0.003f));
        }

        [Test]
        public void A_ball_rolling_over_a_crest_gains_no_speed_but_from_rolling_downhill()
        {
            float after = StepOntoTilt(RollingOnTheLevel(), -8f, out float before);

            float downhill = before + (5f / 7f * 9.81f * Mathf.Sin(8f * Mathf.Deg2Rad) - GolfBall.DefaultGreenSpeed) * Dt;
            Assert.That(after, Is.LessThanOrEqualTo(downhill));
        }

        [Test]
        public void A_ball_never_rests_on_the_loops_ceiling()
        {
            Vector3[] ball = GolfBall.LaunchedBall(Vector3.zero, Vector3.zero);
            Vector3[] ceiling = GolfBall.Touch(Vector3.down, 0.35f, GolfBall.ZoneInPlay);
            int events = 0;
            for (int i = 0; i < 90; i++)
            {
                ball = GolfBall.StepBall(ball, Vector3.zero, Vector3.zero, ceiling, GolfBall.DefaultSettings(), Dt);
                events |= GolfBall.BallEvents(ball);
            }

            Assert.AreEqual(0, events & GolfBall.BallAtRest);
        }
    }
}
