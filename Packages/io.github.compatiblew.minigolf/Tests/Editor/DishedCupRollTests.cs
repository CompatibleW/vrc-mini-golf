using System.Collections.Generic;
using System.Linq;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEngine;
using Pieces = Compatible.MiniGolf.Editor.MiniGolfPrefabs.Pieces;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The Dished Cup (#75) with real PhysX (the spec's seam B physics scene): a ball that dies in
    /// the dish rolls on into the cup, a fast one still plays the cup's rules, and its joins never
    /// make the ball hop.
    /// </summary>
    public class DishedCupRollTests
    {
        private const float GreenTop = 0.05f;
        private static readonly float R = GolfBall.DefaultBallRadius;
        /// <summary>The Hole prefab's cup: a regulation 108 mm one.</summary>
        private const float CupRadius = 0.054f;
        /// <summary>A hop: the ball more than 3 mm off the green (PieceRollTests).</summary>
        private const float NoHop = 0.003f;
        /// <summary>A slow green: the slowest a creator is likely to set.</summary>
        private const float SlowGreen = 0.85f;

        /// <summary>
        /// The dished cup with its pivot at the origin: in from a 1 m straight at the back, and on
        /// to a long run of straights at the front and straights at the sides, with each gate open that a test needs.
        /// Returns the dish's cup spot.
        /// </summary>
        private static Vector3 LayOut(PhysXPutt p, bool openFront = false, bool openSides = false)
        {
            p.Piece(Pieces.End, new Vector3(0f, 0f, -1f), 180f);
            p.Piece(Pieces.Straight1, new Vector3(0f, 0f, -1f));
            GameObject dish = p.Piece(Pieces.DishedCup, Vector3.zero);
            if (openFront)
            {
                dish.transform.Find("Gate Front").gameObject.SetActive(false);
                for (int i = 0; i < 6; i++) p.Piece(Pieces.Straight2, new Vector3(0f, 0f, 2f + 2f * i));
                p.Piece(Pieces.End, new Vector3(0f, 0f, 14f));
            }
            if (openSides)
            {
                dish.transform.Find("Gate Left").gameObject.SetActive(false);
                dish.transform.Find("Gate Right").gameObject.SetActive(false);
                p.Piece(Pieces.Straight1, new Vector3(-1f, 0f, 1f), 270f);
                p.Piece(Pieces.End, new Vector3(-2f, 0f, 1f), 270f);
                for (int i = 0; i < 3; i++) p.Piece(Pieces.Straight2, new Vector3(1f + 2f * i, 0f, 1f), 90f);
                p.Piece(Pieces.End, new Vector3(7f, 0f, 1f), 90f);
            }
            Physics.SyncTransforms();
            return dish.transform.Find(Pieces.CupSpot).position;
        }

        /// <summary>The world's settings with the hole's cup on a spot, on a green of some speed.</summary>
        private static float[] CupAt(Vector3 cup, float greenSpeed = GolfBall.DefaultGreenSpeed)
        {
            float[] settings = GolfBall.DefaultSettings();
            settings[GolfBall.SettingGreenSpeed] = greenSpeed;
            settings[GolfBall.SettingCupRadius] = CupRadius;
            settings[GolfBall.SettingCupX] = cup.x;
            settings[GolfBall.SettingCupY] = cup.y;
            settings[GolfBall.SettingCupZ] = cup.z;
            return settings;
        }

        /// <summary>Where a ball's centre is when it sits on the green at a point (seen from above).</summary>
        private static Vector3 SittingAt(float x, float z)
        {
            var from = new Vector3(x, 1f, z);
            Assert.IsTrue(Physics.SphereCast(from, R, Vector3.down, out RaycastHit hit, 2f), "green under " + from);
            return from + Vector3.down * (hit.distance - 0.0005f);
        }

        // ---- Slow balls roll in ----------------------------------------------------------------

        [TestCase(GolfBall.DefaultGreenSpeed)]
        [TestCase(SlowGreen)]
        public void A_ball_left_at_rest_anywhere_in_the_dish_rolls_into_the_cup(float greenSpeed)
        {
            var missed = new List<string>();
            int tried = 0;
            using (var physx = new PhysXPutt())
            {
                Vector3 cup = LayOut(physx);
                foreach (float d in new[] { 0.08f, 0.15f, 0.22f, 0.29f })
                    for (int a = 0; a < 360; a += 45)
                    {
                        float rad = (a + 10f * d) * Mathf.Deg2Rad;   // not only along the facets' edges
                        Vector3 start = SittingAt(cup.x + d * Mathf.Cos(rad), cup.z + d * Mathf.Sin(rad));
                        PhysXPutt.Run run = physx.Play(start, Vector3.zero, 15f, CupAt(cup, greenSpeed));
                        tried++;
                        if (!run.Sunk) missed.Add(d + " m at " + a + "°: " + (run.Rested ? "rested" : run.Stuck ? "stuck" : "still rolling") + " at " + run.End.ToString("F3"));
                    }
            }
            Assert.AreEqual(32, tried);
            Assert.IsEmpty(missed, "every ball ends in the cup");
        }

        [TestCase(0.6f)]
        [TestCase(0.75f)]
        public void A_putt_too_soft_to_reach_the_cup_on_the_level_rolls_on_in_from_the_dish(float speed)
        {
            // Putted from the level green before the dish, half a metre short of the cup: on a level
            // green it would stop 20–30 cm short.
            using (var physx = new PhysXPutt())
            {
                Vector3 cup = LayOut(physx);
                PhysXPutt.Run run = physx.Play(SittingAt(0.05f, 0.5f), new Vector3(-0.02f, 0f, speed), 15f, CupAt(cup));
                Assert.IsTrue(run.Sunk, "in the cup; it " + (run.Rested ? "rested" : "stopped") + " at " + run.End.ToString("F3"));
            }
        }

        // ---- Fast balls play the cup's rules ---------------------------------------------------

        /// <summary>
        /// Across the cup too fast to drop, the far rim catches the ball as on any green (#68): it
        /// hops over or lips out and rolls on past the cup. Fast enough, it climbs out of the dish
        /// and rests on the straights beyond; slower, the dish brings it back, as a real one would.
        /// </summary>
        [TestCase(0f, 2.5f, false)]
        [TestCase(0f, 3.5f, true)]
        [TestCase(0.025f, 3f, true)]
        [TestCase(0.045f, 2.5f, false)]
        public void A_ball_rolling_across_the_cup_too_fast_to_drop_rolls_on_past_it(float offCentre, float speed, bool outOfTheDish)
        {
            using (var physx = new PhysXPutt())
            {
                Vector3 cup = LayOut(physx, openFront: true);
                PhysXPutt.Run run = physx.Play(SittingAt(cup.x + offCentre, -0.3f), new Vector3(0f, 0f, speed), 20f, CupAt(cup));

                int over = run.Path.FindIndex(p => p.z >= cup.z);
                Assert.That(over, Is.GreaterThan(0), "it reached the cup");
                Assert.That(Mathf.Abs(run.Path[over].x - cup.x), Is.LessThan(CupRadius), "across the cup");
                float speedOver = run.SpeedAt(cup.z);
                int past = run.Path.FindIndex(p => p.z > cup.z + CupRadius + R);
                TestContext.WriteLine("Over the cup at " + speedOver + " m/s; " + (run.Sunk ? "sunk" : "rests") + " at " + run.End.ToString("F3"));
                Assert.That(speedOver, Is.GreaterThan(GolfBall.FastestDrop(Mathf.Abs(offCentre), CupRadius, R, GolfBall.DefaultCupForgiveness)), "too fast to drop");
                Assert.That(past, Is.GreaterThan(over), "it rolled on past the cup, not sunk as it crossed");
                if (!outOfTheDish) return;
                Assert.IsFalse(run.Sunk, "not sunk");
                Assert.IsTrue(run.Rested, "it came to rest");
                Assert.That(run.End.z, Is.GreaterThan(2f + R), "out of the dish, on the straights beyond");
            }
        }

        // ---- Joins -----------------------------------------------------------------------------

        /// <summary>The highest the ball got off the green while its centre was within reach of a join, along an axis.</summary>
        private static float HopNear(PhysXPutt.Run run, float join, System.Func<Vector3, float> along, float reach = 0.3f)
        {
            float hop = 0f;
            for (int i = 0; i < run.Path.Count; i++)
                if (Mathf.Abs(along(run.Path[i]) - join) <= reach) hop = Mathf.Max(hop, run.Gaps[i]);
            return hop;
        }

        [TestCase(3f)]
        [TestCase(4f)]
        public void A_ball_entering_at_the_back_and_leaving_at_the_front_never_hops_at_either_join(float speed)
        {
            using (var physx = new PhysXPutt())
            {
                LayOut(physx, openFront: true);
                PhysXPutt.Run run = physx.Play(SittingAt(0.12f, -0.5f), new Vector3(0f, 0f, speed));

                TestContext.WriteLine("Hops: back " + HopNear(run, 0f, p => p.z) + " m, front " + HopNear(run, 2f, p => p.z) +
                    " m, over the dish " + run.HighestHopBetween(0.3f, 1.7f) + " m");
                Assert.That(run.FurthestZ, Is.GreaterThan(2.3f), "it left at the front");
                Assert.That(HopNear(run, 0f, p => p.z), Is.LessThan(NoHop), "at the back");
                Assert.That(HopNear(run, 2f, p => p.z), Is.LessThan(NoHop), "at the front");
            }
        }

        [TestCase(3f)]
        [TestCase(4f)]
        public void A_ball_entering_at_one_side_and_leaving_at_the_other_never_hops_at_either_join(float speed)
        {
            using (var physx = new PhysXPutt())
            {
                LayOut(physx, openSides: true);
                PhysXPutt.Run run = physx.Play(SittingAt(-1.5f, 0.88f), new Vector3(speed, 0f, 0f));

                TestContext.WriteLine("Hops: left " + HopNear(run, -1f, p => p.x) + " m, right " + HopNear(run, 1f, p => p.x) + " m");
                Assert.That(run.Path.Max(p => p.x), Is.GreaterThan(1.3f), "it left at the right");
                Assert.That(HopNear(run, -1f, p => p.x), Is.LessThan(NoHop), "at the left");
                Assert.That(HopNear(run, 1f, p => p.x), Is.LessThan(NoHop), "at the right");
            }
        }
    }
}
