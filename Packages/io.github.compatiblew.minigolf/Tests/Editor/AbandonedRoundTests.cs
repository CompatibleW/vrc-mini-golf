using NUnit.Framework;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Abandoned rounds (ADR-0005): a round left without a stroke for 10 minutes, or left by
    /// starting a round on another course, leaves the course but stays resumable as that
    /// course's saved round.
    /// </summary>
    public class AbandonedRoundTests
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
        public void Ten_minutes_with_no_stroke_abandons_the_round()
        {
            int[] round = Step(Started(3), GolfPlayerKit.EventPutt);
            float lastStroke = 100f;
            Assert.IsFalse(GolfPlayerKit.IsRoundLeftAlone(round, lastStroke, lastStroke + 9 * 60 + 59), "a second short of 10 minutes");
            Assert.IsTrue(GolfPlayerKit.IsRoundLeftAlone(round, lastStroke, lastStroke + 10 * 60));

            round = Step(round, GolfPlayerKit.EventAbandon);
            Assert.IsFalse(GolfPlayerKit.IsRoundLeftAlone(round, lastStroke, lastStroke + 60 * 60), "an abandoned round is not abandoned again");
        }

        [Test]
        public void The_ten_minutes_run_from_the_last_stroke_or_the_start_of_a_hole()
        {
            int[] notStarted = GolfPlayerKit.NewRound(2);
            int[] round = Step(notStarted, GolfPlayerKit.EventStartRound);
            Assert.IsTrue(GolfPlayerKit.RestartsStrokeClock(notStarted, round), "the first hole starts");

            int[] putt = Step(round, GolfPlayerKit.EventPutt);
            Assert.IsTrue(GolfPlayerKit.RestartsStrokeClock(round, putt), "a putt");

            int[] penalty = Step(putt, GolfPlayerKit.EventReset);
            Assert.IsTrue(GolfPlayerKit.RestartsStrokeClock(putt, penalty), "a penalty is a stroke");

            int[] atRest = Step(penalty, GolfPlayerKit.EventBallAtRest);
            Assert.IsFalse(GolfPlayerKit.RestartsStrokeClock(penalty, atRest), "the ball stopping is not a stroke");

            int[] sunk = Step(putt, GolfPlayerKit.EventSink);
            Assert.IsFalse(GolfPlayerKit.RestartsStrokeClock(putt, sunk));
            int[] ignored = Step(sunk, GolfPlayerKit.EventPutt);
            Assert.IsFalse(GolfPlayerKit.RestartsStrokeClock(sunk, ignored), "a putt the round ignored is not a stroke");

            int[] nextHole = Step(sunk, GolfPlayerKit.EventNextHole);
            Assert.IsTrue(GolfPlayerKit.RestartsStrokeClock(sunk, nextHole), "the next hole starts");
        }

        [Test]
        public void Starting_a_round_on_another_course_abandons_the_current_one()
        {
            int[] playing = Step(Started(3), GolfPlayerKit.EventPutt);
            Assert.IsTrue(GolfPlayerKit.StartAbandonsRound(playing, onSameCourse: false));
            Assert.IsFalse(GolfPlayerKit.StartAbandonsRound(playing, onSameCourse: true), "starting the same course again restarts it");

            int[] holeFinished = Step(playing, GolfPlayerKit.EventSink);
            Assert.IsTrue(GolfPlayerKit.StartAbandonsRound(holeFinished, onSameCourse: false));

            int[] finished = Step(Step(Started(1), GolfPlayerKit.EventSkip), GolfPlayerKit.EventNextHole);
            Assert.IsFalse(GolfPlayerKit.StartAbandonsRound(finished, onSameCourse: false), "a finished round has nothing to keep");
            Assert.IsFalse(GolfPlayerKit.StartAbandonsRound(GolfPlayerKit.NewRound(3), onSameCourse: false));
            Assert.IsFalse(GolfPlayerKit.StartAbandonsRound(Step(playing, GolfPlayerKit.EventAbandon), onSameCourse: false), "already abandoned");
        }

        [Test]
        public void An_abandoned_round_leaves_the_course_but_keeps_its_hole_strokes_and_scores()
        {
            int[] round = Step(Step(Started(3), GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            round = Step(Step(Step(round, GolfPlayerKit.EventNextHole), GolfPlayerKit.EventPutt), GolfPlayerKit.EventPutt);

            round = Step(round, GolfPlayerKit.EventAbandon);
            Assert.AreEqual(GolfPlayerKit.PhaseAbandoned, GolfPlayerKit.RoundPhase(round));
            Assert.IsTrue(GolfPlayerKit.HasOutcome(round, GolfPlayerKit.OutcomeRoundAbandoned));
            Assert.IsFalse(GolfPlayerKit.IsRoundUnderWay(round), "the ball leaves the course");
            Assert.AreEqual(1, GolfPlayerKit.RoundHole(round));
            Assert.AreEqual(2, GolfPlayerKit.RoundStrokes(round));
            Assert.AreEqual(1, GolfPlayerKit.RoundScore(round, 0));
            Assert.AreEqual(GolfPlayerKit.NotPlayed, GolfPlayerKit.RoundScore(round, 1));

            int[] after = Step(Step(round, GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            Assert.AreEqual(2, GolfPlayerKit.RoundStrokes(after), "no strokes on an abandoned round");
            Assert.AreEqual(GolfPlayerKit.NotPlayed, GolfPlayerKit.RoundScore(after, 1));
        }

        [Test]
        public void Resuming_an_abandoned_round_restores_its_hole_strokes_scores_and_ball_position()
        {
            const int layout = 2;
            // Hole 1 sunk in 3, hole 2 blank-skipped, two putts on hole 3, then left alone.
            int[] round = Started(3);
            round = Step(Step(Step(Step(round, GolfPlayerKit.EventPutt), GolfPlayerKit.EventPutt), GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            round = Step(round, GolfPlayerKit.EventNextHole);
            round = Step(Step(round, GolfPlayerKit.EventSkip, skipScoresMax: false), GolfPlayerKit.EventNextHole);
            round = Step(Step(round, GolfPlayerKit.EventPutt), GolfPlayerKit.EventPutt);
            round = Step(round, GolfPlayerKit.EventAbandon);

            Vector3 rest = new Vector3(4.25f, 0.5f, -1.75f);
            string before = GolfPlayerKit.EncodeCourseSave(layout, 20, GolfPlayerKit.NewRound(3), Vector3.zero);
            string saved = GolfPlayerKit.NextCourseSave(before, layout, round, rest);

            int[] resumed = GolfPlayerKit.DecodeSavedRound(saved, layout, 3);
            Assert.AreEqual(GolfPlayerKit.PhasePlaying, GolfPlayerKit.RoundPhase(resumed));
            Assert.AreEqual(2, GolfPlayerKit.RoundHole(resumed));
            Assert.AreEqual(2, GolfPlayerKit.RoundStrokes(resumed));
            Assert.AreEqual(3, GolfPlayerKit.RoundScore(resumed, 0));
            Assert.AreEqual(GolfPlayerKit.BlankSkip, GolfPlayerKit.RoundScore(resumed, 1));
            Assert.AreEqual(GolfPlayerKit.NotPlayed, GolfPlayerKit.RoundScore(resumed, 2));
            Assert.That(Vector3.Distance(rest, GolfPlayerKit.DecodeSavedRest(saved)), Is.LessThan(0.001f));
            Assert.AreEqual(20, GolfPlayerKit.DecodeBest(saved, layout), "abandoning never touches the best");

            resumed = Step(Step(resumed, GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            Assert.AreEqual(3, GolfPlayerKit.RoundScore(resumed, 2), "play carries on from the saved strokes");
        }

        [Test]
        public void A_round_abandoned_on_a_finished_hole_resumes_on_the_next_hole()
        {
            int[] round = Step(Step(Started(2), GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            round = Step(round, GolfPlayerKit.EventAbandon);

            string saved = GolfPlayerKit.NextCourseSave("", 1, round, Vector3.zero);
            int[] resumed = GolfPlayerKit.DecodeSavedRound(saved, 1, 2);
            Assert.AreEqual(GolfPlayerKit.PhaseHoleFinished, GolfPlayerKit.RoundPhase(resumed));
            resumed = Step(resumed, GolfPlayerKit.EventNextHole);
            Assert.AreEqual(1, GolfPlayerKit.RoundHole(resumed));
            Assert.AreEqual(1, GolfPlayerKit.RoundScore(resumed, 0));
        }

        [Test]
        public void Only_a_round_under_way_can_be_abandoned()
        {
            int[] notStarted = Step(GolfPlayerKit.NewRound(2), GolfPlayerKit.EventAbandon);
            Assert.AreEqual(GolfPlayerKit.PhaseNotStarted, GolfPlayerKit.RoundPhase(notStarted));
            Assert.IsFalse(GolfPlayerKit.HasOutcome(notStarted, GolfPlayerKit.OutcomeRoundAbandoned));

            int[] finished = Step(Started(1), GolfPlayerKit.EventSkip);
            finished = Step(finished, GolfPlayerKit.EventNextHole);
            int[] after = Step(finished, GolfPlayerKit.EventAbandon);
            Assert.AreEqual(GolfPlayerKit.PhaseRoundFinished, GolfPlayerKit.RoundPhase(after));
            Assert.IsFalse(GolfPlayerKit.HasOutcome(after, GolfPlayerKit.OutcomeRoundAbandoned));
        }
    }
}
