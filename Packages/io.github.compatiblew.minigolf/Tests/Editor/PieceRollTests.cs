using System;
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
