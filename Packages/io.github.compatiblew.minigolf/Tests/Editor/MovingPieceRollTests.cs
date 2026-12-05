using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Pieces = Compatible.MiniGolf.Editor.MiniGolfPrefabs.Pieces;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The ball meeting the real moving pieces with real PhysX (the spec's seam B physics scene,
    /// ADR-0006): the windmill lets a putt through or turns it back depending on when it is
    /// struck, a replay that catches up meets it where the owner's ball did, and a moving part
    /// pushes a resting ball to a new rest spot.
    /// </summary>
    public class MovingPieceRollTests
    {
        private const float GreenTop = 0.05f;
        private static readonly float R = GolfBall.DefaultBallRadius;
        /// <summary>A server clock a month in.</summary>
        private const double Clock = 86400.0 * 30;

        // A windmill hole: an End with the tee, 1 m of straight, the windmill (its sails in front of
        // the house at z = 1.78, the doorway from 1.85 to 2.15), 2 m of straight and an End.
        private static readonly Vector3 Tee = new Vector3(0f, GreenTop + R, -0.45f);
        private static readonly Vector3 TowardsTheDoor = new Vector3(0f, 0f, 3f);
        private const float SailsZ = 1.78f, PastTheDoorZ = 2.2f;

        private static void WindmillHole(PhysXPutt p)
        {
            p.Piece(Pieces.End, Vector3.zero, 180f);
            p.Piece(Pieces.Straight1, Vector3.zero);
            p.Piece(Pieces.Windmill, new Vector3(0f, 0f, 1f));
            p.Piece(Pieces.Straight2, new Vector3(0f, 0f, 3f));
            p.Piece(Pieces.End, new Vector3(0f, 0f, 5f));
        }

        /// <summary>Strike times across one sail's turn (the windmill's 6 s period has four sails).</summary>
        private static IEnumerable<double> StrikeTimesAcrossASail()
        {
            for (int i = 0; i < 12; i++) yield return Clock + 1.5 * i / 12;
        }

        private static PhysXPutt.Run OnWindmillHole(Func<PhysXPutt, PhysXPutt.Run> play)
        {
            using (var physx = new PhysXPutt())
            {
                WindmillHole(physx);
                return play(physx);
            }
        }

        [Test]
        public void The_windmill_lets_a_putt_through_its_doorway_or_turns_it_back_depending_on_when_it_is_struck()
        {
            int through = 0, turnedBack = 0;
            foreach (double struckAt in StrikeTimesAcrossASail())
            {
                PhysXPutt.Run run = OnWindmillHole(p => p.PlayOnTheClock(Tee, TowardsTheDoor, struckAt));
                TestContext.WriteLine("+" + (struckAt - Clock).ToString("F3") + " s: furthest " + run.FurthestZ.ToString("F3") + ", " + run.PartHits + " sail hits, ended at " + run.End.ToString("F3") + (run.Stuck ? " stuck" : ""));
                if (Through(run)) through++;
                else if (run.PartHits > 0 && run.End.z < SailsZ) turnedBack++;
            }
            TestContext.WriteLine("Through " + through + ", turned back by a sail " + turnedBack + " of 12");
            Assert.That(through, Is.GreaterThan(0), "some putts find the doorway open");
            Assert.That(turnedBack, Is.GreaterThan(0), "and a sail turns others back");
        }

        [Test]
        public void A_remote_replay_through_the_windmill_ends_where_the_owners_putt_did()
        {
            // The replay arrives a quarter of a second after the strike and catches up at twice real
            // time, long before the ball reaches the sails.
            const float late = 0.25f;
            int differedWithoutCatchingUp = 0;
            var misses = new List<string>();
            foreach (double struckAt in StrikeTimesAcrossASail())
            {
                PhysXPutt.Run owner = OnWindmillHole(p => p.PlayOnTheClock(Tee, TowardsTheDoor, struckAt));
                PhysXPutt.Run replay = OnWindmillHole(p => p.PlayOnTheClock(Tee, TowardsTheDoor, struckAt, behind: late));
                // The same putt merely replayed late, at real time, meets the sails a quarter second on in their turn.
                PhysXPutt.Run lateReplay = OnWindmillHole(p => p.PlayOnTheClock(Tee, TowardsTheDoor, struckAt + late));
                string line = "+" + (struckAt - Clock).ToString("F3") + " s: owner's ball at " + owner.End.ToString("F3")
                              + ", replay at " + replay.End.ToString("F3") + ", late replay at " + lateReplay.End.ToString("F3");
                TestContext.WriteLine(line);

                // The replay meets the sails at the same point in their turn, so it goes the same way.
                // Physics isn't identical while it catches up (it takes longer steps), and a sail's
                // knock spreads that a little, so it ends near, not on, the owner's rest spot, which
                // it then snaps to (ADR-0001).
                if (Through(owner) != Through(replay) || Vector3.Distance(owner.End, replay.End) > 0.1f) misses.Add(line);
                if (Through(owner) != Through(lateReplay)) differedWithoutCatchingUp++;
            }
            Assert.IsEmpty(misses, "replays that caught up should go the same way as the owner's ball and end within 10 cm of it");
            Assert.That(differedWithoutCatchingUp, Is.GreaterThan(0), "without catching up, some replays go the other way");
        }

        private static bool Through(PhysXPutt.Run run)
        {
            return run.FurthestZ > PastTheDoorZ;
        }

        // The slider: its block (0.3 m across, 0.2 m long) slides across the lane at z = 1 and back,
        // 0.29 m each way, every 4 s.

        [Test]
        public void A_resting_ball_in_the_sliders_path_is_pushed_to_a_new_rest_spot()
        {
            var inThePath = new Vector3(0.22f, GreenTop + R, 1f);
            PhysXPutt.Run run;
            using (var physx = new PhysXPutt())
            {
                physx.Piece(Pieces.Slider, Vector3.zero);
                run = physx.RestOnTheClock(inThePath, Clock, maxSeconds: 10f);
            }
            Assert.IsTrue(run.Woken, "woken as the block came for it");
            Assert.IsTrue(run.Rested, "came to rest again, not pinned");
            Assert.IsTrue(GolfBall.WasMovedByPush(run.WokeAt, run.End), "somewhere new: " + run.End.ToString("F3"));
            Assert.That(run.End.x, Is.GreaterThan(inThePath.x), "pushed the way the block was going");
        }

        [Test]
        public void A_resting_ball_clear_of_the_sliders_path_is_never_woken()
        {
            var clear = new Vector3(0f, GreenTop + R, 0.5f);
            PhysXPutt.Run run;
            using (var physx = new PhysXPutt())
            {
                physx.Piece(Pieces.Slider, Vector3.zero);
                run = physx.RestOnTheClock(clear, Clock, maxSeconds: 8f);
            }
            Assert.IsFalse(run.Woken, "two whole cycles go by");
        }

        [Test]
        public void A_resting_ball_in_front_of_the_windmills_doorway_is_swept_aside_by_a_sail()
        {
            var inTheDoorway = new Vector3(0f, GreenTop + R, SailsZ);
            PhysXPutt.Run run;
            using (var physx = new PhysXPutt())
            {
                WindmillHole(physx);
                run = physx.RestOnTheClock(inTheDoorway, Clock, maxSeconds: 12f);
            }
            Assert.IsTrue(run.Woken, "a sail came round to it");
            Assert.IsTrue(run.Rested, "and it came to rest again");
            Assert.IsTrue(GolfBall.WasMovedByPush(run.WokeAt, run.End), "somewhere new: " + run.End.ToString("F3"));
        }
    }
}
