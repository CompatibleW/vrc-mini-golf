using NUnit.Framework;
using UnityEngine;
using VRC.SDKBase;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// VR haptics (spec #23, "Sound and haptics"): putt contact scaled by strength, rack ticks
    /// and panel presses, only in VR and only with the player's haptics setting on.
    /// </summary>
    public class HapticsTests
    {
        [Test]
        public void Haptics_play_only_in_VR_with_the_setting_on()
        {
            Assert.IsTrue(GolfPlayerKit.PlaysHaptics(true, true));
            Assert.IsFalse(GolfPlayerKit.PlaysHaptics(true, false), "turned off");
            Assert.IsFalse(GolfPlayerKit.PlaysHaptics(false, true), "desktop and touch have no controllers to buzz");
        }

        [Test]
        public void A_harder_putt_buzzes_longer_and_stronger()
        {
            // A pulse is (seconds, amplitude 0 to 1, frequency in Hz).
            Vector3 tap = GolfPlayerKit.PuttPulse(0.05f), full = GolfPlayerKit.PuttPulse(1f);
            Assert.That(full.x, Is.GreaterThan(tap.x), "longer");
            Assert.That(full.y, Is.GreaterThan(tap.y), "stronger");
            Assert.That(full.y, Is.LessThanOrEqualTo(1f));
            Assert.That(tap.y, Is.GreaterThan(0f), "a tap is still felt");
        }

        [Test]
        public void Rack_and_panel_pulses_are_short_ticks()
        {
            foreach (Vector3 tick in new[] { GolfPlayerKit.RackPulse(), GolfPlayerKit.PressPulse() })
            {
                Assert.That(tick.x, Is.InRange(0.005f, 0.05f), "seconds");
                Assert.That(tick.y, Is.InRange(0.1f, 1f), "amplitude");
            }
        }

        [Test]
        public void A_panel_press_buzzes_the_hand_that_just_pressed_Use()
        {
            Assert.AreEqual(VRC_Pickup.PickupHand.Left, GolfManager.PressingHand(VRC_Pickup.PickupHand.Left, 10f, 10.05f));
            Assert.AreEqual(VRC_Pickup.PickupHand.Right, GolfManager.PressingHand(VRC_Pickup.PickupHand.Right, 10f, 10.05f));
        }

        [Test]
        public void With_no_recent_Use_a_panel_press_buzzes_the_right_hand()
        {
            Assert.AreEqual(VRC_Pickup.PickupHand.Right, GolfManager.PressingHand(VRC_Pickup.PickupHand.Left, 10f, 12f), "long ago");
            Assert.AreEqual(VRC_Pickup.PickupHand.Right, GolfManager.PressingHand(VRC_Pickup.PickupHand.None, 0f, 0.01f), "never");
        }
    }
}
