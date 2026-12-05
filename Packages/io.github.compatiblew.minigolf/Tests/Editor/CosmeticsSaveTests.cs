using NUnit.Framework;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// A player's cosmetic choices saved between visits (ADR-0005, ADR-0009): one Cosmetic ID per
    /// slot, under one PlayerData key for the world, versioned like the settings.
    /// </summary>
    public class CosmeticsSaveTests
    {
        private static string[] Chosen(string colour, string pattern, string trail = "", string head = "")
        {
            return new[] { colour, pattern, trail, head };
        }

        [Test]
        public void Choices_come_back_as_they_were_saved()
        {
            string saved = GolfPlayerKit.EncodeCosmetics(Chosen("colour-red", "pattern-stripes", "trail-sparks", "head-mallet"));

            CollectionAssert.AreEqual(Chosen("colour-red", "pattern-stripes", "trail-sparks", "head-mallet"), GolfPlayerKit.DecodeCosmetics(saved));
        }

        [Test]
        public void Nothing_saved_means_nothing_chosen_in_any_slot()
        {
            CollectionAssert.AreEqual(Chosen("", ""), GolfPlayerKit.DecodeCosmetics(""));
            CollectionAssert.AreEqual(Chosen("", ""), GolfPlayerKit.DecodeCosmetics(null));
            CollectionAssert.AreEqual(Chosen("", ""), GolfPlayerKit.DecodeCosmetics("not a save"));
        }

        [Test]
        public void Choices_are_saved_under_one_key_for_the_world()
        {
            Assert.AreEqual("minigolf.cosmetics", GolfPlayerKit.CosmeticsSaveKey);
            StringAssert.StartsWith(GolfPlayerKit.SaveKeyPrefix, GolfPlayerKit.CosmeticsSaveKey);
        }

        /// <summary>The 1.0 cosmetics format, frozen: every 1.x build must read this exactly so. Never edit it.</summary>
        private const string CosmeticsV1Fixture = "1|colour-red|pattern-stripes||";

        [Test]
        public void The_frozen_1_0_cosmetics_save_still_decodes()
        {
            CollectionAssert.AreEqual(Chosen("colour-red", "pattern-stripes"), GolfPlayerKit.DecodeCosmetics(CosmeticsV1Fixture));
            Assert.IsFalse(GolfPlayerKit.IsCosmeticsSaveReadOnly(CosmeticsV1Fixture));
        }

        [Test]
        public void This_build_writes_the_1_0_format()
        {
            Assert.AreEqual(CosmeticsV1Fixture, GolfPlayerKit.EncodeCosmetics(Chosen("colour-red", "pattern-stripes")));
        }

        [Test]
        public void A_save_from_a_newer_format_still_applies_but_is_never_overwritten()
        {
            const string newer = "2|colour-red|pattern-dots|||something-new";

            CollectionAssert.AreEqual(Chosen("colour-red", "pattern-dots"), GolfPlayerKit.DecodeCosmetics(newer));
            Assert.IsTrue(GolfPlayerKit.IsCosmeticsSaveReadOnly(newer));
            Assert.AreEqual(newer, GolfPlayerKit.NextCosmeticsSave(newer, Chosen("colour-blue", "pattern-dots")));
        }

        [Test]
        public void Picking_a_cosmetic_writes_the_save()
        {
            string saved = GolfPlayerKit.EncodeCosmetics(Chosen("colour-red", ""));

            string next = GolfPlayerKit.NextCosmeticsSave(saved, Chosen("colour-blue", ""));

            CollectionAssert.AreEqual(Chosen("colour-blue", ""), GolfPlayerKit.DecodeCosmetics(next));
        }

        [Test]
        public void Nothing_is_written_when_nothing_changed()
        {
            string saved = GolfPlayerKit.EncodeCosmetics(Chosen("colour-red", "pattern-stripes"));
            Assert.AreSame(saved, GolfPlayerKit.NextCosmeticsSave(saved, Chosen("colour-red", "pattern-stripes")));
            Assert.AreEqual("", GolfPlayerKit.NextCosmeticsSave("", Chosen("", "")), "a player who never picked anything has nothing to save");
        }

        [Test]
        public void A_choice_no_longer_in_the_catalog_stays_in_the_save_when_another_slot_changes()
        {
            // The colour was removed from the world's catalog, so the ball shows Automatic, but the
            // choice comes back if the creator restores the entry.
            string saved = GolfPlayerKit.EncodeCosmetics(Chosen("colour-removed", ""));
            string[] chosen = GolfPlayerKit.DecodeCosmetics(saved);
            chosen[GolfCatalog.SlotPattern] = "pattern-dots";

            string next = GolfPlayerKit.NextCosmeticsSave(saved, chosen);

            CollectionAssert.AreEqual(Chosen("colour-removed", "pattern-dots"), GolfPlayerKit.DecodeCosmetics(next));
        }

        [Test]
        public void Synced_choices_of_any_length_read_as_one_per_slot()
        {
            CollectionAssert.AreEqual(Chosen("", ""), GolfPlayerKit.CosmeticsFrom(new string[0]), "before the owner's first sync");
            CollectionAssert.AreEqual(Chosen("colour-red", ""), GolfPlayerKit.CosmeticsFrom(new[] { "colour-red", null }));
            CollectionAssert.AreEqual(Chosen("a", "b", "c", "d"), GolfPlayerKit.CosmeticsFrom(new[] { "a", "b", "c", "d", "from-a-newer-build" }));
        }
    }
}
