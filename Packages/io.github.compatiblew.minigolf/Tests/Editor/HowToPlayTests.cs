using NUnit.Framework;
using VRC.SDKBase;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// How to play (spec #23, CONTEXT.md): the start station page a player opens to see how to
    /// putt with the input they use now, VR, desktop or touch, as their easier putting setting
    /// makes it. It never opens on its own.
    /// </summary>
    public class HowToPlayTests
    {
        private static readonly int Touch = GolfPutter.PuttingInput(false, (int)VRCInputMethod.Touch);
        private static readonly int Keyboard = GolfPutter.PuttingInput(false, (int)VRCInputMethod.Keyboard);
        private static readonly int VR = GolfPutter.PuttingInput(true, (int)VRCInputMethod.Index);

        private const int NotChosen = GolfPlayerKit.EasierPuttingNotChosen;
        private const int On = GolfPlayerKit.EasierPuttingOn;
        private const int Off = GolfPlayerKit.EasierPuttingOff;

        private static readonly int[] Methods =
        {
            GolfPutter.MethodSwing, GolfPutter.MethodHoldCharge, GolfPutter.MethodTouchPanel,
            GolfPutter.MethodVRPanel, GolfPutter.MethodClickCharge,
        };

        // ---- Which controls it shows ----------------------------------------------------

        [Test]
        public void A_VR_player_sees_the_swing_and_with_easier_putting_the_Putt_panel()
        {
            Assert.AreEqual(GolfPutter.MethodSwing, GolfPanel.HowToPlayMethod(VR, NotChosen), "not chosen");
            Assert.AreEqual(GolfPutter.MethodSwing, GolfPanel.HowToPlayMethod(VR, Off), "off");
            Assert.AreEqual(GolfPutter.MethodVRPanel, GolfPanel.HowToPlayMethod(VR, On), "on");
        }

        [Test]
        public void A_desktop_player_sees_hold_to_charge_and_with_easier_putting_Click_charge()
        {
            Assert.AreEqual(GolfPutter.MethodHoldCharge, GolfPanel.HowToPlayMethod(Keyboard, NotChosen), "not chosen");
            Assert.AreEqual(GolfPutter.MethodHoldCharge, GolfPanel.HowToPlayMethod(Keyboard, Off), "off");
            Assert.AreEqual(GolfPutter.MethodClickCharge, GolfPanel.HowToPlayMethod(Keyboard, On), "on");
        }

        [Test]
        public void A_touch_player_always_sees_the_Putt_panel()
        {
            foreach (int setting in new[] { NotChosen, Off, On })
                Assert.AreEqual(GolfPutter.MethodTouchPanel, GolfPanel.HowToPlayMethod(Touch, setting), "setting " + setting);
        }

        [Test]
        public void Switching_input_switches_the_controls_shown()
        {
            Assert.AreEqual(GolfPutter.MethodTouchPanel, GolfPanel.HowToPlayMethod(Touch, NotChosen), "on a phone");
            Assert.AreEqual(GolfPutter.MethodHoldCharge, GolfPanel.HowToPlayMethod(Keyboard, NotChosen), "then a keyboard");
            Assert.AreEqual(GolfPutter.MethodTouchPanel, GolfPanel.HowToPlayMethod(Touch, NotChosen), "back to touch");
        }

        // ---- What it says -----------------------------------------------------------------

        [Test]
        public void VR_with_angle_lock_says_to_hold_the_trigger_to_lock_the_aim_then_swing()
        {
            string text = GolfPanel.HowToPlayText(GolfPutter.MethodSwing, false);
            StringAssert.Contains("trigger", text);
            StringAssert.Contains("lock the aim", text);
            StringAssert.Contains("swing through the ball", text);
            StringAssert.Contains("only the power", text);
        }

        [Test]
        public void VR_with_free_swing_says_the_swing_sets_the_direction_too()
        {
            string text = GolfPanel.HowToPlayText(GolfPutter.MethodSwing, true);
            StringAssert.Contains("direction", text);
            Assert.AreNotEqual(GolfPanel.HowToPlayText(GolfPutter.MethodSwing, false), text, "differs from angle lock");
        }

        [Test]
        public void Desktop_says_to_hold_Use_and_release_and_Click_charge_says_to_click_twice()
        {
            string hold = GolfPanel.HowToPlayText(GolfPutter.MethodHoldCharge, false);
            StringAssert.Contains("Hold Use", hold);
            StringAssert.Contains("Release to putt", hold);
            StringAssert.Contains("falls back", hold, "holding too long loses power");
            string click = GolfPanel.HowToPlayText(GolfPutter.MethodClickCharge, false);
            StringAssert.Contains("Click once", click);
            StringAssert.Contains("Click again", click);
            StringAssert.Contains("falls back", click, "waiting too long loses power");
        }

        [Test]
        public void The_Putt_panel_pages_name_the_slider_and_the_Putt_button()
        {
            string touch = GolfPanel.HowToPlayText(GolfPutter.MethodTouchPanel, false);
            StringAssert.Contains("slider", touch);
            StringAssert.Contains("tap Putt", touch);
            string vr = GolfPanel.HowToPlayText(GolfPutter.MethodVRPanel, false);
            StringAssert.Contains("slider", vr);
            StringAssert.Contains("press Putt", vr);
        }

        [Test]
        public void Every_way_to_putt_has_its_own_heading_and_text()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (int method in Methods)
            {
                Assert.IsTrue(seen.Add(GolfPanel.HowToPlayHeading(method, false)), "heading of method " + method);
                Assert.IsTrue(seen.Add(GolfPanel.HowToPlayText(method, false)), "text of method " + method);
            }
        }

        [Test]
        public void How_to_play_never_shows_the_product_name()
        {
            foreach (int method in Methods)
            foreach (bool freeSwing in new[] { false, true })
            {
                InWorldText.AssertNoProductName(GolfPanel.HowToPlayHeading(method, freeSwing), "heading " + method);
                InWorldText.AssertNoProductName(GolfPanel.HowToPlayText(method, freeSwing), "text " + method);
            }
        }

        // ---- Never opens on its own -------------------------------------------------------

        [Test]
        public void Only_the_How_to_play_button_opens_the_page()
        {
            Assert.AreEqual(GolfPanel.PageHowToPlay, GolfPanel.PageAfterPress(GolfPanel.ActShowHowToPlay));
            for (int action = 0; action <= GolfPanel.ActShowHowToPlay + 5; action++)
            {
                if (action == GolfPanel.ActShowHowToPlay) continue;
                Assert.AreNotEqual(GolfPanel.PageHowToPlay, GolfPanel.PageAfterPress(action), "action " + action);
            }
        }

        [Test]
        public void Back_returns_to_the_main_page_and_other_presses_keep_the_page()
        {
            Assert.AreEqual(GolfPanel.PageMain, GolfPanel.PageAfterPress(GolfPanel.ActShowMain));
            Assert.AreEqual(GolfPanel.PageUnchanged, GolfPanel.PageAfterPress(GolfPanel.ActToggleEasierPutting));
            Assert.AreEqual(GolfPanel.PageUnchanged, GolfPanel.PageAfterPress(GolfPanel.ActStartCourse));
        }
    }
}
