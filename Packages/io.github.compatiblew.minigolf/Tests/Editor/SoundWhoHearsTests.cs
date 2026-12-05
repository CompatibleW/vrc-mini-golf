using NUnit.Framework;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Who hears which sound (spec #23, "Sound and haptics"): ball sounds for everyone nearby,
    /// results for their owner only, and the cup drop for observers only on the owner's report.
    /// </summary>
    public class SoundWhoHearsTests
    {
        private const bool Owner = true, Observer = false;

        [Test]
        public void Everyone_nearby_hears_a_putt_and_a_wall_hit_from_their_own_run_of_the_ball()
        {
            Assert.IsTrue(GolfSoundSet.PlaysFromBall(GolfSoundSet.SoundPutt, Owner));
            Assert.IsTrue(GolfSoundSet.PlaysFromBall(GolfSoundSet.SoundPutt, Observer), "an observer's replay");
            Assert.IsTrue(GolfSoundSet.PlaysFromBall(GolfSoundSet.SoundWallHit, Owner));
            Assert.IsTrue(GolfSoundSet.PlaysFromBall(GolfSoundSet.SoundWallHit, Observer), "an observer's replay");
        }

        [Test]
        public void Only_the_owner_hears_a_lip_out()
        {
            Assert.IsTrue(GolfSoundSet.PlaysFromBall(GolfSoundSet.SoundLipOut, Owner));
            Assert.IsFalse(GolfSoundSet.PlaysFromBall(GolfSoundSet.SoundLipOut, Observer));
        }

        [Test]
        public void An_observer_never_hears_the_cup_drop_from_their_own_replay()
        {
            Assert.IsTrue(GolfSoundSet.PlaysFromBall(GolfSoundSet.SoundCupDrop, Owner), "the owner's game decides the sink");
            Assert.IsFalse(GolfSoundSet.PlaysFromBall(GolfSoundSet.SoundCupDrop, Observer), "a replay that drops may not have dropped for the owner");
        }

        [Test]
        public void An_observer_hears_the_cup_drop_when_the_owners_sunk_report_arrives()
        {
            Assert.IsTrue(GolfSoundSet.PlaysCupDropOnReport(GolfPlayerKit.BallMoving, GolfPlayerKit.BallSunk));
            Assert.IsTrue(GolfSoundSet.PlaysCupDropOnReport(GolfPlayerKit.BallAtRest, GolfPlayerKit.BallSunk), "a putt's start and sink in one sync");
        }

        [Test]
        public void An_observer_hears_each_sink_once_and_a_late_joiner_never_hears_one_from_before_they_came()
        {
            Assert.IsFalse(GolfSoundSet.PlaysCupDropOnReport(GolfPlayerKit.BallSunk, GolfPlayerKit.BallSunk), "the same report again");
            Assert.IsFalse(GolfSoundSet.PlaysCupDropOnReport(GolfSoundSet.NoBallStateSeen, GolfPlayerKit.BallSunk), "the first sync a late joiner gets");
            Assert.IsFalse(GolfSoundSet.PlaysCupDropOnReport(GolfPlayerKit.BallMoving, GolfPlayerKit.BallAtRest), "it stopped short");
            Assert.IsFalse(GolfSoundSet.PlaysCupDropOnReport(GolfPlayerKit.BallMoving, GolfPlayerKit.BallHidden));
        }

        [Test]
        public void A_ball_step_sounds_its_wall_hit_its_lip_out_and_its_sink()
        {
            CollectionAssert.AreEquivalent(new[] { GolfSoundSet.SoundWallHit }, GolfSoundSet.BallStepSounds(GolfBall.BallWallHit));
            CollectionAssert.AreEquivalent(new[] { GolfSoundSet.SoundLipOut }, GolfSoundSet.BallStepSounds(GolfBall.BallLipOut));
            CollectionAssert.AreEquivalent(new[] { GolfSoundSet.SoundCupDrop }, GolfSoundSet.BallStepSounds(GolfBall.BallSunk));
            CollectionAssert.AreEquivalent(new[] { GolfSoundSet.SoundWallHit, GolfSoundSet.SoundCupDrop },
                GolfSoundSet.BallStepSounds(GolfBall.BallWallHit | GolfBall.BallSunk));
        }

        [Test]
        public void A_ball_makes_no_rolling_sound_and_coming_to_rest_or_a_penalty_is_silent_at_the_ball()
        {
            CollectionAssert.IsEmpty(GolfSoundSet.BallStepSounds(0), "rolling");
            CollectionAssert.IsEmpty(GolfSoundSet.BallStepSounds(GolfBall.BallAtRest));
            CollectionAssert.IsEmpty(GolfSoundSet.BallStepSounds(GolfBall.BallOutOfBounds), "the penalty sound is the owner's, at the head");
            CollectionAssert.IsEmpty(GolfSoundSet.BallStepSounds(GolfBall.BallHazard));
            CollectionAssert.IsEmpty(GolfSoundSet.BallStepSounds(GolfBall.BallStuck));
        }
    }
}
