using NUnit.Framework;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Replay distance (ADR-0008): another player's putt is replayed only when their ball is
    /// within the replay distance of the local player; farther away it skips the roll and
    /// appears at its rest spot. A player's own ball is always played out.
    /// </summary>
    public class ReplayDistanceTests
    {
        private static readonly Vector3 Viewer = new Vector3(3f, 0f, -2f);

        [Test]
        public void Another_players_ball_within_the_replay_distance_is_replayed()
        {
            Assert.IsTrue(GolfBall.PlaysOut(false, Viewer + new Vector3(10f, 0f, 0f), Viewer, 25f));
        }

        [Test]
        public void Another_players_ball_beyond_the_replay_distance_snaps_to_its_rest_spot()
        {
            Assert.IsFalse(GolfBall.PlaysOut(false, Viewer + new Vector3(0f, 0f, 30f), Viewer, 25f));
        }

        [Test]
        public void A_ball_right_at_the_replay_distance_is_still_replayed()
        {
            Assert.IsTrue(GolfBall.PlaysOut(false, Viewer + new Vector3(15f, 0f, 20f), Viewer, 25f));
        }

        [Test]
        public void Height_counts_toward_the_distance()
        {
            // 20 m across and 20 m down from a balcony is 28.3 m away.
            Assert.IsFalse(GolfBall.PlaysOut(false, new Vector3(20f, 0f, 0f), new Vector3(0f, 20f, 0f), 25f));
        }

        [Test]
        public void A_players_own_ball_is_always_played_out()
        {
            Assert.IsTrue(GolfBall.PlaysOut(true, Viewer + new Vector3(500f, 0f, 0f), Viewer, 25f), "far away");
            Assert.IsTrue(GolfBall.PlaysOut(true, Viewer + new Vector3(1f, 0f, 0f), Viewer, 0f), "a world that replays nothing");
        }

        [Test]
        public void A_replay_distance_of_zero_snaps_every_other_players_ball()
        {
            Assert.IsFalse(GolfBall.PlaysOut(false, Viewer + new Vector3(0.5f, 0f, 0f), Viewer, 0f));
            Assert.IsFalse(GolfBall.PlaysOut(false, Viewer + new Vector3(0.5f, 0f, 0f), Viewer, -3f), "a negative distance reads as zero");
        }

        [Test]
        public void The_world_replay_distance_is_25_m_by_default()
        {
            GameObject go = new GameObject("Manager");
            try
            {
                Assert.AreEqual(25f, go.AddComponent<GolfManager>().replayDistance);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
