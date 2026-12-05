using NUnit.Framework;
using VRC.SDKBase;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Easier putting (ADR-0005): a player setting, on by default only for touch, that follows
    /// the current input. With it on, touch and VR get the Putt panel and desktop gets Click
    /// charge; with it off, VR swings and desktop holds Use to charge. Touch has no other way
    /// to putt (holding Use doesn't work on a touch screen), so a touch player always gets the
    /// Putt panel, whatever the setting.
    /// </summary>
    public class EasierPuttingTests
    {
        private static readonly int Touch = GolfPutter.PuttingInput(false, (int)VRCInputMethod.Touch);
        private static readonly int Keyboard = GolfPutter.PuttingInput(false, (int)VRCInputMethod.Keyboard);
        private static readonly int VR = GolfPutter.PuttingInput(true, (int)VRCInputMethod.Index);

        [Test]
        public void Not_chosen_yet_easier_putting_is_on_for_touch_only()
        {
            int notChosen = GolfPlayerKit.EasierPuttingNotChosen;
            Assert.IsTrue(GolfPutter.UsesEasierPutting(notChosen, Touch), "touch");
            Assert.IsFalse(GolfPutter.UsesEasierPutting(notChosen, Keyboard), "desktop");
            Assert.IsFalse(GolfPutter.UsesEasierPutting(notChosen, VR), "VR");
        }

        [Test]
        public void Once_chosen_the_setting_applies_whatever_the_input()
        {
            foreach (int input in new[] { Keyboard, VR })
            {
                Assert.IsTrue(GolfPutter.UsesEasierPutting(GolfPlayerKit.EasierPuttingOn, input), "on, input " + input);
                Assert.IsFalse(GolfPutter.UsesEasierPutting(GolfPlayerKit.EasierPuttingOff, input), "off, input " + input);
            }
        }

        [Test]
        public void With_easier_putting_touch_and_VR_get_the_Putt_panel_and_desktop_gets_Click_charge()
        {
            Assert.AreEqual(GolfPutter.MethodTouchPanel, GolfPutter.PuttingMethod(Touch, true), "touch");
            Assert.AreEqual(GolfPutter.MethodVRPanel, GolfPutter.PuttingMethod(VR, true), "VR");
            Assert.AreEqual(GolfPutter.MethodClickCharge, GolfPutter.PuttingMethod(Keyboard, true), "desktop");
        }

        [Test]
        public void Without_easier_putting_VR_swings_and_desktop_holds_Use_to_charge()
        {
            Assert.AreEqual(GolfPutter.MethodSwing, GolfPutter.PuttingMethod(VR, false), "VR");
            Assert.AreEqual(GolfPutter.MethodHoldCharge, GolfPutter.PuttingMethod(Keyboard, false), "desktop");
        }

        [Test]
        public void A_touch_player_always_putts_with_the_Putt_panel_whatever_the_setting()
        {
            foreach (int chosen in new[] { GolfPlayerKit.EasierPuttingOff, GolfPlayerKit.EasierPuttingOn, GolfPlayerKit.EasierPuttingNotChosen })
                Assert.IsTrue(GolfPutter.UsesEasierPutting(chosen, Touch), "setting " + chosen);
            Assert.AreEqual(GolfPutter.MethodTouchPanel, GolfPutter.PuttingMethod(Touch, false), "never sent to hold Use on a touch screen");
        }

        [Test]
        public void The_method_follows_the_input_mid_session()
        {
            int notChosen = GolfPlayerKit.EasierPuttingNotChosen;
            Assert.AreEqual(GolfPutter.MethodTouchPanel, MethodFor(notChosen, Touch), "on a phone");
            Assert.AreEqual(GolfPutter.MethodHoldCharge, MethodFor(notChosen, Keyboard), "then a keyboard");
            Assert.AreEqual(GolfPutter.MethodTouchPanel, MethodFor(notChosen, Touch), "back to touch");

            int on = GolfPlayerKit.EasierPuttingOn;
            Assert.AreEqual(GolfPutter.MethodTouchPanel, MethodFor(on, Touch), "turned on, on a phone");
            Assert.AreEqual(GolfPutter.MethodClickCharge, MethodFor(on, Keyboard), "turned on, then a keyboard");
        }

        private static int MethodFor(int setting, int input)
        {
            return GolfPutter.PuttingMethod(input, GolfPutter.UsesEasierPutting(setting, input));
        }

        [Test]
        public void Pressing_the_setting_switches_what_the_player_has_now_and_keeps_that_choice()
        {
            int notChosen = GolfPlayerKit.EasierPuttingNotChosen;
            Assert.AreEqual(GolfPlayerKit.EasierPuttingOn, GolfPutter.ToggledEasierPutting(notChosen, Keyboard), "a desktop player had it off");
            Assert.AreEqual(GolfPlayerKit.EasierPuttingOff, GolfPutter.ToggledEasierPutting(GolfPlayerKit.EasierPuttingOn, VR), "a VR player had it on");
            Assert.AreEqual(GolfPlayerKit.EasierPuttingOn, GolfPutter.ToggledEasierPutting(GolfPlayerKit.EasierPuttingOff, Keyboard));
        }

        [Test]
        public void Pressing_the_setting_on_touch_changes_nothing_since_touch_always_has_the_Putt_panel()
        {
            foreach (int chosen in new[] { GolfPlayerKit.EasierPuttingOff, GolfPlayerKit.EasierPuttingOn, GolfPlayerKit.EasierPuttingNotChosen })
                Assert.AreEqual(chosen, GolfPutter.ToggledEasierPutting(chosen, Touch), "setting " + chosen);
        }

        // ---- Click charge ---------------------------------------------------

        [Test]
        public void Click_charge_first_click_locks_aim_and_starts_the_meter_and_a_second_click_putts()
        {
            bool charging = false;
            int first = GolfPutter.ClickChargeStep(charging, true);
            Assert.AreEqual(GolfPutter.ClickStartsCharge, first, "first click");

            charging = GolfPutter.IsChargingAfterClick(first);
            Assert.IsTrue(charging, "the meter runs");
            int second = GolfPutter.ClickChargeStep(charging, true);
            Assert.AreEqual(GolfPutter.ClickPutts, second, "second click");
            Assert.IsFalse(GolfPutter.IsChargingAfterClick(second), "ready for the next putt");
        }

        [Test]
        public void Click_charge_does_not_start_while_the_ball_cannot_be_putted()
        {
            // Rolling, the hole finished, the ball out of reach, or just after a putt.
            int click = GolfPutter.ClickChargeStep(false, false);
            Assert.AreEqual(GolfPutter.ClickDoesNothing, click);
            Assert.IsFalse(GolfPutter.IsChargingAfterClick(click));
        }

        [Test]
        public void A_second_click_once_the_ball_cannot_be_putted_stops_the_meter_without_a_putt()
        {
            // For example the player walked out of reach while the meter ran.
            int click = GolfPutter.ClickChargeStep(true, false);
            Assert.AreEqual(GolfPutter.ClickCancels, click);
            Assert.IsFalse(GolfPutter.IsChargingAfterClick(click));
        }
    }
}
