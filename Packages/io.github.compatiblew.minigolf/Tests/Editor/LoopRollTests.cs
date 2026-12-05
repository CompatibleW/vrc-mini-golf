using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Pieces = Compatible.MiniGolf.Editor.MiniGolfPrefabs.Pieces;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Putts through the real loop piece with real PhysX (the spec's seam B physics scene, #34): a
    /// fast enough putt rides right round it and leaves by the neighbouring lane, a slower one falls
    /// back, and nothing that goes in ends up stuck inside it.
    /// </summary>
    public class LoopRollTests
    {
        private const float GreenTop = 0.05f;
        private static readonly float R = GolfBall.DefaultBallRadius;
        /// <summary>The middle of the loop's mouth, across its entry lane (x from -0.5 to 0.5).</summary>
        private const float Mouth = 0.29f;
        private const float StartZ = -2.9f;

        // A hole through the loop: an End and 2 m of straight before it, the loop, then 1 m of
        // straight and an End on the neighbouring lane, the one it leaves by.
        private static void LoopHole(PhysXPutt p)
        {
            p.Piece(Pieces.End, new Vector3(0f, 0f, -2f), 180f);
            p.Piece(Pieces.Straight2, new Vector3(0f, 0f, -2f));
            p.Piece(Pieces.Loop, Vector3.zero);
            p.Piece(Pieces.Straight1, new Vector3(1f, 0f, 2f));
            p.Piece(Pieces.End, new Vector3(1f, 0f, 3f));
        }

        private static readonly Dictionary<(float, float), float> LaunchSpeeds = new Dictionary<(float, float), float>();

        /// <summary>
        /// Putt from the back of the hole, x across the lane, so that the ball enters the loop piece
        /// rolling at entrySpeed (found by putting on the same lane with no loop beyond it).
        /// </summary>
        private static PhysXPutt.Run Enter(float entrySpeed, float x = Mouth, float behind = 0f)
        {
            var start = new Vector3(x, GreenTop + R, StartZ);
            if (!LaunchSpeeds.TryGetValue((entrySpeed, x), out float launch))
            {
                float lo = entrySpeed, hi = entrySpeed * 2f;
                for (int i = 0; i < 20; i++)
                {
                    float mid = (lo + hi) / 2f;
                    float speed;
                    using (var p = new PhysXPutt())
                    {
                        p.Piece(Pieces.End, new Vector3(0f, 0f, -2f), 180f);
                        p.Piece(Pieces.Straight2, new Vector3(0f, 0f, -2f));
                        p.Piece(Pieces.Straight1, Vector3.zero);
                        speed = p.Play(start, new Vector3(0f, 0f, mid), 3f).SpeedAt(0f);
                    }
                    if (speed < entrySpeed) lo = mid; else hi = mid;
                }
                launch = (lo + hi) / 2f;
                LaunchSpeeds[(entrySpeed, x)] = launch;
            }
            using (var physx = new PhysXPutt())
            {
                LoopHole(physx);
                PhysXPutt.Run run = behind > 0f
                    ? physx.PlayOnTheClock(start, new Vector3(0f, 0f, launch), 0.0, behind)
                    : physx.Play(start, new Vector3(0f, 0f, launch));
                TestContext.WriteLine("Entered at " + run.SpeedAt(0f).ToString("F2") + " m/s, x " + x + ": up to " + run.Highest.ToString("F3")
                    + " m, ended at " + run.End.ToString("F3") + (run.Rested ? "" : " (not at rest)"));
                return run;
            }
        }

        private static bool RodeTheLoop(PhysXPutt.Run run)
        {
            return run.Rested && run.End.z > 2f && run.End.x > 0.5f && run.End.x < 1.5f;
        }

        [TestCase(3.6f)]
        [TestCase(4.5f)]
        [TestCase(5.6f)]
        public void Entering_fast_enough_it_rides_right_round_the_loop_and_out_along_the_neighbouring_lane(float entrySpeed)
        {
            PhysXPutt.Run run = Enter(entrySpeed);

            Assert.IsTrue(RodeTheLoop(run), "came to rest beyond the loop, on the neighbouring lane");
            Assert.That(run.Highest, Is.EqualTo(GreenTop + 0.6f - R).Within(0.01f), "right round the 0.3 m loop: up to its ceiling, 0.6 m above the green");
        }

        // (Just short of the speed it needs, from about 2.7 m/s, it drops off near the top onto the
        // way down instead, as off a real loop, and trickles out onto the neighbouring lane.)
        [TestCase(2.2f)]
        [TestCase(2.5f)]
        public void Entering_too_slowly_it_falls_back_out_the_way_it_came(float entrySpeed)
        {
            PhysXPutt.Run run = Enter(entrySpeed);

            Assert.That(run.Highest, Is.GreaterThan(GreenTop + 0.2f), "it went up into the loop");
            Assert.IsTrue(run.Rested, "came to rest");
            Assert.That(run.End.z, Is.LessThan(0f), "back out of the loop piece, on the lane it came by");
        }

        [Test]
        public void The_slowest_entry_that_rides_the_loop_is_about_3_5_m_per_s()
        {
            float fallsBack = 2.5f, rides = 5f;
            Assume.That(RodeTheLoop(Enter(rides)) && !RodeTheLoop(Enter(fallsBack)));
            while (rides - fallsBack > 0.05f)
            {
                float mid = (fallsBack + rides) / 2f;
                if (RodeTheLoop(Enter(mid))) rides = mid; else fallsBack = mid;
            }

            TestContext.WriteLine("Slowest entry that rides the loop: " + rides + " m/s");
            Assert.That(rides, Is.InRange(3.2f, 3.8f));
        }

        [TestCase(-0.1f)]
        [TestCase(0.1f)]
        public void Anywhere_across_its_mouth_a_fast_enough_putt_rides_the_loop(float offMiddle)
        {
            Assert.IsTrue(RodeTheLoop(Enter(4.5f, Mouth + offMiddle)));
        }

        [Test]
        public void A_remote_replay_that_catches_up_rides_the_loop_and_ends_where_the_owners_putt_did()
        {
            PhysXPutt.Run owner = Enter(4f);
            PhysXPutt.Run replay = Enter(4f, behind: 0.25f);

            Assert.IsTrue(RodeTheLoop(owner) && RodeTheLoop(replay), "both ride the loop");
            Assert.That(Vector3.Distance(owner.End, replay.End), Is.LessThan(0.1f), "and come to rest together, for the owner's rest spot to snap to");
        }

        public static IEnumerable<TestCaseData> AcrossTheLane()
        {
            // Up to the fastest a ball reaches the loop: putted at the 8 m/s cap, it rolls at 5.7 m/s.
            foreach (float speed in new[] { 1.5f, 3f, 4.5f, 5.6f })
                foreach (float x in new[] { -0.45f, -0.2f, 0.1f, Mouth, 0.42f, 0.47f })
                    yield return new TestCaseData(speed, x);
        }

        /// <summary>
        /// However hard and wherever across the lane it is putted, the ball comes to rest on a green
        /// a player can putt from: back on the lane it came by, or on along the neighbouring one.
        /// Never inside the loop, behind it, or through a gap in it.
        /// </summary>
        [TestCaseSource(nameof(AcrossTheLane))]
        public void Wherever_a_putt_enters_the_loop_piece_it_comes_to_rest_on_a_lane(float entrySpeed, float x)
        {
            PhysXPutt.Run run = Enter(entrySpeed, x);

            Assert.IsTrue(run.Rested, "came to rest");
            // Out of play (behind the loop, beyond its mouth wall) there is no green to rest on.
            Assert.That(run.End.y, Is.EqualTo(GreenTop + R).Within(0.005f), "on a lane's green, not up in the loop or fallen out of it, at " + run.End.ToString("F3"));
            Assert.That(run.End.x, Is.InRange(-0.5f, 1.5f), "on the loop's lanes or the ones it joins");
        }
    }
}
