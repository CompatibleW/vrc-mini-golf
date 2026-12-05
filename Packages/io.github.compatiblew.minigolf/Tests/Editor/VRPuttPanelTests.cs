using NUnit.Framework;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The VR Putt panel (ADR-0005): with easier putting on, a VR player gets a world-space panel
    /// beside the ball, facing them, pressed with the pointer or a finger. They aim by looking;
    /// looking at the panel to press it doesn't move the aim.
    /// </summary>
    public class VRPuttPanelTests
    {
        private static readonly Vector3 Ball = new Vector3(0f, 0.05f, 2f);
        private static readonly Vector3 HeadBehindBall = new Vector3(0f, 1.6f, 0f);

        private static Vector3 Flat(Vector3 v) { return new Vector3(v.x, 0f, v.z); }

        [Test]
        public void The_panel_stands_beside_the_ball_on_the_players_right_a_little_above_the_green()
        {
            // The player looks along +z at the ball, so their right is +x.
            Vector3 spot = GolfPutter.VRPuttPanelSpot(Ball, HeadBehindBall);
            Assert.That(spot.x - Ball.x, Is.InRange(0.25f, 0.7f), "to the right, beside the ball");
            Assert.That(Mathf.Abs(spot.z - Ball.z), Is.LessThan(0.15f), "level with the ball, not in front of or behind it");
            Assert.That(spot.y - Ball.y, Is.InRange(0.1f, 0.6f), "a little above the green");
        }

        [Test]
        public void The_panel_follows_which_side_of_the_ball_the_player_stands()
        {
            // Standing off to +x and looking along -x at the ball, the player's right is +z.
            Vector3 head = new Vector3(2f, 1.6f, 2f);
            Vector3 spot = GolfPutter.VRPuttPanelSpot(Ball, head);
            Assert.That(spot.z - Ball.z, Is.InRange(0.25f, 0.7f), "to the player's right");
            Assert.That(Mathf.Abs(spot.x - Ball.x), Is.LessThan(0.15f));
        }

        [Test]
        public void A_player_right_over_the_ball_still_gets_the_panel_beside_it()
        {
            Vector3 head = Ball + Vector3.up * 1.5f;
            Vector3 spot = GolfPutter.VRPuttPanelSpot(Ball, head);
            Assert.That(Flat(spot - Ball).magnitude, Is.InRange(0.25f, 0.7f));
        }

        [Test]
        public void The_panel_faces_the_player()
        {
            Vector3 spot = GolfPutter.VRPuttPanelSpot(Ball, HeadBehindBall);
            Quaternion facing = GolfPutter.VRPuttPanelFacing(spot, HeadBehindBall);
            // A canvas is read from its back: its forward points away from the viewer.
            Assert.That(Vector3.Angle(facing * Vector3.forward, spot - HeadBehindBall), Is.LessThan(1f), "front toward the player's head");
            Assert.That(Vector3.Angle(facing * Vector3.up, Vector3.up), Is.LessThan(70f), "upright, tilted back toward them");
            Assert.That(Mathf.Abs((facing * Vector3.right).y), Is.LessThan(0.001f), "level side to side");
        }

        [Test]
        public void The_panel_moves_only_once_the_player_has_walked_away_from_where_it_was_placed()
        {
            Vector3 placedFrom = HeadBehindBall;
            Assert.IsFalse(GolfPutter.VRPuttPanelNeedsMove(placedFrom, placedFrom + new Vector3(0.2f, -0.4f, 0.1f)), "leaning in to press it");
            Assert.IsTrue(GolfPutter.VRPuttPanelNeedsMove(placedFrom, placedFrom + new Vector3(0.8f, 0f, 0f)), "walked round the ball");
        }

        // ---- Aim by looking -------------------------------------------------

        [Test]
        public void Looking_at_the_panel_is_told_apart_from_looking_along_the_putt()
        {
            Vector3 spot = GolfPutter.VRPuttPanelSpot(Ball, HeadBehindBall);
            Assert.IsTrue(GolfPutter.LooksAtVRPuttPanel(HeadBehindBall, (spot - HeadBehindBall).normalized, spot), "straight at it");
            Assert.IsFalse(GolfPutter.LooksAtVRPuttPanel(HeadBehindBall, (Ball + Vector3.forward * 3f - HeadBehindBall).normalized, spot), "down the line past the ball");
            Assert.IsFalse(GolfPutter.LooksAtVRPuttPanel(HeadBehindBall, Vector3.back, spot), "away from it");
        }

        private static bool HoldsAimLookingAt(Vector3 point)
        {
            Vector3 spot = GolfPutter.VRPuttPanelSpot(Ball, HeadBehindBall);
            return GolfPutter.HoldsVRAim(HeadBehindBall, (point - HeadBehindBall).normalized, Ball, spot);
        }

        [Test]
        public void Looking_out_along_the_putt_sets_the_aim()
        {
            Assert.IsFalse(HoldsAimLookingAt(Ball + new Vector3(0.3f, 0f, 3f)), "at a cup well past the ball");
            Assert.IsFalse(HoldsAimLookingAt(Ball + new Vector3(0f, 0f, 0.6f)), "just past the ball");
            Assert.IsFalse(HoldsAimLookingAt(HeadBehindBall + new Vector3(1f, 0.2f, 1f)), "level or up, toward the far end");
        }

        [Test]
        public void Looking_down_at_the_ball_or_the_panel_holds_the_aim()
        {
            // So turning the head down to the panel to press it doesn't drag the aim with it.
            Vector3 spot = GolfPutter.VRPuttPanelSpot(Ball, HeadBehindBall);
            Assert.IsTrue(HoldsAimLookingAt(Ball), "at the ball");
            Assert.IsTrue(HoldsAimLookingAt(spot), "at the panel");
            Assert.IsTrue(HoldsAimLookingAt(Vector3.Lerp(Ball, spot, 0.5f)), "on the way from the ball to the panel");
            Assert.IsTrue(HoldsAimLookingAt(new Vector3(spot.x, Ball.y, spot.z)), "at the green under the panel");
        }

        [Test]
        public void The_aim_follows_the_look_but_holds_while_the_player_looks_at_the_panel()
        {
            Vector3 aim = Vector3.forward;
            Vector3 lookRight = Vector3.right;
            Assert.AreEqual(lookRight, GolfPutter.VRPanelAim(aim, lookRight, false), "follows the look");
            Assert.AreEqual(aim, GolfPutter.VRPanelAim(aim, lookRight, true), "held while looking at the panel");
            Assert.AreEqual(aim, GolfPutter.VRPanelAim(aim, Vector3.zero, false), "held while looking straight down");
        }

        // ---- Finger presses -------------------------------------------------

        private static readonly Vector2 Min = new Vector2(-0.05f, -0.03f);
        private static readonly Vector2 Max = new Vector2(0.05f, 0.03f);

        [Test]
        public void A_fingertip_on_a_control_presses_it()
        {
            Assert.IsTrue(GolfPutter.IsPoking(Vector2.zero, 0f, Min, Max), "on its face");
            Assert.IsTrue(GolfPutter.IsPoking(new Vector2(0.04f, 0.02f), 0.01f, Min, Max), "just in front, near its edge");
            Assert.IsTrue(GolfPutter.IsPoking(Vector2.zero, -0.04f, Min, Max), "pushed a little through it");
        }

        [Test]
        public void A_fingertip_beside_in_front_of_or_well_behind_a_control_does_not_press_it()
        {
            Assert.IsFalse(GolfPutter.IsPoking(new Vector2(0.08f, 0f), 0f, Min, Max), "beside it");
            Assert.IsFalse(GolfPutter.IsPoking(Vector2.zero, 0.1f, Min, Max), "a hand's width in front");
            Assert.IsFalse(GolfPutter.IsPoking(Vector2.zero, -0.2f, Min, Max), "well behind the panel");
        }

        [Test]
        public void A_fingertip_on_the_power_slider_sets_the_power_where_it_touches()
        {
            Assert.AreEqual(0f, GolfPutter.SliderPowerAt(-0.05f, Min.x, Max.x), 0.0001f, "left end");
            Assert.AreEqual(0.75f, GolfPutter.SliderPowerAt(0.025f, Min.x, Max.x), 0.0001f, "three quarters along");
            Assert.AreEqual(1f, GolfPutter.SliderPowerAt(0.2f, Min.x, Max.x), 0.0001f, "past the right end");
        }
    }
}
