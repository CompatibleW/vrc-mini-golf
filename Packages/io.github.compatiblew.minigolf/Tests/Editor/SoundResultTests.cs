using NUnit.Framework;
using Kit = Compatible.MiniGolf.GolfPlayerKit;
using Sounds = Compatible.MiniGolf.GolfSoundSet;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The owner's result sounds (spec #23, "Sound and haptics"): which one a step of the round
    /// plays, and what a panel press adds. Skip plays only the click; reaching max strokes only
    /// the penalty; Reset the click and the penalty.
    /// </summary>
    public class SoundResultTests
    {
        private const int MaxStrokes = 5;

        private static int[] Playing(int holes, int hole, int strokes)
        {
            int[] scores = new int[holes];
            for (int i = 0; i < holes; i++) scores[i] = i < hole ? 3 : Kit.NotPlayed;
            return Kit.ResumedRound(scores, hole, strokes);
        }

        private static int SoundAfter(int[] round, int roundEvent, bool followsSkip = false)
        {
            return Sounds.RoundSound(roundEvent, Kit.StepRound(round, roundEvent, MaxStrokes, true), followsSkip);
        }

        [Test]
        public void Sinking_a_hole_plays_hole_finished()
        {
            Assert.AreEqual(Sounds.SoundHoleFinished, SoundAfter(Playing(3, 0, 3), Kit.EventSink));
        }

        [Test]
        public void A_hole_in_one_plays_its_own_sound_instead_of_hole_finished()
        {
            Assert.AreEqual(Sounds.SoundHoleInOne, SoundAfter(Playing(3, 0, 1), Kit.EventSink));
        }

        [Test]
        public void A_ball_a_moving_piece_pushes_in_before_any_putt_is_not_a_hole_in_one()
        {
            // It scores one, but it wasn't putted in.
            Assert.AreEqual(Sounds.SoundHoleFinished, SoundAfter(Playing(3, 0, 0), Kit.EventSink));
        }

        [Test]
        public void Every_penalty_plays_the_one_penalty_sound()
        {
            foreach (int penalty in new[] { Kit.EventOutOfBounds, Kit.EventHazard, Kit.EventStuck, Kit.EventReset })
                Assert.AreEqual(Sounds.SoundPenalty, SoundAfter(Playing(3, 0, 1), penalty), "penalty event " + penalty);
        }

        [Test]
        public void Reaching_max_strokes_plays_only_the_penalty_sound()
        {
            Assert.AreEqual(Sounds.SoundPenalty, SoundAfter(Playing(3, 0, MaxStrokes), Kit.EventBallAtRest), "at rest on the last stroke");
            Assert.AreEqual(Sounds.SoundPenalty, SoundAfter(Playing(3, 0, MaxStrokes - 1), Kit.EventOutOfBounds), "a penalty reaching the cap");
        }

        [Test]
        public void Skip_plays_no_result_sound()
        {
            Assert.AreEqual(Sounds.SoundNone, SoundAfter(Playing(3, 0, 2), Kit.EventSkip));
        }

        [Test]
        public void Moving_on_to_the_next_hole_is_silent()
        {
            int[] finished = Kit.StepRound(Playing(3, 0, 2), Kit.EventSink, MaxStrokes, true);
            Assert.AreEqual(Sounds.SoundNone, SoundAfter(finished, Kit.EventNextHole));
        }

        [Test]
        public void Finishing_the_last_hole_plays_round_finished_when_the_round_ends()
        {
            int[] lastSunk = Kit.StepRound(Playing(3, 2, 2), Kit.EventSink, MaxStrokes, true);
            Assert.AreEqual(Sounds.SoundRoundFinished, SoundAfter(lastSunk, Kit.EventNextHole));

            int[] lastCapped = Kit.StepRound(Playing(3, 2, MaxStrokes), Kit.EventBallAtRest, MaxStrokes, true);
            Assert.AreEqual(Sounds.SoundRoundFinished, SoundAfter(lastCapped, Kit.EventNextHole), "after the cap's penalty, a moment later");
        }

        [Test]
        public void Skipping_the_last_hole_ends_the_round_with_only_the_click()
        {
            int[] lastSkipped = Kit.StepRound(Playing(3, 2, 2), Kit.EventSkip, MaxStrokes, true);
            Assert.AreEqual(Sounds.SoundNone, SoundAfter(lastSkipped, Kit.EventNextHole, followsSkip: true));
        }

        [Test]
        public void Putting_coming_to_rest_starting_and_leaving_a_round_play_no_result_sound()
        {
            Assert.AreEqual(Sounds.SoundNone, SoundAfter(Playing(3, 0, 1), Kit.EventPutt));
            Assert.AreEqual(Sounds.SoundNone, SoundAfter(Playing(3, 0, 1), Kit.EventBallAtRest));
            Assert.AreEqual(Sounds.SoundNone, SoundAfter(Kit.NewRound(3), Kit.EventStartRound));
            Assert.AreEqual(Sounds.SoundNone, SoundAfter(Playing(3, 1, 1), Kit.EventAbandon));
            Assert.AreEqual(Sounds.SoundNone, SoundAfter(Playing(3, 1, 1), Kit.EventEndRound), "a round cut short by a hole that can't be played");
        }

        [Test]
        public void An_event_that_changes_nothing_plays_nothing()
        {
            // A sink reported after the hole already finished, say.
            int[] finished = Kit.StepRound(Playing(3, 0, 2), Kit.EventSink, MaxStrokes, true);
            Assert.AreEqual(Sounds.SoundNone, SoundAfter(finished, Kit.EventSink));
            Assert.AreEqual(Sounds.SoundNone, SoundAfter(finished, Kit.EventReset));
        }
    }
}
