using NUnit.Framework;
using UnityEngine;
using VRC.SDKBase;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The Putt panel (ADR-0005): a player with easier putting on touch or in VR aims by looking,
    /// sets power on a slider and presses Putt, still holding their putter. The panel shows only
    /// while they putt with it, hold their putter and their ball is at rest within reach.
    /// </summary>
    public class PuttPanelTests
    {
        [Test]
        public void A_player_not_in_VR_whose_last_input_was_touch_putts_by_touch()
        {
            Assert.AreEqual(GolfPutter.InputTouch, GolfPutter.PuttingInput(false, (int)VRCInputMethod.Touch));
        }

        [Test]
        public void Keyboard_mouse_or_gamepad_gives_the_desktop_method()
        {
            Assert.AreEqual(GolfPutter.InputDesktop, GolfPutter.PuttingInput(false, (int)VRCInputMethod.Keyboard), "keyboard");
            Assert.AreEqual(GolfPutter.InputDesktop, GolfPutter.PuttingInput(false, (int)VRCInputMethod.Mouse), "mouse");
            Assert.AreEqual(GolfPutter.InputDesktop, GolfPutter.PuttingInput(false, (int)VRCInputMethod.Controller), "gamepad");
        }

        [Test]
        public void Before_any_input_is_seen_a_player_not_in_VR_gets_the_desktop_method()
        {
            // GetLastUsedInputMethod reports Count until it has seen an input.
            Assert.AreEqual(GolfPutter.InputDesktop, GolfPutter.PuttingInput(false, (int)VRCInputMethod.Count));
        }

        [Test]
        public void A_player_in_VR_swings_whatever_their_last_input()
        {
            Assert.AreEqual(GolfPutter.InputVR, GolfPutter.PuttingInput(true, (int)VRCInputMethod.Touch), "touch");
            Assert.AreEqual(GolfPutter.InputVR, GolfPutter.PuttingInput(true, (int)VRCInputMethod.Index), "controller");
        }

        private const float Reach = 3f;

        [Test]
        public void The_panel_shows_on_touch_while_holding_the_putter_with_the_ball_at_rest_within_reach()
        {
            Assert.IsTrue(GolfPutter.ShowsPuttPanel(GolfPutter.MethodTouchPanel, true, true, true, 1f, Reach));
        }

        [Test]
        public void The_panel_is_hidden_when_the_putter_is_not_held()
        {
            Assert.IsFalse(GolfPutter.ShowsPuttPanel(GolfPutter.MethodTouchPanel, false, true, true, 1f, Reach));
        }

        [Test]
        public void The_panel_is_hidden_while_the_ball_rolls_or_after_the_hole_is_finished()
        {
            Assert.IsFalse(GolfPutter.ShowsPuttPanel(GolfPutter.MethodTouchPanel, true, false, true, 1f, Reach), "rolling");
            Assert.IsFalse(GolfPutter.ShowsPuttPanel(GolfPutter.MethodTouchPanel, true, true, false, 1f, Reach), "hole finished");
        }

        [Test]
        public void The_panel_is_hidden_when_the_ball_is_out_of_reach()
        {
            Assert.IsTrue(GolfPutter.ShowsPuttPanel(GolfPutter.MethodTouchPanel, true, true, true, 3f, Reach), "at the edge of reach");
            Assert.IsFalse(GolfPutter.ShowsPuttPanel(GolfPutter.MethodTouchPanel, true, true, true, 3.1f, Reach), "just beyond");
        }

        [Test]
        public void Swinging_or_charging_players_never_get_a_Putt_panel()
        {
            Assert.IsFalse(GolfPutter.ShowsPuttPanel(GolfPutter.MethodHoldCharge, true, true, true, 1f, Reach), "hold to charge");
            Assert.IsFalse(GolfPutter.ShowsPuttPanel(GolfPutter.MethodClickCharge, true, true, true, 1f, Reach), "Click charge");
            Assert.IsFalse(GolfPutter.ShowsPuttPanel(GolfPutter.MethodSwing, true, true, true, 1f, Reach), "VR swing");
        }

        [Test]
        public void The_VR_panel_shows_under_the_same_conditions_as_the_touch_panel()
        {
            int vr = GolfPutter.MethodVRPanel;
            Assert.IsTrue(GolfPutter.ShowsPuttPanel(vr, true, true, true, 1f, Reach), "held, at rest, in play, within reach");
            Assert.IsFalse(GolfPutter.ShowsPuttPanel(vr, false, true, true, 1f, Reach), "not held");
            Assert.IsFalse(GolfPutter.ShowsPuttPanel(vr, true, false, true, 1f, Reach), "rolling");
            Assert.IsFalse(GolfPutter.ShowsPuttPanel(vr, true, true, false, 1f, Reach), "hole finished");
            Assert.IsFalse(GolfPutter.ShowsPuttPanel(vr, true, true, true, 3.1f, Reach), "out of reach");
        }

        [Test]
        public void Power_sets_the_launch_speed_in_proportion_up_to_the_hardest_putt()
        {
            Assert.AreEqual(6.5f, GolfPutter.PanelLaunchSpeed(1f, 6.5f), 0.0001f, "full");
            Assert.AreEqual(3.25f, GolfPutter.PanelLaunchSpeed(0.5f, 6.5f), 0.0001f, "half");
            Assert.AreEqual(0.65f, GolfPutter.PanelLaunchSpeed(0.1f, 6.5f), 0.0001f, "a tenth");
        }

        [Test]
        public void Power_is_kept_within_the_slider()
        {
            Assert.AreEqual(6.5f, GolfPutter.PanelLaunchSpeed(1.5f, 6.5f), 0.0001f, "above full");
            Assert.AreEqual(0.13f, GolfPutter.PanelLaunchSpeed(0f, 6.5f), 0.0001f, "empty still taps the ball, at 2% power");
            Assert.AreEqual(0.13f, GolfPutter.PanelLaunchSpeed(-1f, 6.5f), 0.0001f, "below empty");
        }

        [Test]
        public void The_aim_guide_grows_with_power_to_its_full_length()
        {
            Assert.AreEqual(1.2f, GolfPutter.AimGuideLength(1.2f, 1f), 0.0001f, "full power, full length");
            Assert.AreEqual(0.69f, GolfPutter.AimGuideLength(1.2f, 0.5f), 0.0001f, "half power");
            Assert.AreEqual(0.18f, GolfPutter.AimGuideLength(1.2f, 0f), 0.0001f, "no power still shows a stub of the line");
            Assert.AreEqual(1.2f, GolfPutter.AimGuideLength(1.2f, 2f), 0.0001f, "never past full length");
        }

        // Layout: anchors (xMin, yMin, xMax, yMax) as fractions of the screen. VRChat's own touch
        // controls sit in the bottom corners (joystick left, jump right).

        private static readonly Vector2 Landscape = new Vector2(2400f, 1080f);
        private static readonly Vector2 Portrait = new Vector2(1080f, 2400f);

        private static void AssertOnScreenAndCentred(Vector4 a, string what)
        {
            Assert.That(a.x >= 0f && a.y >= 0f && a.z <= 1f && a.w <= 1f, what + " on screen, was " + a);
            Assert.That(a.x < a.z && a.y < a.w, what + " has a size, was " + a);
            Assert.AreEqual(0.5f, (a.x + a.z) / 2f, 0.001f, what + " centred left to right");
        }

        [Test]
        public void In_landscape_the_panel_sits_at_the_bottom_between_the_corner_controls()
        {
            Vector4 a = GolfPutter.PuttPanelAnchors(Landscape);
            AssertOnScreenAndCentred(a, "landscape");
            Assert.That(a.x >= 0.25f && a.z <= 0.75f, "clear of the corners, was " + a);
            Assert.That(a.w <= 0.3f, "in the bottom part of the screen, was " + a);
        }

        [Test]
        public void In_portrait_the_panel_is_wider_and_sits_above_the_corner_controls()
        {
            Vector4 landscape = GolfPutter.PuttPanelAnchors(Landscape);
            Vector4 a = GolfPutter.PuttPanelAnchors(Portrait);
            AssertOnScreenAndCentred(a, "portrait");
            Assert.Greater(a.z - a.x, landscape.z - landscape.x, "wider share of the narrow screen");
            Assert.That(a.y >= 0.2f && a.w <= 0.5f, "above the corner controls, in the lower half, was " + a);
        }

        [Test]
        public void A_screen_not_taller_than_wide_or_not_known_yet_is_laid_out_as_landscape()
        {
            Vector4 landscape = GolfPutter.PuttPanelAnchors(Landscape);
            Assert.AreEqual(landscape, GolfPutter.PuttPanelAnchors(new Vector2(1000f, 1000f)), "square");
            Assert.AreEqual(landscape, GolfPutter.PuttPanelAnchors(Vector2.zero), "not known yet");
        }
    }
}
