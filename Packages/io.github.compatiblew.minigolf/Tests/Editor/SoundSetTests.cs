using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Sound sets as art (spec #23): one per world with an optional per-course override, one
    /// clip or a small random set per sound, and an empty slot mutes its sound.
    /// </summary>
    public class SoundSetTests
    {
        private GameObject root;

        [SetUp]
        public void MakeRoot() { root = new GameObject("Sound sets"); }

        [TearDown]
        public void RemoveRoot() { Object.DestroyImmediate(root); }

        private GolfSoundSet NewSet(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform);
            return go.AddComponent<GolfSoundSet>();
        }

        private static AudioClip Clip(string name)
        {
            return AudioClip.Create(name, 441, 1, 44100, false);
        }

        [Test]
        public void A_course_with_its_own_sound_set_uses_it_instead_of_the_worlds()
        {
            GolfSoundSet world = NewSet("World"), ice = NewSet("Ice course");
            Assert.AreSame(ice, GolfSoundSet.ActiveSet(ice, world));
        }

        [Test]
        public void A_course_without_one_uses_the_worlds()
        {
            GolfSoundSet world = NewSet("World");
            Assert.AreSame(world, GolfSoundSet.ActiveSet(null, world));
        }

        [Test]
        public void A_world_without_a_sound_set_is_silent()
        {
            Assert.IsNull(GolfSoundSet.ActiveSet(null, null));
        }

        [Test]
        public void A_courses_set_replaces_the_worlds_whole_so_its_empty_slots_mute()
        {
            GolfSoundSet world = NewSet("World"), ice = NewSet("Ice course");
            world.wallHit = new[] { Clip("thud") };
            ice.wallHit = new AudioClip[0];

            GolfSoundSet used = GolfSoundSet.ActiveSet(ice, world);
            Assert.IsNull(GolfSoundSet.PickClip(used.ClipsFor(GolfSoundSet.SoundWallHit), 0.5f));
        }

        [Test]
        public void An_empty_slot_mutes_its_sound()
        {
            Assert.IsNull(GolfSoundSet.PickClip(null, 0.5f));
            Assert.IsNull(GolfSoundSet.PickClip(new AudioClip[0], 0.5f));
            Assert.IsNull(GolfSoundSet.PickClip(new AudioClip[] { null, null }, 0.5f), "only missing clips");
        }

        [Test]
        public void A_slot_with_one_clip_always_plays_it()
        {
            AudioClip only = Clip("only");
            foreach (float r in new[] { 0f, 0.3f, 0.99f, 1f })
                Assert.AreSame(only, GolfSoundSet.PickClip(new[] { only }, r));
        }

        [Test]
        public void A_random_set_plays_each_of_its_clips_and_skips_missing_ones()
        {
            AudioClip a = Clip("a"), b = Clip("b"), c = Clip("c");
            AudioClip[] set = { a, null, b, c };
            AudioClip[] picked = Enumerable.Range(0, 100).Select(i => GolfSoundSet.PickClip(set, i / 100f)).ToArray();
            CollectionAssert.AreEquivalent(new[] { a, b, c }, picked.Distinct());
            Assert.AreSame(c, GolfSoundSet.PickClip(set, 1f), "a random value of exactly 1 still picks a clip");
        }

        [Test]
        public void Every_sound_has_its_own_slot()
        {
            GolfSoundSet set = NewSet("World");
            AudioClip[] slots = new AudioClip[GolfSoundSet.SoundCount];
            set.puttContact = new[] { slots[GolfSoundSet.SoundPutt] = Clip("putt") };
            set.wallHit = new[] { slots[GolfSoundSet.SoundWallHit] = Clip("wall") };
            set.lipOut = new[] { slots[GolfSoundSet.SoundLipOut] = Clip("lip") };
            set.cupDrop = new[] { slots[GolfSoundSet.SoundCupDrop] = Clip("cup") };
            set.penalty = new[] { slots[GolfSoundSet.SoundPenalty] = Clip("penalty") };
            set.holeFinished = new[] { slots[GolfSoundSet.SoundHoleFinished] = Clip("hole") };
            set.holeInOne = new[] { slots[GolfSoundSet.SoundHoleInOne] = Clip("ace") };
            set.roundFinished = new[] { slots[GolfSoundSet.SoundRoundFinished] = Clip("round") };
            set.uiClick = new[] { slots[GolfSoundSet.SoundClick] = Clip("click") };
            set.putterRack = new[] { slots[GolfSoundSet.SoundRack] = Clip("rack") };

            for (int sound = 0; sound < GolfSoundSet.SoundCount; sound++)
                CollectionAssert.AreEqual(new[] { slots[sound] }, set.ClipsFor(sound), "sound " + sound);
            Assert.IsNull(set.ClipsFor(GolfSoundSet.SoundNone));
        }
    }
}
