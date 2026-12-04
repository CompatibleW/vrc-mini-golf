using NUnit.Framework;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The putter rack (ADR-0005): a putter rests on its course's rack while the player is not in
    /// a round, waits standing beside the ball when dropped during one, and goes back to the rack
    /// when the round ends or is abandoned.
    /// </summary>
    public class PutterRackTests
    {
        private const int Max = 10;

        private static int[] Step(int[] round, int roundEvent)
        {
            return GolfPlayerKit.StepRound(round, roundEvent, Max, true);
        }

        private static int[] Started(int holeCount)
        {
            return Step(GolfPlayerKit.NewRound(holeCount), GolfPlayerKit.EventStartRound);
        }

        /// <summary>A one-hole round, sunk and over.</summary>
        private static int[] Finished()
        {
            return Step(Step(Step(Started(1), GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink), GolfPlayerKit.EventNextHole);
        }

        private static int[] Abandoned()
        {
            return Step(Started(3), GolfPlayerKit.EventAbandon);
        }

        [Test]
        public void A_putter_not_held_rests_on_the_rack_while_no_round_is_under_way()
        {
            Assert.AreEqual(GolfPutter.PlaceRack, GolfPutter.PutterPlace(new int[0], false), "no round yet");
            Assert.AreEqual(GolfPutter.PlaceRack, GolfPutter.PutterPlace(GolfPlayerKit.NewRound(3), false), "a round not started");
        }

        [Test]
        public void A_putter_dropped_during_a_round_waits_beside_the_ball()
        {
            int[] round = Started(2);
            Assert.AreEqual(GolfPutter.PlaceBesideBall, GolfPutter.PutterPlace(round, false), "a hole being played");
            int[] sunk = Step(Step(round, GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            Assert.AreEqual(GolfPutter.PlaceBesideBall, GolfPutter.PutterPlace(sunk, false), "a hole just finished, before the next tee");
        }

        [Test]
        public void The_putter_returns_to_the_rack_when_the_round_ends_or_is_abandoned()
        {
            int[] finished = Finished();
            Assert.AreEqual(GolfPlayerKit.PhaseRoundFinished, GolfPlayerKit.RoundPhase(finished));
            Assert.AreEqual(GolfPutter.PlaceRack, GolfPutter.PutterPlace(finished, false), "round finished");

            int[] abandoned = Abandoned();
            Assert.AreEqual(GolfPutter.PlaceRack, GolfPutter.PutterPlace(abandoned, false), "round abandoned");
        }

        [Test]
        public void Taking_the_putter_from_a_rack_starts_a_round_there_or_resumes_its_saved_round()
        {
            Assert.AreEqual(GolfPutter.TakeStarts, GolfPutter.TakeFromRack(new int[0], false, false), "nothing saved: a new round");
            Assert.AreEqual(GolfPutter.TakeResumes, GolfPutter.TakeFromRack(new int[0], false, true), "the course's saved round");

            int[] finishedHere = Finished();
            Assert.AreEqual(GolfPutter.TakeStarts, GolfPutter.TakeFromRack(finishedHere, true, false), "after a finished round on this course: a new one");
            int[] abandonedHere = Abandoned();
            Assert.AreEqual(GolfPutter.TakeResumes, GolfPutter.TakeFromRack(abandonedHere, true, true), "a round abandoned here is resumed");
        }

        [Test]
        public void Taking_the_putter_from_another_courses_rack_moves_the_round_there()
        {
            int[] underWayElsewhere = Started(3);
            Assert.AreEqual(GolfPutter.TakeStarts, GolfPutter.TakeFromRack(underWayElsewhere, false, false));
            Assert.AreEqual(GolfPutter.TakeResumes, GolfPutter.TakeFromRack(underWayElsewhere, false, true));
        }

        [Test]
        public void Taking_the_putter_never_restarts_a_round_under_way_on_that_course()
        {
            Assert.AreEqual(GolfPutter.TakeKeepsRound, GolfPutter.TakeFromRack(Started(3), true, false));
            Assert.AreEqual(GolfPutter.TakeKeepsRound, GolfPutter.TakeFromRack(Started(3), true, true));
        }

        // ---- Waiting beside the ball ------------------------------------------------------------

        private const float BallRadius = GolfBall.DefaultBallRadius;
        private static readonly Vector3 Ball = new Vector3(0f, BallRadius, 0f);

        private static void AreClose(Vector3 expected, Vector3 actual, string what)
        {
            Assert.Less(Vector3.Distance(expected, actual), 0.0001f, what + ": expected " + expected.ToString("F4") + ", got " + actual.ToString("F4"));
        }

        [Test]
        public void A_waiting_putter_stands_a_quarter_metre_beside_the_ball_on_the_players_side_of_the_line_to_the_cup()
        {
            Vector3 cupAhead = new Vector3(0f, 0f, 3f);
            AreClose(new Vector3(-0.25f, 0f, 0f), GolfPutter.WaitingSpot(Ball, BallRadius, cupAhead, new Vector3(-1f, 0f, -1f)), "player on the left");
            AreClose(new Vector3(0.25f, 0f, 0f), GolfPutter.WaitingSpot(Ball, BallRadius, cupAhead, new Vector3(2f, 0f, 1f)), "player on the right");

            Vector3 cupToTheEast = new Vector3(3f, 0f, 0f);
            AreClose(new Vector3(0f, 0f, 0.25f), GolfPutter.WaitingSpot(Ball, BallRadius, cupToTheEast, new Vector3(0.5f, 0f, 2f)), "line along x, player to the north");
        }

        [Test]
        public void A_waiting_putter_faces_the_cup()
        {
            AreClose(Vector3.forward, GolfPutter.WaitingFacing(Ball, new Vector3(0f, -0.5f, 3f), new Vector3(-1f, 0f, -1f)), "cup ahead and lower");
            AreClose(Vector3.right, GolfPutter.WaitingFacing(Ball, new Vector3(4f, 0f, 0f), new Vector3(0f, 0f, 2f)), "cup to the east");
        }

        [Test]
        public void A_waiting_putter_stands_on_the_green_under_the_ball()
        {
            Vector3 raisedBall = new Vector3(2f, 1f + BallRadius, 2f);
            AreClose(new Vector3(2.25f, 1f, 2f), GolfPutter.WaitingSpot(raisedBall, BallRadius, new Vector3(2f, 1f, 5f), new Vector3(3f, 1f, 2f)), "on a raised green");
        }

        [Test]
        public void With_the_player_on_the_line_or_no_cup_to_face_the_putter_still_stands_beside_the_ball()
        {
            AreClose(new Vector3(0.25f, 0f, 0f), GolfPutter.WaitingSpot(Ball, BallRadius, new Vector3(0f, 0f, 3f), new Vector3(0f, 0f, -2f)), "player right behind the ball: the right-hand side");

            // The ball over the cup (or a hole without one): it faces away from the player instead.
            Vector3 owner = new Vector3(0f, 0f, -2f);
            AreClose(Vector3.forward, GolfPutter.WaitingFacing(Ball, Ball, owner), "facing away from the player");
            AreClose(new Vector3(0.25f, 0f, 0f), GolfPutter.WaitingSpot(Ball, BallRadius, Ball, owner), "beside the ball");
            AreClose(Vector3.forward, GolfPutter.WaitingFacing(Ball, Ball, Ball), "player on the ball too: any steady direction");
        }

        [Test]
        public void A_putter_on_the_rack_shows_only_to_its_owner_so_each_player_sees_just_their_own_there()
        {
            Assert.IsTrue(GolfPutter.IsShown(true, new int[0]), "the owner sees it on the rack");
            Assert.IsFalse(GolfPutter.IsShown(false, new int[0]), "others don't");
            Assert.IsFalse(GolfPutter.IsShown(false, Abandoned()), "back on the rack after an abandon");
        }

        [Test]
        public void Everyone_sees_a_players_putter_during_their_round()
        {
            Assert.IsTrue(GolfPutter.IsShown(false, Started(3)));
            Assert.IsTrue(GolfPutter.IsShown(true, Started(3)));
        }

        [Test]
        public void A_held_putter_stays_in_the_hand()
        {
            Assert.AreEqual(GolfPutter.PlaceInHand, GolfPutter.PutterPlace(Started(2), true), "in a round");
            Assert.AreEqual(GolfPutter.PlaceInHand, GolfPutter.PutterPlace(new int[0], true), "no round");
        }
    }
}
