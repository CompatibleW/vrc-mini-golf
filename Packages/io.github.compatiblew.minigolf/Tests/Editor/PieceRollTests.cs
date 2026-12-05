using System;
using System.Collections.Generic;
using System.Linq;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEngine;
using Pieces = Compatible.MiniGolf.Editor.MiniGolfPrefabs.Pieces;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Putts on the real starter pieces with real PhysX (the spec's seam B physics scene): joins
    /// never make the ball hop, and the ramp plays the way the ball-physics checks expect.
    /// </summary>
    public class PieceRollTests
    {
        private const float GreenTop = 0.05f;      // above a piece's base
        private const float Rise = 0.5f;           // the ramp's
        private static readonly float R = GolfBall.DefaultBallRadius;
        /// <summary>
        /// A hop: the ball more than 3 mm (a seventh of its radius) off the green. Where two
        /// colliders meet flush, PhysX throws it 8–36 mm.
        /// </summary>
        private const float NoHop = 0.003f;

        /// <summary>Lay pieces out, play one putt on them, clear them away.</summary>
        private static PhysXPutt.Run Putt(Action<PhysXPutt> layOut, Vector3 start, Vector3 velocity, float maxSeconds = 20f)
        {
            using (var physx = new PhysXPutt())
            {
                layOut(physx);
                return physx.Play(start, velocity, maxSeconds);
            }
        }

        // ---- Joins -----------------------------------------------------------------------------

        [TestCase(1.0f)]
        [TestCase(1.75f)]
        [TestCase(2.5f)]
        public void Two_1_m_straights_roll_the_same_as_one_2_m_straight(float speed)
        {
            var start = new Vector3(0f, GreenTop + R, 0.1f);
            var putt = new Vector3(0f, 0f, speed);

            // 4 m of lane both ways: joins at 1, 2 and 3 m, or only at 2 m.
            PhysXPutt.Run ones = Putt(p => { for (int i = 0; i < 4; i++) p.Piece(Pieces.Straight1, new Vector3(0f, 0f, i)); }, start, putt);
            PhysXPutt.Run twos = Putt(p => { for (int i = 0; i < 2; i++) p.Piece(Pieces.Straight2, new Vector3(0f, 0f, 2f * i)); }, start, putt);

            Assert.IsTrue(ones.Rested && twos.Rested, "both came to rest on the lane");
            Assert.That(Vector3.Distance(ones.End, twos.End), Is.LessThan(0.01f * twos.Travelled),
                "the same rest spot, to within 1% of the putt (" + ones.End.z + " m vs " + twos.End.z + " m)");
            Assert.That(ones.HighestHopBetween(0f, 4f), Is.LessThan(NoHop), "no hop on the 1 m straights");
            Assert.That(twos.HighestHopBetween(0f, 4f), Is.LessThan(NoHop), "no hop on the 2 m straights");
        }

        // ---- Rails across joins (#69) ----------------------------------------------------------

        private const float RailX = 0.5f;          // a lane's right-hand rail, its face
        private const float RailLane = 12f;
        /// <summary>On the rail: the ball's centre never more than 3 mm (a seventh of its radius) off the line it rolls along against it.</summary>
        private const float OnTheRail = 0.003f;

        /// <summary>
        /// A putt on 12 m of 1 m or 2 m straights, with the ball on the game's layer and bouncing off
        /// the walls as the game does: along the lane's right-hand rail, from against it and pressed
        /// into it too gently to bounce, or down the middle.
        /// </summary>
        private static PhysXPutt.Run DownTheLane(string straight, float length, float speed, bool alongTheRail)
        {
            int ballLayer = MiniGolfSetup.EnsureBallLayer(true);
            Assume.That(ballLayer, Is.GreaterThanOrEqualTo(0));
            using (var physx = new PhysXPutt(ballLayer, bounceOffStillWalls: true))
            {
                for (float z = 0f; z < RailLane; z += length) physx.Piece(straight, new Vector3(0f, 0f, z));
                return alongTheRail
                    ? physx.Play(new Vector3(RailX - R, GreenTop + R, 0.5f), new Vector3(0.01f, 0f, speed))
                    : physx.Play(new Vector3(0f, GreenTop + R, 0.5f), new Vector3(0f, 0f, speed));
            }
        }

        private static float FurthestOffTheRail(PhysXPutt.Run run)
        {
            return run.Path.Max(p => RailX - R - p.x);
        }

        [TestCase(Pieces.Straight1, 1f, 1.5f)]
        [TestCase(Pieces.Straight1, 1f, 2.5f)]
        [TestCase(Pieces.Straight1, 1f, 4f)]
        [TestCase(Pieces.Straight2, 2f, 1.5f)]
        [TestCase(Pieces.Straight2, 2f, 2.5f)]
        [TestCase(Pieces.Straight2, 2f, 4f)]
        public void A_ball_rolling_along_a_rail_rolls_on_along_it_across_joins(string straight, float length, float speed)
        {
            PhysXPutt.Run rail = DownTheLane(straight, length, speed, alongTheRail: true);
            PhysXPutt.Run middle = DownTheLane(straight, length, speed, alongTheRail: false);

            TestContext.WriteLine("Along the rail: furthest off it " + FurthestOffTheRail(rail) + " m, rests at " + rail.End.z + " m; down the middle, at " + middle.End.z + " m");
            Assert.IsTrue(rail.Rested, "it came to rest on the lane");
            Assert.That(FurthestOffTheRail(rail), Is.LessThan(OnTheRail), "on the rail all the way");
            Assert.That(Mathf.Abs(rail.End.z - middle.End.z), Is.LessThan(0.01f * middle.Travelled),
                "as far as down the middle, to within 1% of the putt: the joins never slow it");
        }

        [TestCase(2.5f)]
        [TestCase(4f)]
        public void A_ball_rolling_along_a_rail_rolls_on_along_it_over_a_hump_and_across_mixed_straights(float speed)
        {
            Action<PhysXPutt> lane = p =>
            {
                p.Piece(Pieces.Straight1, Vector3.zero);
                p.Piece(Pieces.Hump, new Vector3(0f, 0f, 1f));
                p.Piece(Pieces.Straight1, new Vector3(0f, 0f, 3f));
                p.Piece(Pieces.Straight2, new Vector3(0f, 0f, 4f));
                for (int i = 6; i < RailLane; i++) p.Piece(Pieces.Straight1, new Vector3(0f, 0f, i));
            };
            var start = new Vector3(RailX - R, GreenTop + R, 0.5f);
            PhysXPutt.Run rail = AlongALine(lane, start, Vector3.forward, Vector3.right, speed);
            PhysXPutt.Run middle = AlongALine(lane, new Vector3(0f, start.y, start.z), Vector3.forward, Vector3.zero, speed);

            TestContext.WriteLine("Along the rail: furthest off it " + FurthestOffTheRail(rail) + " m, rests at " + rail.End.z + " m; down the middle, at " + middle.End.z + " m");
            Assert.IsTrue(rail.Rested, "it came to rest on the lane");
            Assert.That(FurthestOffTheRail(rail), Is.LessThan(OnTheRail), "on the rail all the way");
            Assert.That(Mathf.Abs(rail.End.z - middle.End.z), Is.LessThan(0.01f * middle.Travelled), "as far as down the middle, to within 1% of the putt");
        }

        /// <summary>Lay pieces out, putt along a line (from start, heading along it, pressed gently into the rail beside it), clear them away.</summary>
        private static PhysXPutt.Run AlongALine(Action<PhysXPutt> layOut, Vector3 start, Vector3 heading, Vector3 intoTheRail, float speed)
        {
            int ballLayer = MiniGolfSetup.EnsureBallLayer(true);
            Assume.That(ballLayer, Is.GreaterThanOrEqualTo(0));
            using (var physx = new PhysXPutt(ballLayer, bounceOffStillWalls: true))
            {
                layOut(physx);
                return physx.Play(start, heading * speed + intoTheRail * 0.01f);
            }
        }

        /// <summary>How far the ball strayed from the line through start along heading, until it got as far along it as until.</summary>
        private static float FurthestOffTheLine(PhysXPutt.Run run, Vector3 start, Vector3 heading, float until)
        {
            float furthest = 0f;
            foreach (Vector3 p in run.Path)
            {
                Vector3 d = p - start;
                if (Vector3.Dot(d, heading) > until) break;
                d.y = 0f;
                furthest = Mathf.Max(furthest, (d - Vector3.Dot(d, heading) * heading).magnitude);
            }
            return furthest;
        }

        // A straight into a right turn, and the straight out of it heading +x. The inside of the
        // corner is open: no wall carries on the rails that meet there.
        private static void IntoACorner(PhysXPutt p)
        {
            p.Piece(Pieces.Straight1, new Vector3(0f, 0f, -1f));
            p.Piece(Pieces.Corner, Vector3.zero);
            p.Piece(Pieces.Straight1, new Vector3(0.5f, 0f, 0.5f), 90f);
        }

        [Test]
        public void A_ball_rolling_along_the_rail_on_the_inside_of_a_corner_carries_straight_on_across_it()
        {
            // Along the right rail of the straight in, on across the corner to its far wall.
            var start = new Vector3(RailX - R, GreenTop + R, -0.5f);
            PhysXPutt.Run run = AlongALine(IntoACorner, start, Vector3.forward, Vector3.right, 2.5f);

            Assert.That(run.FurthestZ, Is.GreaterThan(1f - R - 0.005f), "it reached the corner's far wall");
            Assert.That(FurthestOffTheLine(run, start, Vector3.forward, 1f - R - 0.01f - start.z), Is.LessThan(OnTheRail), "straight on until then");
        }

        [Test]
        public void A_ball_rolling_back_along_the_rail_out_of_a_corner_carries_straight_on_across_it()
        {
            // Back along the right rail of the straight out (its face at z = 0), on across the corner to its far wall.
            var start = new Vector3(1.2f, GreenTop + R, R);
            PhysXPutt.Run run = AlongALine(IntoACorner, start, Vector3.left, Vector3.back, 2.5f);

            Assert.That(run.Path.Min(p => p.x), Is.LessThan(-0.5f + R + 0.005f), "it reached the corner's far wall");
            Assert.That(FurthestOffTheLine(run, start, Vector3.left, start.x - (-0.5f + R + 0.01f)), Is.LessThan(OnTheRail), "straight on until then");
        }

        [Test]
        public void A_ball_rolling_along_a_rail_carries_straight_on_across_an_open_square_and_along_the_rail_beyond()
        {
            var start = new Vector3(RailX - R, GreenTop + R, -0.5f);
            PhysXPutt.Run run = AlongALine(p =>
            {
                p.Piece(Pieces.Straight1, new Vector3(0f, 0f, -1f));
                p.Piece(Pieces.OpenSquare, Vector3.zero);
                for (int i = 0; i < 4; i++) p.Piece(Pieces.Straight1, new Vector3(0f, 0f, 2f + i));
            }, start, Vector3.forward, Vector3.right, 2.5f);

            Assert.IsTrue(run.Rested, "it came to rest");
            Assert.That(run.End.z, Is.GreaterThan(2.5f), "beyond the square");
            Assert.That(FurthestOffTheLine(run, start, Vector3.forward, 10f), Is.LessThan(OnTheRail), "straight on all the way");
        }

        [Test]
        public void A_ball_rolling_along_an_open_squares_side_rolls_on_past_its_closed_gate_to_its_far_wall()
        {
            var start = new Vector3(1f - R, GreenTop + R, 0.1f);
            PhysXPutt.Run run = AlongALine(p => p.Piece(Pieces.OpenSquare, Vector3.zero), start, Vector3.forward, Vector3.right, 2.5f);

            Assert.That(run.FurthestZ, Is.GreaterThan(2f - R - 0.005f), "it reached the square's far wall");
            Assert.That(FurthestOffTheLine(run, start, Vector3.forward, 2f - R - 0.01f - start.z), Is.LessThan(OnTheRail), "on the rail until then");
        }

        // ---- Walls and bumpers players walk through (#66) --------------------------------------

        private const float PostZ = 2.5f, PostX = 0.25f, PostRadius = 0.06f;

        /// <summary>
        /// A 4 m lane between two Ends with a bumper post on it, putted on with the ball on the
        /// game's own layer, so the project's collision matrix decides what it hits. The pieces are
        /// as shipped, or with everything but their greens back on Default, as before #66.
        /// </summary>
        private static PhysXPutt.Run PuttOnTheBallLayer(bool wallsOnDefault, Vector3 start, Vector3 velocity)
        {
            int ballLayer = MiniGolfSetup.EnsureBallLayer(true);
            Assume.That(ballLayer, Is.GreaterThanOrEqualTo(0));
            using (var physx = new PhysXPutt(ballLayer, bounceOffStillWalls: true))
            {
                var placed = new List<GameObject>
                {
                    physx.Piece(Pieces.End, Vector3.zero, 180f),
                    physx.Piece(Pieces.Straight2, Vector3.zero),
                    physx.Piece(Pieces.Straight2, new Vector3(0f, 0f, 2f)),
                    physx.Piece(Pieces.End, new Vector3(0f, 0f, 4f)),
                    physx.Piece(Pieces.BumperPost, new Vector3(PostX, GreenTop, PostZ)),
                };
                PhysicMaterial green = MiniGolfPrefabs.LoadSurface("Green");
                if (wallsOnDefault)
                    foreach (GameObject piece in placed)
                        foreach (Collider c in piece.GetComponentsInChildren<Collider>(true))
                            if (c.sharedMaterial != green) c.gameObject.layer = 0;
                return physx.Play(start, velocity);
            }
        }

        [Test]
        public void The_ball_still_bounces_off_a_wall_players_walk_through_exactly_as_before()
        {
            var start = new Vector3(-0.2f, GreenTop + R, 0.3f);
            var putt = new Vector3(2.5f, 0f, 1.5f);   // firmly across into the right-hand wall

            PhysXPutt.Run run = PuttOnTheBallLayer(false, start, putt);
            PhysXPutt.Run before = PuttOnTheBallLayer(true, start, putt);

            float furthestRight = run.Path.Max(p => p.x);
            int atTheWall = run.Path.FindIndex(p => p.x == furthestRight);
            Assert.That(furthestRight, Is.GreaterThan(0.5f - R - 0.005f), "it reached the wall");
            Assert.That(furthestRight, Is.LessThan(0.5f - R + 0.005f), "and didn't go through it");
            Assert.That(run.WallHits, Is.GreaterThan(0), "it hit the wall");
            Assert.That(run.Path.Skip(atTheWall).Min(p => p.x), Is.LessThan(furthestRight - 0.1f), "and bounced back off it");
            Assert.IsTrue(run.Rested, "it came to rest");
            Assert.That(Mathf.Abs(run.End.x), Is.LessThan(0.5f - R + 0.002f), "on the lane");
            Assert.That(Vector3.Distance(run.End, before.End), Is.LessThan(0.001f), "where it rested when walls were on Default");
        }

        [Test]
        public void The_ball_still_bounces_off_a_bumper_post_players_walk_through_exactly_as_before()
        {
            var start = new Vector3(PostX, GreenTop + R, 1f);
            var putt = new Vector3(0f, 0f, 2.5f);   // straight at the post, firm enough to reach it

            PhysXPutt.Run run = PuttOnTheBallLayer(false, start, putt);
            PhysXPutt.Run before = PuttOnTheBallLayer(true, start, putt);

            Assert.That(run.FurthestZ, Is.GreaterThan(PostZ - PostRadius - R - 0.005f), "it reached the post");
            Assert.That(run.FurthestZ, Is.LessThan(PostZ - PostRadius - R + 0.005f), "and didn't go through it");
            Assert.That(run.WallHits, Is.GreaterThan(0), "it hit the post");
            Assert.That(run.End.z, Is.LessThan(run.FurthestZ - 0.05f), "and bounced back off it");
            Assert.That(Vector3.Distance(run.End, before.End), Is.LessThan(0.001f), "where it rested when bumpers were on Default");
        }

        // ---- The ramp --------------------------------------------------------------------------

        // A hole up the ramp: an End with the tee, 1 m of straight, the ramp from z = 1 to 3 (its
        // foot and top), 2 m of straight on the upper level, and an End.
        private const float Foot = 1f, Top = 3f;
        private static readonly Vector3 Tee = new Vector3(0f, GreenTop + R, -0.45f);   // where Add Hole's tee sits in an End
        private static readonly Vector3 AboveTheTop = new Vector3(0f, Rise + GreenTop + R, Top + 0.5f);

        private static void RampHole(PhysXPutt p)
        {
            p.Piece(Pieces.End, Vector3.zero, 180f);
            p.Piece(Pieces.Straight1, Vector3.zero);
            p.Piece(Pieces.Ramp, new Vector3(0f, 0f, Foot));
            p.Piece(Pieces.Straight2, new Vector3(0f, Rise, Top));
            p.Piece(Pieces.End, new Vector3(0f, Rise, Top + 2f));
        }

        private static bool Climbs(float speed)
        {
            return Putt(RampHole, Tee, new Vector3(0f, 0f, speed)).End.y > Rise;
        }

        [Test]
        public void The_slowest_putt_from_the_tee_that_climbs_the_ramp_is_a_firm_one_of_about_4_m_per_s()
        {
            float stays = 1f, climbs = 8f;
            Assume.That(Climbs(climbs) && !Climbs(stays));
            while (climbs - stays > 0.02f)
            {
                float mid = (stays + climbs) / 2f;
                if (Climbs(mid)) climbs = mid; else stays = mid;
            }

            // The spec's "about 3–4 m/s" (#13) was set on the demo's 0.25 m ramp. This one rises
            // 0.5 m (heights change in 0.5 m steps), and lifting a rolling ball that high alone takes
            // (10/7)·g·h = 7 m²/s² of its speed squared: as it rolls at 5/7 of its launch speed, no
            // putt under 3.7 m/s could climb it even with no rolling resistance. With it, about
            // 4.35 m/s does, so the top of "about 3–4" is taken as 4.5.
            TestContext.WriteLine("Slowest putt that climbs the ramp: " + climbs + " m/s");
            Assert.That(climbs, Is.InRange(3.5f, 4.5f));
        }

        [TestCase(4.6f)]
        [TestCase(5.5f)]
        [TestCase(6.5f)]
        public void A_putt_up_the_ramp_never_hops_at_its_foot_or_top(float speed)
        {
            PhysXPutt.Run run = Putt(RampHole, Tee, new Vector3(0f, 0f, speed));

            Assert.That(run.End.y, Is.GreaterThan(Rise), "it climbed");
            Assert.That(run.HighestHopBetween(Foot - 0.3f, Foot + 0.3f), Is.LessThan(NoHop), "at the foot");
            Assert.That(run.HighestHopBetween(Top - 0.5f, Top + 0.3f), Is.LessThan(NoHop), "at the top");
        }

        [TestCase(1.5f)]
        [TestCase(2.5f)]
        [TestCase(3.5f)]
        public void A_putt_down_the_ramp_never_hops_at_its_top_or_foot(float speed)
        {
            PhysXPutt.Run run = Putt(RampHole, AboveTheTop, new Vector3(0f, 0f, -speed));

            Assert.That(run.End.y, Is.LessThan(Rise), "it went down");
            Assert.That(run.HighestHopBetween(Top - 0.5f, Top + 0.3f), Is.LessThan(NoHop), "at the top");
            Assert.That(run.HighestHopBetween(Foot - 0.3f, Foot + 0.3f), Is.LessThan(NoHop), "at the foot");
        }
    }
}
