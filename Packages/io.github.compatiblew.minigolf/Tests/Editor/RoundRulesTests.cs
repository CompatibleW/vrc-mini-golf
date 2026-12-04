using NUnit.Framework;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The round rules (ADR-0005): one static transition from (round, event, rule settings)
    /// to a new round, read back through the kit's static round readers.
    /// </summary>
    public class RoundRulesTests
    {
        private const int Max = 10;

        private static int[] Step(int[] round, int roundEvent, bool skipScoresMax = true)
        {
            return GolfPlayerKit.StepRound(round, roundEvent, Max, skipScoresMax);
        }

        private static int[] Started(int holeCount)
        {
            return Step(GolfPlayerKit.NewRound(holeCount), GolfPlayerKit.EventStartRound);
        }

        [Test]
        public void Each_putt_is_a_stroke_and_sinking_scores_the_strokes_taken()
        {
            int[] round = Started(3);
            round = Step(round, GolfPlayerKit.EventPutt);
            round = Step(round, GolfPlayerKit.EventPutt);
            Assert.AreEqual(2, GolfPlayerKit.RoundStrokes(round));

            round = Step(round, GolfPlayerKit.EventSink);
            Assert.AreEqual(2, GolfPlayerKit.RoundScore(round, 0));
            Assert.IsTrue(GolfPlayerKit.HasOutcome(round, GolfPlayerKit.OutcomeHoleFinished));
        }

        [Test]
        public void Starting_a_round_puts_the_player_on_the_first_tee_with_no_holes_played()
        {
            int[] round = Started(3);
            Assert.AreEqual(GolfPlayerKit.PhasePlaying, GolfPlayerKit.RoundPhase(round));
            Assert.AreEqual(0, GolfPlayerKit.RoundHole(round));
            Assert.AreEqual(0, GolfPlayerKit.RoundStrokes(round));
            Assert.IsTrue(GolfPlayerKit.HasOutcome(round, GolfPlayerKit.OutcomeHoleStarted));
            for (int i = 0; i < 3; i++) Assert.AreEqual(GolfPlayerKit.NotPlayed, GolfPlayerKit.RoundScore(round, i));
        }

        [TestCase(GolfPlayerKit.EventOutOfBounds)]
        [TestCase(GolfPlayerKit.EventHazard)]
        [TestCase(GolfPlayerKit.EventStuck)]
        [TestCase(GolfPlayerKit.EventReset)]
        public void Each_penalty_adds_a_stroke_without_a_putt(int penalty)
        {
            int[] round = Step(Started(1), GolfPlayerKit.EventPutt);
            round = Step(round, penalty);
            Assert.AreEqual(2, GolfPlayerKit.RoundStrokes(round));
            Assert.IsTrue(GolfPlayerKit.HasOutcome(round, GolfPlayerKit.OutcomePenalty));
            Assert.AreEqual(GolfPlayerKit.PhasePlaying, GolfPlayerKit.RoundPhase(round));

            round = Step(round, GolfPlayerKit.EventPutt);
            round = Step(round, GolfPlayerKit.EventSink);
            Assert.AreEqual(3, GolfPlayerKit.RoundScore(round, 0));
        }

        [Test]
        public void A_ball_at_rest_on_max_strokes_ends_the_hole_scored_as_max()
        {
            int[] round = Started(2);
            for (int i = 0; i < Max - 1; i++) round = Step(round, GolfPlayerKit.EventPutt);
            round = Step(round, GolfPlayerKit.EventBallAtRest);
            Assert.AreEqual(GolfPlayerKit.PhasePlaying, GolfPlayerKit.RoundPhase(round), "one stroke short of the cap");

            round = Step(round, GolfPlayerKit.EventPutt);
            round = Step(round, GolfPlayerKit.EventBallAtRest);
            Assert.AreEqual(Max, GolfPlayerKit.RoundScore(round, 0));
            Assert.IsTrue(GolfPlayerKit.HasOutcome(round, GolfPlayerKit.OutcomeHoleFinished));
            Assert.IsTrue(GolfPlayerKit.HasOutcome(round, GolfPlayerKit.OutcomeStrokeCapped));
        }

        [Test]
        public void A_penalty_that_reaches_max_strokes_ends_the_hole_scored_as_max()
        {
            int[] round = Started(1);
            for (int i = 0; i < Max - 1; i++) round = Step(round, GolfPlayerKit.EventPutt);
            round = Step(round, GolfPlayerKit.EventHazard);
            Assert.AreEqual(Max, GolfPlayerKit.RoundScore(round, 0));
            Assert.IsTrue(GolfPlayerKit.HasOutcome(round, GolfPlayerKit.OutcomePenalty));
            Assert.IsTrue(GolfPlayerKit.HasOutcome(round, GolfPlayerKit.OutcomeStrokeCapped));
        }

        [Test]
        public void A_putt_sunk_on_the_last_allowed_stroke_scores_as_max()
        {
            int[] round = Started(1);
            for (int i = 0; i < Max; i++) round = Step(round, GolfPlayerKit.EventPutt);
            round = Step(round, GolfPlayerKit.EventSink);
            Assert.AreEqual(Max, GolfPlayerKit.RoundScore(round, 0));
            Assert.IsFalse(GolfPlayerKit.HasOutcome(round, GolfPlayerKit.OutcomeStrokeCapped));
        }

        [Test]
        public void A_skip_scores_max_strokes_by_default()
        {
            int[] round = Step(Step(Started(2), GolfPlayerKit.EventPutt), GolfPlayerKit.EventSkip);
            Assert.AreEqual(Max, GolfPlayerKit.RoundScore(round, 0));
            Assert.IsTrue(GolfPlayerKit.HasOutcome(round, GolfPlayerKit.OutcomeHoleFinished));
        }

        [Test]
        public void A_blank_skip_is_stored_distinctly_from_a_hole_not_yet_played()
        {
            int[] round = Step(Started(2), GolfPlayerKit.EventSkip, skipScoresMax: false);
            Assert.AreEqual(GolfPlayerKit.BlankSkip, GolfPlayerKit.RoundScore(round, 0));
            Assert.AreEqual(GolfPlayerKit.NotPlayed, GolfPlayerKit.RoundScore(round, 1));
            Assert.AreNotEqual(GolfPlayerKit.BlankSkip, GolfPlayerKit.NotPlayed);
            Assert.AreEqual(0, GolfPlayerKit.RoundTotal(round));
        }

        [Test]
        public void After_the_last_hole_the_round_finishes()
        {
            int[] round = Started(2);
            round = Step(Step(round, GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            round = Step(round, GolfPlayerKit.EventNextHole);
            Assert.AreEqual(1, GolfPlayerKit.RoundHole(round));
            Assert.AreEqual(0, GolfPlayerKit.RoundStrokes(round));
            Assert.IsTrue(GolfPlayerKit.HasOutcome(round, GolfPlayerKit.OutcomeHoleStarted));

            round = Step(Step(Step(round, GolfPlayerKit.EventPutt), GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            round = Step(round, GolfPlayerKit.EventNextHole);
            Assert.AreEqual(GolfPlayerKit.PhaseRoundFinished, GolfPlayerKit.RoundPhase(round));
            Assert.IsTrue(GolfPlayerKit.HasOutcome(round, GolfPlayerKit.OutcomeRoundFinished));
            Assert.AreEqual(3, GolfPlayerKit.RoundTotal(round));
        }

        [Test]
        public void A_round_is_complete_only_when_every_hole_is_finished()
        {
            int[] round = Started(3);
            round = Step(Step(Step(round, GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink), GolfPlayerKit.EventNextHole);
            round = Step(Step(round, GolfPlayerKit.EventSkip, skipScoresMax: false), GolfPlayerKit.EventNextHole);
            Assert.IsFalse(GolfPlayerKit.IsRoundComplete(round), "third hole not played yet");

            for (int i = 0; i < Max; i++) round = Step(round, GolfPlayerKit.EventPutt);
            round = Step(round, GolfPlayerKit.EventBallAtRest);
            Assert.IsTrue(GolfPlayerKit.IsRoundComplete(round), "sunk, blank skip and capped all count as finished");
        }

        [Test]
        public void A_round_ended_early_is_not_complete()
        {
            int[] round = Step(Started(2), GolfPlayerKit.EventEndRound);
            Assert.AreEqual(GolfPlayerKit.PhaseRoundFinished, GolfPlayerKit.RoundPhase(round));
            Assert.IsTrue(GolfPlayerKit.HasOutcome(round, GolfPlayerKit.OutcomeRoundFinished));
            Assert.IsFalse(GolfPlayerKit.IsRoundComplete(round));
        }

        [Test]
        public void A_complete_round_is_eligible_unless_it_has_a_blank_skip()
        {
            int[] scored = PlayTwoHoles(skipSecond: true, skipScoresMax: true);
            Assert.IsTrue(GolfPlayerKit.IsRoundEligible(scored), "a skip scored as max keeps the round eligible");

            int[] blank = PlayTwoHoles(skipSecond: true, skipScoresMax: false);
            Assert.IsTrue(GolfPlayerKit.IsRoundComplete(blank));
            Assert.IsFalse(GolfPlayerKit.IsRoundEligible(blank), "a blank skip makes the round ineligible");

            Assert.IsFalse(GolfPlayerKit.IsRoundEligible(Started(2)), "an incomplete round is never eligible");
        }

        [Test]
        public void A_personal_best_is_set_only_from_an_eligible_round()
        {
            int[] eligible = PlayTwoHoles(skipSecond: false, skipScoresMax: true);   // 1 + 1 = 2
            Assert.AreEqual(2, GolfPlayerKit.PersonalBestAfter(eligible, 0), "first eligible round sets the best");
            Assert.AreEqual(2, GolfPlayerKit.PersonalBestAfter(eligible, 5), "a lower total beats the best");
            Assert.AreEqual(1, GolfPlayerKit.PersonalBestAfter(eligible, 1), "a higher total keeps the best");

            int[] blank = PlayTwoHoles(skipSecond: true, skipScoresMax: false);      // total 1, but ineligible
            Assert.AreEqual(5, GolfPlayerKit.PersonalBestAfter(blank, 5));
            Assert.AreEqual(0, GolfPlayerKit.PersonalBestAfter(blank, 0));

            Assert.AreEqual(5, GolfPlayerKit.PersonalBestAfter(Started(2), 5), "an incomplete round never sets a best");
        }

        [Test]
        public void Starting_again_restarts_the_round_from_the_first_hole()
        {
            int[] round = PlayTwoHoles(skipSecond: false, skipScoresMax: true);
            round = Step(round, GolfPlayerKit.EventStartRound);
            Assert.AreEqual(GolfPlayerKit.PhasePlaying, GolfPlayerKit.RoundPhase(round));
            Assert.AreEqual(0, GolfPlayerKit.RoundHole(round));
            Assert.AreEqual(GolfPlayerKit.NotPlayed, GolfPlayerKit.RoundScore(round, 0));
        }

        [Test]
        public void Strokes_and_skips_do_nothing_once_the_hole_is_finished()
        {
            int[] finished = Step(Step(Started(2), GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            int[] after = Step(Step(Step(finished, GolfPlayerKit.EventPutt), GolfPlayerKit.EventReset), GolfPlayerKit.EventSkip);
            Assert.AreEqual(1, GolfPlayerKit.RoundScore(after, 0));
            Assert.AreEqual(1, GolfPlayerKit.RoundStrokes(after));
            Assert.AreEqual(GolfPlayerKit.PhaseHoleFinished, GolfPlayerKit.RoundPhase(after));
        }

        [Test]
        public void Stepping_never_changes_the_round_passed_in()
        {
            int[] round = Started(2);
            int[] before = (int[])round.Clone();
            Step(round, GolfPlayerKit.EventPutt);
            Step(round, GolfPlayerKit.EventSkip);
            CollectionAssert.AreEqual(before, round);
        }

        [Test]
        public void A_resumed_round_carries_on_from_the_saved_hole_and_strokes()
        {
            int[] round = GolfPlayerKit.ResumedRound(new[] { 3, GolfPlayerKit.BlankSkip, GolfPlayerKit.NotPlayed }, 2, 4);
            Assert.AreEqual(GolfPlayerKit.PhasePlaying, GolfPlayerKit.RoundPhase(round));
            Assert.AreEqual(2, GolfPlayerKit.RoundHole(round));
            Assert.AreEqual(4, GolfPlayerKit.RoundStrokes(round));
            Assert.AreEqual(GolfPlayerKit.BlankSkip, GolfPlayerKit.RoundScore(round, 1));

            round = Step(Step(round, GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            Assert.AreEqual(5, GolfPlayerKit.RoundScore(round, 2));
        }

        [Test]
        public void A_round_resumed_on_a_finished_hole_moves_on_to_the_next()
        {
            int[] round = GolfPlayerKit.ResumedRound(new[] { 3, GolfPlayerKit.NotPlayed }, 0, 3);
            Assert.AreEqual(GolfPlayerKit.PhaseHoleFinished, GolfPlayerKit.RoundPhase(round));
            round = Step(round, GolfPlayerKit.EventNextHole);
            Assert.AreEqual(1, GolfPlayerKit.RoundHole(round));
            Assert.AreEqual(GolfPlayerKit.PhasePlaying, GolfPlayerKit.RoundPhase(round));
        }

        /// <summary>Two holes: the first sunk in one, the second sunk in one or skipped.</summary>
        private static int[] PlayTwoHoles(bool skipSecond, bool skipScoresMax)
        {
            int[] round = Started(2);
            round = Step(Step(round, GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            round = Step(round, GolfPlayerKit.EventNextHole);
            if (skipSecond) round = Step(round, GolfPlayerKit.EventSkip, skipScoresMax);
            else round = Step(Step(round, GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            return Step(round, GolfPlayerKit.EventNextHole);
        }
    }
}
