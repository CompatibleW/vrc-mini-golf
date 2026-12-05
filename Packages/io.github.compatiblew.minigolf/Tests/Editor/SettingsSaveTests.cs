using NUnit.Framework;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Player settings saved between visits (ADR-0005, ADR-0009): one PlayerData string for the
    /// world, versioned like the course saves, encoded and decoded by the kit's static methods.
    /// </summary>
    public class SettingsSaveTests
    {
        private GameObject kits;

        [SetUp]
        public void MakeKitParent() { kits = new GameObject("Kits"); }

        [TearDown]
        public void RemoveKits() { Object.DestroyImmediate(kits); }

        /// <summary>A kit with the world's default settings, as Add to Scene places it.</summary>
        private GolfPlayerKit NewKit()
        {
            GameObject go = new GameObject("Player Kit");
            go.transform.SetParent(kits.transform);
            return go.AddComponent<GolfPlayerKit>();
        }

        [Test]
        public void Settings_come_back_as_they_were_saved()
        {
            GolfPlayerKit before = NewKit();
            before.freeSwing = true;
            before.showAimGuide = false;
            before.autoSize = false;
            before.manualLength = 1.15f;
            before.headScale = 1.25f;
            string saved = GolfPlayerKit.EncodeSettings(before.GetSettings());

            GolfPlayerKit after = NewKit();
            after.SetSettings(GolfPlayerKit.DecodeSettings(saved, after.GetSettings()));
            Assert.IsTrue(after.freeSwing, "free swing");
            Assert.IsFalse(after.showAimGuide, "aim guide");
            Assert.IsFalse(after.autoSize, "auto size");
            Assert.AreEqual(1.15f, after.manualLength, 0.0005f, "length");
            Assert.AreEqual(1.25f, after.headScale, 0.0005f, "head scale");
        }

        /// <summary>The 1.0 settings format, frozen: every 1.x build must read this exactly so. Never edit it.</summary>
        private const string SettingsV1Fixture = "1|1|0|0|1150|1250";

        [Test]
        public void The_frozen_1_0_settings_still_decode()
        {
            GolfPlayerKit kit = NewKit();
            kit.SetSettings(GolfPlayerKit.DecodeSettings(SettingsV1Fixture, kit.GetSettings()));
            Assert.IsTrue(kit.freeSwing, "free swing");
            Assert.IsFalse(kit.showAimGuide, "aim guide");
            Assert.IsFalse(kit.autoSize, "auto size");
            Assert.AreEqual(1.15f, kit.manualLength, 0.0005f, "length");
            Assert.AreEqual(1.25f, kit.headScale, 0.0005f, "head scale");
            Assert.IsFalse(GolfPlayerKit.IsSettingsSaveReadOnly(SettingsV1Fixture));
        }

        [Test]
        public void Every_1_0_setting_keeps_its_place_in_the_save()
        {
            // Settings added later go after these, so after the format number the save still
            // starts the same way.
            GolfPlayerKit kit = NewKit();
            kit.freeSwing = true;
            kit.showAimGuide = false;
            kit.autoSize = false;
            kit.manualLength = 1.15f;
            kit.headScale = 1.25f;
            string saved = GolfPlayerKit.EncodeSettings(kit.GetSettings());
            string v1Settings = SettingsV1Fixture.Substring(SettingsV1Fixture.IndexOf('|'));
            string settings = saved.Substring(saved.IndexOf('|'));
            Assert.IsTrue(settings == v1Settings || settings.StartsWith(v1Settings + "|"), saved);
        }

        [Test]
        public void Easier_putting_comes_back_as_it_was_saved()
        {
            foreach (int chosen in new[] { GolfPlayerKit.EasierPuttingOn, GolfPlayerKit.EasierPuttingOff, GolfPlayerKit.EasierPuttingNotChosen })
            {
                GolfPlayerKit before = NewKit();
                int[] settings = before.GetSettings();
                settings[GolfPlayerKit.SettingEasierPutting] = chosen;
                before.SetSettings(settings);
                string saved = GolfPlayerKit.EncodeSettings(before.GetSettings());

                GolfPlayerKit after = NewKit();
                after.SetSettings(GolfPlayerKit.DecodeSettings(saved, after.GetSettings()));
                Assert.AreEqual(chosen, after.GetSettings()[GolfPlayerKit.SettingEasierPutting], saved);
            }
        }

        [Test]
        public void A_new_player_has_not_chosen_easier_putting_so_it_follows_their_input()
        {
            Assert.AreEqual(GolfPlayerKit.EasierPuttingNotChosen, NewKit().GetSettings()[GolfPlayerKit.SettingEasierPutting]);
        }

        [Test]
        public void A_1_0_save_has_not_chosen_easier_putting()
        {
            GolfPlayerKit kit = NewKit();
            kit.SetSettings(GolfPlayerKit.DecodeSettings(SettingsV1Fixture, kit.GetSettings()));
            Assert.AreEqual(GolfPlayerKit.EasierPuttingNotChosen, kit.GetSettings()[GolfPlayerKit.SettingEasierPutting]);
        }

        /// <summary>Settings format 2 (easier putting added), frozen: every later build must read this exactly so. Never edit it.</summary>
        private const string SettingsV2Fixture = "2|1|0|0|1150|1250|1";

        [Test]
        public void The_frozen_format_2_settings_still_decode()
        {
            GolfPlayerKit kit = NewKit();
            kit.SetSettings(GolfPlayerKit.DecodeSettings(SettingsV2Fixture, kit.GetSettings()));
            Assert.IsTrue(kit.freeSwing, "free swing");
            Assert.IsFalse(kit.showAimGuide, "aim guide");
            Assert.IsFalse(kit.autoSize, "auto size");
            Assert.AreEqual(1.15f, kit.manualLength, 0.0005f, "length");
            Assert.AreEqual(1.25f, kit.headScale, 0.0005f, "head scale");
            Assert.AreEqual(GolfPlayerKit.EasierPuttingOn, kit.GetSettings()[GolfPlayerKit.SettingEasierPutting], "easier putting");
            Assert.IsFalse(GolfPlayerKit.IsSettingsSaveReadOnly(SettingsV2Fixture));
        }

        [Test]
        public void A_save_with_easier_putting_is_a_newer_format_than_1_0()
        {
            // So a build from before easier putting treats it as read-only instead of writing
            // it back without the setting.
            GolfPlayerKit kit = NewKit();
            string saved = GolfPlayerKit.EncodeSettings(kit.GetSettings());
            Assert.That(GolfPlayerKit.SettingsFormat, Is.GreaterThan(1));
            Assert.IsTrue(saved.StartsWith(GolfPlayerKit.SettingsFormat + "|"), saved);
        }

        [Test]
        public void Volume_and_haptics_come_back_as_they_were_saved()
        {
            GolfPlayerKit before = NewKit();
            before.volume = 0.3f;
            before.haptics = false;
            string saved = GolfPlayerKit.EncodeSettings(before.GetSettings());

            GolfPlayerKit after = NewKit();
            after.SetSettings(GolfPlayerKit.DecodeSettings(saved, after.GetSettings()));
            Assert.AreEqual(0.3f, after.volume, 0.0005f, "volume");
            Assert.IsFalse(after.haptics, "haptics");
        }

        [Test]
        public void A_new_player_hears_everything_at_full_volume_with_haptics_on()
        {
            GolfPlayerKit kit = NewKit();
            Assert.AreEqual(1f, kit.volume, "volume");
            Assert.IsTrue(kit.haptics, "haptics");
        }

        [Test]
        public void A_save_from_before_volume_and_haptics_keeps_full_volume_and_haptics_on()
        {
            GolfPlayerKit kit = NewKit();
            kit.SetSettings(GolfPlayerKit.DecodeSettings(SettingsV2Fixture, kit.GetSettings()));
            Assert.AreEqual(1f, kit.volume, "volume");
            Assert.IsTrue(kit.haptics, "haptics");
        }

        [Test]
        public void A_saved_volume_outside_0_to_100_percent_comes_back_within_it()
        {
            GolfPlayerKit kit = NewKit();
            kit.SetSettings(GolfPlayerKit.DecodeSettings("3|0|1|1|900|1000|-1|250|1", kit.GetSettings()));
            Assert.AreEqual(1f, kit.volume, "too loud");
            kit.SetSettings(GolfPlayerKit.DecodeSettings("3|0|1|1|900|1000|-1|-40|1", kit.GetSettings()));
            Assert.AreEqual(0f, kit.volume, "below silent");
        }

        /// <summary>Settings format 3 (volume and haptics added), frozen: every later build must read this exactly so. Never edit it.</summary>
        private const string SettingsV3Fixture = "3|1|0|0|1150|1250|1|40|0";

        [Test]
        public void The_frozen_format_3_settings_still_decode()
        {
            GolfPlayerKit kit = NewKit();
            kit.SetSettings(GolfPlayerKit.DecodeSettings(SettingsV3Fixture, kit.GetSettings()));
            Assert.IsTrue(kit.freeSwing, "free swing");
            Assert.IsFalse(kit.showAimGuide, "aim guide");
            Assert.IsFalse(kit.autoSize, "auto size");
            Assert.AreEqual(1.15f, kit.manualLength, 0.0005f, "length");
            Assert.AreEqual(1.25f, kit.headScale, 0.0005f, "head scale");
            Assert.AreEqual(GolfPlayerKit.EasierPuttingOn, kit.GetSettings()[GolfPlayerKit.SettingEasierPutting], "easier putting");
            Assert.AreEqual(0.4f, kit.volume, 0.0005f, "volume");
            Assert.IsFalse(kit.haptics, "haptics");
            Assert.IsFalse(GolfPlayerKit.IsSettingsSaveReadOnly(SettingsV3Fixture));
        }

        [Test]
        public void A_save_with_volume_and_haptics_is_a_newer_format_than_2()
        {
            // So a build from before them treats it as read-only instead of writing it back without them.
            Assert.That(GolfPlayerKit.SettingsFormat, Is.GreaterThanOrEqualTo(3));
            Assert.IsTrue(GolfPlayerKit.EncodeSettings(NewKit().GetSettings()).StartsWith(GolfPlayerKit.SettingsFormat + "|"));
        }

        [Test]
        public void A_new_player_sees_other_players_trails()
        {
            Assert.IsTrue(NewKit().showOtherTrails);
        }

        [Test]
        public void Hiding_other_players_trails_comes_back_as_it_was_saved()
        {
            GolfPlayerKit before = NewKit();
            before.showOtherTrails = false;
            string saved = GolfPlayerKit.EncodeSettings(before.GetSettings());

            GolfPlayerKit after = NewKit();
            after.SetSettings(GolfPlayerKit.DecodeSettings(saved, after.GetSettings()));
            Assert.IsFalse(after.showOtherTrails);
        }

        [Test]
        public void A_save_from_before_trails_shows_other_players_trails()
        {
            GolfPlayerKit kit = NewKit();
            kit.SetSettings(GolfPlayerKit.DecodeSettings(SettingsV3Fixture, kit.GetSettings()));
            Assert.IsTrue(kit.showOtherTrails);
        }

        /// <summary>Settings format 4 (showing other players' trails added), frozen: every later build must read this exactly so. Never edit it.</summary>
        private const string SettingsV4Fixture = "4|1|0|0|1150|1250|1|40|0|0";

        [Test]
        public void The_frozen_format_4_settings_still_decode()
        {
            GolfPlayerKit kit = NewKit();
            kit.SetSettings(GolfPlayerKit.DecodeSettings(SettingsV4Fixture, kit.GetSettings()));
            Assert.IsTrue(kit.freeSwing, "free swing");
            Assert.AreEqual(1.15f, kit.manualLength, 0.0005f, "length");
            Assert.AreEqual(0.4f, kit.volume, 0.0005f, "volume");
            Assert.IsFalse(kit.haptics, "haptics");
            Assert.IsFalse(kit.showOtherTrails, "other players' trails");
            Assert.IsFalse(GolfPlayerKit.IsSettingsSaveReadOnly(SettingsV4Fixture));
        }

        [Test]
        public void A_save_with_the_trails_setting_is_a_newer_format_than_3()
        {
            // So a build from before it treats it as read-only instead of writing it back without it.
            Assert.That(GolfPlayerKit.SettingsFormat, Is.GreaterThanOrEqualTo(4));
            Assert.IsTrue(GolfPlayerKit.EncodeSettings(NewKit().GetSettings()).StartsWith(GolfPlayerKit.SettingsFormat + "|"));
        }

        [Test]
        public void A_new_player_has_no_fit_so_their_putter_is_auto_sized()
        {
            GolfPlayerKit kit = NewKit();
            Assert.IsTrue(kit.autoSize, "auto");
            Assert.AreEqual(0, kit.GetSettings()[GolfPlayerKit.SettingFit], "no fit");
        }

        [Test]
        public void A_fit_comes_back_as_it_was_saved()
        {
            GolfPlayerKit before = NewKit();
            int[] settings = before.GetSettings();
            settings[GolfPlayerKit.SettingAutoSize] = 0;
            settings[GolfPlayerKit.SettingFit] = 531;
            before.SetSettings(settings);
            string saved = GolfPlayerKit.EncodeSettings(before.GetSettings());

            GolfPlayerKit after = NewKit();
            after.SetSettings(GolfPlayerKit.DecodeSettings(saved, after.GetSettings()));
            Assert.IsFalse(after.autoSize, "not auto");
            Assert.AreEqual(531, after.GetSettings()[GolfPlayerKit.SettingFit], saved);
        }

        [Test]
        public void A_save_from_before_Fit_keeps_the_fixed_length_it_had()
        {
            // Format 4 saved a fixed 1.15 m putter: it stays 1.15 m, whatever the avatar.
            GolfPlayerKit kit = NewKit();
            kit.SetSettings(GolfPlayerKit.DecodeSettings(SettingsV4Fixture, kit.GetSettings()));
            Assert.IsFalse(kit.autoSize, "not auto");
            Assert.AreEqual(1.15f, kit.manualLength, 0.0005f, "length");
            Assert.AreEqual(0, kit.GetSettings()[GolfPlayerKit.SettingFit], "nothing fitted");
        }

        [Test]
        public void A_save_from_before_Fit_on_auto_stays_auto()
        {
            GolfPlayerKit kit = NewKit();
            kit.SetSettings(GolfPlayerKit.DecodeSettings("4|0|1|1|900|1000|-1|100|1|1", kit.GetSettings()));
            Assert.IsTrue(kit.autoSize);
            Assert.AreEqual(0, kit.GetSettings()[GolfPlayerKit.SettingFit]);
        }

        [Test]
        public void A_saved_fit_below_nothing_reads_as_no_fit()
        {
            GolfPlayerKit kit = NewKit();
            kit.SetSettings(GolfPlayerKit.DecodeSettings("5|0|1|0|900|1000|-1|100|1|1|-300", kit.GetSettings()));
            Assert.AreEqual(0, kit.GetSettings()[GolfPlayerKit.SettingFit]);
        }

        /// <summary>Settings format 5 (Fit added: the putter's length per eye height, in thousandths), frozen: every later build must read this exactly so. Never edit it.</summary>
        private const string SettingsV5Fixture = "5|1|0|0|880|1250|1|40|0|0|550";

        [Test]
        public void The_frozen_format_5_settings_still_decode()
        {
            GolfPlayerKit kit = NewKit();
            kit.SetSettings(GolfPlayerKit.DecodeSettings(SettingsV5Fixture, kit.GetSettings()));
            Assert.IsTrue(kit.freeSwing, "free swing");
            Assert.IsFalse(kit.autoSize, "auto size");
            Assert.AreEqual(0.88f, kit.manualLength, 0.0005f, "the length as fitted, for builds from before Fit");
            Assert.AreEqual(1.25f, kit.headScale, 0.0005f, "head scale");
            Assert.AreEqual(0.4f, kit.volume, 0.0005f, "volume");
            Assert.IsFalse(kit.showOtherTrails, "other players' trails");
            Assert.AreEqual(550, kit.GetSettings()[GolfPlayerKit.SettingFit], "fit");
            Assert.IsFalse(GolfPlayerKit.IsSettingsSaveReadOnly(SettingsV5Fixture));
        }

        [Test]
        public void A_save_with_Fit_is_a_newer_format_than_4()
        {
            // So a build from before Fit treats it as read-only instead of writing it back without it.
            Assert.That(GolfPlayerKit.SettingsFormat, Is.GreaterThanOrEqualTo(5));
            Assert.IsTrue(GolfPlayerKit.EncodeSettings(NewKit().GetSettings()).StartsWith(GolfPlayerKit.SettingsFormat + "|"));
        }

        [Test]
        public void The_volume_steps_in_tenths_between_silent_and_full()
        {
            Assert.AreEqual(0.9f, GolfPlayerKit.SteppedVolume(1f, -1), 1e-4f);
            Assert.AreEqual(1f, GolfPlayerKit.SteppedVolume(1f, 1), 1e-4f, "never louder than full");
            Assert.AreEqual(0f, GolfPlayerKit.SteppedVolume(0.1f, -1), 1e-4f);
            Assert.AreEqual(0f, GolfPlayerKit.SteppedVolume(0f, -1), 1e-4f, "never below silent");
            Assert.AreEqual(0.5f, GolfPlayerKit.SteppedVolume(0.43f, 1), 1e-4f, "an odd volume lands on the next step up");
            Assert.AreEqual(0.4f, GolfPlayerKit.SteppedVolume(0.43f, -1), 1e-4f, "or down");
        }

        [Test]
        public void Saved_putter_sizes_outside_the_world_limits_come_back_within_them()
        {
            GolfPlayerKit kit = NewKit();
            kit.manager = new GameObject("Manager").AddComponent<GolfManager>();
            kit.manager.transform.SetParent(kits.transform);
            kit.SetSettings(GolfPlayerKit.DecodeSettings("1|0|1|0|9000|50", kit.GetSettings()));
            Assert.AreEqual(kit.manager.maxLength, kit.manualLength, 0.0005f);
            Assert.AreEqual(kit.manager.minHeadScale, kit.headScale, 0.0005f);
        }

        [Test]
        public void Nothing_saved_means_the_world_defaults()
        {
            GolfPlayerKit kit = NewKit();
            int[] defaults = kit.GetSettings();
            foreach (string nothing in new[] { null, "", "not a save", "minigolf" })
            {
                CollectionAssert.AreEqual(defaults, GolfPlayerKit.DecodeSettings(nothing, defaults), nothing);
                Assert.IsFalse(GolfPlayerKit.IsSettingsSaveReadOnly(nothing), nothing);
            }
        }

        [Test]
        public void A_setting_missing_from_the_save_keeps_the_world_default()
        {
            // Written before head scale and length were saved, say: they keep the defaults.
            GolfPlayerKit kit = NewKit();
            kit.manualLength = 0.8f;
            kit.headScale = 1.5f;
            kit.SetSettings(GolfPlayerKit.DecodeSettings("1|1|0|0", kit.GetSettings()));
            Assert.IsTrue(kit.freeSwing);
            Assert.AreEqual(0.8f, kit.manualLength, 0.0005f);
            Assert.AreEqual(1.5f, kit.headScale, 0.0005f);
        }

        [Test]
        public void Settings_from_a_newer_format_apply_but_are_never_overwritten()
        {
            // A later format adds settings at the end; the ones this build knows still read.
            string newer = (GolfPlayerKit.SettingsFormat + 1) + "|1|0|0|1150|1250|1|75";
            Assert.IsTrue(GolfPlayerKit.IsSettingsSaveReadOnly(newer));

            GolfPlayerKit kit = NewKit();
            int[] defaults = kit.GetSettings();
            kit.SetSettings(GolfPlayerKit.DecodeSettings(newer, defaults));
            Assert.IsTrue(kit.freeSwing);
            Assert.AreEqual(1.15f, kit.manualLength, 0.0005f);

            kit.freeSwing = false;
            Assert.AreEqual(newer, GolfPlayerKit.NextSettingsSave(newer, kit.GetSettings(), defaults));
        }

        [Test]
        public void Changing_a_setting_writes_the_save()
        {
            GolfPlayerKit kit = NewKit();
            int[] defaults = kit.GetSettings();
            kit.showAimGuide = !kit.showAimGuide;
            string next = GolfPlayerKit.NextSettingsSave("", kit.GetSettings(), defaults);
            Assert.AreNotEqual("", next);

            GolfPlayerKit later = NewKit();
            later.SetSettings(GolfPlayerKit.DecodeSettings(next, later.GetSettings()));
            Assert.AreEqual(kit.showAimGuide, later.showAimGuide);
        }

        [Test]
        public void Settings_that_did_not_change_are_not_written()
        {
            GolfPlayerKit kit = NewKit();
            int[] defaults = kit.GetSettings();
            Assert.AreEqual("", GolfPlayerKit.NextSettingsSave("", kit.GetSettings(), defaults), "still the defaults: nothing to save");
            Assert.AreEqual("", GolfPlayerKit.NextSettingsSave(null, kit.GetSettings(), defaults));

            // An older save missing a setting this build has: unchanged settings leave it as it is.
            string older = "1|1|0";
            kit.SetSettings(GolfPlayerKit.DecodeSettings(older, defaults));
            Assert.AreEqual(older, GolfPlayerKit.NextSettingsSave(older, kit.GetSettings(), defaults));
        }
    }
}
