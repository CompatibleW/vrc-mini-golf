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
            // Settings added later go after these, so the save still starts the same way.
            GolfPlayerKit kit = NewKit();
            kit.freeSwing = true;
            kit.showAimGuide = false;
            kit.autoSize = false;
            kit.manualLength = 1.15f;
            kit.headScale = 1.25f;
            string saved = GolfPlayerKit.EncodeSettings(kit.GetSettings());
            Assert.IsTrue(saved == SettingsV1Fixture || saved.StartsWith(SettingsV1Fixture + "|"), saved);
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
            string newer = "2|1|0|0|1150|1250|75";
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
