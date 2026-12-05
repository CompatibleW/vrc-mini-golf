using NUnit.Framework;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// A sunk ball drops into the cup (#76), the same way for its owner, for observers who replay
    /// the putt, for observers beyond the replay distance and for late joiners: it is purely a look,
    /// after the ball step has decided the sink (the cup rule and its numbers are untouched).
    /// </summary>
    public class CupDropTests
    {
        private const float R = 0.054f;                       // a regulation cup
        private const float r = GolfBall.DefaultBallRadius;   // a regulation ball
        private static readonly Vector3 Cup = new Vector3(2f, 0.5f, -1f);

        private static void Near(Vector3 expected, Vector3 actual, string what)
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(1e-5f), what + ": expected " + expected.ToString("F4") + ", was " + actual.ToString("F4"));
        }

        // ---- Where it comes to rest ------------------------------------------------------------

        [Test]
        public void A_sunk_ball_rests_on_the_bottom_of_a_regulation_cup_under_its_centre()
        {
            // A regulation cup is 4 in (101.6 mm) deep: the ball's centre is its radius above that.
            Near(new Vector3(2f, 0.5f - 0.1016f + r, -1f), GolfBall.SunkRestCentre(Cup, r), "rest");
        }

        // ---- Where the drop starts -------------------------------------------------------------

        [Test]
        public void A_ball_sunk_over_the_cup_drops_from_where_it_is()
        {
            // The owner's ball, and a replay that sank too: the step sank it with its centre over the hole.
            Vector3 over = Cup + new Vector3(0.03f, r, 0.01f);
            Near(over, GolfBall.SinkDropFrom(over, Cup, R, r), "over the hole");
        }

        [Test]
        public void A_ball_sunk_just_past_the_rim_still_drops_from_where_it_is()
        {
            // The step can sink a slow ball whose centre has just crossed the far rim.
            Vector3 past = Cup + new Vector3(R + 0.01f, r, 0f);
            Near(past, GolfBall.SinkDropFrom(past, Cup, R, r), "just past the rim");
        }

        [Test]
        public void A_ball_that_never_rolled_to_the_cup_here_drops_from_the_cups_centre_on_the_green()
        {
            // Beyond the replay distance it waits where it was putted from; a late joiner's was never
            // placed; a replay can end elsewhere. Each appears at the cup and drops in.
            Vector3 onTheGreen = Cup + Vector3.up * r;
            Near(onTheGreen, GolfBall.SinkDropFrom(Cup + new Vector3(0f, r, -3f), Cup, R, r), "putted from 3 m away");
            Near(onTheGreen, GolfBall.SinkDropFrom(Vector3.zero, Cup, R, r), "never placed");
            Near(onTheGreen, GolfBall.SinkDropFrom(Cup + new Vector3(0f, 0.5f, 0f), Cup, R, r), "above the cup, not on the green");
        }

        // ---- The drop --------------------------------------------------------------------------

        [Test]
        public void The_drop_runs_from_its_start_to_the_rest_spot()
        {
            Vector3 from = Cup + new Vector3(0.04f, r, 0f);
            Vector3 to = GolfBall.SunkRestCentre(Cup, r);
            Near(from, GolfBall.SinkDropAt(from, to, 0f), "start");
            Near(to, GolfBall.SinkDropAt(from, to, 1f), "end");
        }

        [Test]
        public void The_drop_falls_ever_faster_and_never_rises()
        {
            Vector3 from = Cup + new Vector3(0.04f, r, 0f);
            Vector3 to = GolfBall.SunkRestCentre(Cup, r);
            float lastY = from.y, lastFall = 0f;
            for (int i = 1; i <= 20; i++)
            {
                float y = GolfBall.SinkDropAt(from, to, i / 20f).y;
                float fall = lastY - y;
                Assert.That(fall, Is.GreaterThanOrEqualTo(lastFall - 1e-6f), "step " + i + " falls at least as far as the last");
                lastY = y;
                lastFall = fall;
            }
        }

        [Test]
        public void Once_the_ball_is_below_the_green_it_is_wholly_inside_the_hole()
        {
            // So it reads as dropping through the opening, never through the green, from wherever
            // over the hole the step sank it (as far out as the far rim).
            foreach (Vector3 offset in new[] { new Vector3(R, 0f, 0f), new Vector3(-0.03f, 0f, 0.04f), Vector3.zero })
            {
                Vector3 from = Cup + offset + Vector3.up * r;
                Vector3 to = GolfBall.SunkRestCentre(Cup, r);
                for (int i = 0; i <= 50; i++)
                {
                    Vector3 at = GolfBall.SinkDropAt(from, to, i / 50f);
                    if (at.y + r >= Cup.y) continue;   // some of it still above the green
                    float fromAxis = new Vector2(at.x - Cup.x, at.z - Cup.z).magnitude;
                    Assert.That(fromAxis + r, Is.LessThanOrEqualTo(R + 1e-5f), "from " + offset + ", at " + i / 50f);
                }
            }
        }

        // ---- A ball dropping in ----------------------------------------------------------------

        private GameObject made;
        private GolfHole hole;

        [SetUp]
        public void MakeHole()
        {
            made = new GameObject("Hole");
            hole = made.AddComponent<GolfHole>();
            var cup = new GameObject("Cup").transform;
            cup.SetParent(made.transform, false);
            cup.position = Cup;
            hole.cup = cup;
            hole.cupRadius = R;
        }

        [TearDown]
        public void RemoveHole()
        {
            Object.DestroyImmediate(made);
        }

        private GolfBall NewBall()
        {
            var go = new GameObject("Ball");
            go.transform.SetParent(made.transform, false);
            go.AddComponent<SphereCollider>().radius = r;
            go.AddComponent<Rigidbody>();
            return go.AddComponent<GolfBall>();
        }

        /// <summary>The ball's drop, run to the end the way frames would run it.</summary>
        private static void DropAllTheWay(GolfBall ball)
        {
            for (int i = 0; i < 100 && ball.enabled; i++) ball.StepSink(1f / 72f);
        }

        [Test]
        public void A_ball_sunk_over_the_cup_drops_from_there_to_the_bottom_and_then_does_nothing_per_frame()
        {
            // The owner's ball (and a replay's) sinks with its centre over the hole.
            GolfBall ball = NewBall();
            Vector3 over = Cup + new Vector3(0.02f, r, 0.01f);
            ball.PlaceOnSurface(over - Vector3.up * r, hole);
            ball._ForceSink();

            Near(over, ball.GetCentre(), "it starts where it sank");
            Assert.IsTrue(ball.enabled, "dropping");
            ball.StepSink(GolfBall.SinkDuration / 2f);
            Assert.That(ball.GetCentre().y, Is.LessThan(over.y), "on its way down");
            DropAllTheWay(ball);
            Near(GolfBall.SunkRestCentre(Cup, r), ball.GetCentre(), "on the bottom of the cup");
            Assert.IsFalse(ball.enabled, "down in the cup: switched off");
        }

        [Test]
        public void A_ball_putted_out_of_the_replay_distance_appears_at_the_cup_and_drops_in()
        {
            GolfBall ball = NewBall();
            ball.SetPuppet(true);
            ball.PlaceOnSurface(Cup + new Vector3(0f, 0f, -3f), hole);   // waiting where it was putted from
            ball._ForceSink();                                           // the owner reports the sink

            Near(Cup + Vector3.up * r, ball.GetCentre(), "at the cup, on the green");
            DropAllTheWay(ball);
            Near(GolfBall.SunkRestCentre(Cup, r), ball.GetCentre(), "on the bottom of the cup");
        }

        [Test]
        public void A_late_joiner_sees_an_already_sunk_ball_drop_into_its_cup()
        {
            GolfBall ball = NewBall();
            ball.SetPuppet(true);
            ball._Hide();          // a fresh copy, never placed
            ball.SetHole(hole);
            ball._ForceSink();

            Assert.IsTrue(ball.gameObject.activeSelf, "shown");
            Assert.IsTrue(ball.IsSunk());
            DropAllTheWay(ball);
            Near(GolfBall.SunkRestCentre(Cup, r), ball.GetCentre(), "on the bottom of the cup");
        }
    }
}
