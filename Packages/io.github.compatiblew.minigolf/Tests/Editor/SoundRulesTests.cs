using NUnit.Framework;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Sounds (spec #23, "Sound and haptics"): how loud and how high each sound plays, as the
    /// sound set's static rules (ADR-0005) work it out.
    /// </summary>
    public class SoundRulesTests
    {
        private const float FullPutt = 6.5f;   // the world's full-power putt (a full meter or Putt panel slider)

        [Test]
        public void A_full_power_putt_is_full_strength_and_a_light_tap_barely_any()
        {
            Assert.AreEqual(1f, GolfSoundSet.StrengthOf(6.5f, FullPutt), 1e-4f);
            Assert.AreEqual(1f, GolfSoundSet.StrengthOf(8f, FullPutt), 1e-4f, "a VR swing harder than full power is still full");
            Assert.AreEqual(0.05f, GolfSoundSet.StrengthOf(0.325f, FullPutt), 1e-4f);
            Assert.AreEqual(0f, GolfSoundSet.StrengthOf(0f, FullPutt));
            Assert.AreEqual(0f, GolfSoundSet.StrengthOf(1f, 0f), "no full speed: no strength");
        }

        [Test]
        public void A_light_tap_and_a_full_putt_sound_clearly_different_in_pitch_as_well_as_volume()
        {
            // Playtest feedback #65: the putt sound telegraphs how the putt registered.
            float tap = GolfSoundSet.StrengthOf(0.4f, FullPutt), full = GolfSoundSet.StrengthOf(FullPutt, FullPutt);

            Assert.That(GolfSoundSet.StrengthVolume(full), Is.EqualTo(1f).Within(1e-4f), "a full putt plays at full volume");
            Assert.That(GolfSoundSet.StrengthVolume(tap), Is.LessThan(0.4f), "a tap is much quieter");
            Assert.That(GolfSoundSet.StrengthVolume(tap), Is.GreaterThan(0.2f), "but still heard");

            float semitones = 12f * UnityEngine.Mathf.Log(GolfSoundSet.StrengthPitch(full) / GolfSoundSet.StrengthPitch(tap), 2f);
            Assert.That(semitones, Is.GreaterThanOrEqualTo(7f), "a full putt is at least a fifth higher than a tap");
        }

        [Test]
        public void Harder_putts_and_wall_hits_are_louder_and_higher()
        {
            float lastVolume = -1f, lastPitch = -1f;
            for (int i = 0; i <= 10; i++)
            {
                float s = i / 10f;
                Assert.That(GolfSoundSet.StrengthVolume(s), Is.GreaterThan(lastVolume), "volume at " + s);
                Assert.That(GolfSoundSet.StrengthPitch(s), Is.GreaterThan(lastPitch), "pitch at " + s);
                lastVolume = GolfSoundSet.StrengthVolume(s);
                lastPitch = GolfSoundSet.StrengthPitch(s);
            }
        }

        [Test]
        public void A_wall_hit_is_as_strong_as_the_ball_was_going_into_the_wall()
        {
            Assert.AreEqual(1f, GolfSoundSet.WallHitStrength(GolfSoundSet.FullWallHitSpeed), 1e-4f);
            Assert.AreEqual(1f, GolfSoundSet.WallHitStrength(10f), 1e-4f);
            Assert.AreEqual(0.5f, GolfSoundSet.WallHitStrength(GolfSoundSet.FullWallHitSpeed / 2f), 1e-4f);
        }

        [Test]
        public void A_ball_brushing_a_rail_makes_no_sound()
        {
            Assert.IsFalse(GolfSoundSet.WallHitHeard(0f));
            Assert.IsFalse(GolfSoundSet.WallHitHeard(0.05f), "rolling along a rail");
            Assert.IsTrue(GolfSoundSet.WallHitHeard(0.5f), "a gentle bank shot");
        }

        [Test]
        public void How_loud_a_sound_plays_is_the_worlds_master_volume_times_the_players_volume_times_the_sounds_own()
        {
            Assert.AreEqual(1f, GolfSoundSet.Loudness(1f, 1f, 1f), 1e-4f);
            Assert.AreEqual(0.5f * 0.8f * 0.5f, GolfSoundSet.Loudness(0.5f, 0.8f, 0.5f), 1e-4f);
            Assert.AreEqual(0f, GolfSoundSet.Loudness(1f, 0f, 1f), "a player who turned the volume off hears nothing");
            Assert.AreEqual(1f, GolfSoundSet.Loudness(2f, 1f, 1f), 1e-4f, "never louder than full");
            Assert.AreEqual(0f, GolfSoundSet.Loudness(-1f, 1f, 1f), "never below silent");
        }
    }
}
