using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The ball step with real PhysX doing its part, the way GolfBall's FixedUpdate runs it:
    /// a rigidbody with no gravity and a frictionless, unbouncy material, so PhysX only keeps
    /// the ball out of the geometry and every force comes from StepBall.
    /// </summary>
    public class BallStepPhysXTests
    {
        private PhysXPutt physx;

        [SetUp]
        public void BuildScene()
        {
            physx = new PhysXPutt();
        }

        [TearDown]
        public void DestroyScene()
        {
            physx.Dispose();
        }

        [Test]
        public void A_2_5_m_per_s_putt_on_a_physx_green_travels_2_8_to_3_4_m()
        {
            PhysXPutt.Run run = PlayPutt(0f, new Vector3(0f, 0f, 2.5f));

            Assert.That(run.Travelled, Is.InRange(2.8f, 3.4f));
            Assert.That(Mathf.Abs(run.End.x), Is.LessThan(0.01f), "straight");
        }

        [Test]
        public void A_putt_that_dies_on_a_physx_green_tilted_5_5_degrees_rolls_back_down()
        {
            PhysXPutt.Run run = PlayPutt(5.5f, new Vector3(0f, 0f, 1.2f), maxSeconds: 8f);

            Assert.That(run.End.z, Is.LessThan(-0.2f), "below where it was putted from");
        }

        [Test]
        public void A_putt_too_fast_for_the_cup_hops_visibly_over_it_on_a_physx_green()
        {
            // A cup (it has no collider: the green runs on under it) 0.8 m ahead, which the putt
            // reaches at about 1.65 m/s, above the 1.44 m/s that drops through the middle.
            float[] settings = GolfBall.DefaultSettings();
            settings[GolfBall.SettingCupRadius] = 0.054f;
            settings[GolfBall.SettingCupZ] = 0.8f;

            PhysXPutt.Run run = PlayPutt(0f, new Vector3(0f, 0f, 2.5f), settings: settings);

            Assert.IsFalse(run.Sunk, "too fast to drop");
            Assert.That(run.HighestHopBetween(0.8f - 0.054f, 0.8f + 0.1f), Is.GreaterThan(0.004f), "hops at least a tenth of the ball over the far rim");
            Assert.That(run.End.z, Is.GreaterThan(0.9f), "and rolls on past the cup");
        }

        /// <summary>Plays a putt on a green tilted uphill along +z.</summary>
        private PhysXPutt.Run PlayPutt(float slopeDegrees, Vector3 velocity, float maxSeconds = 20f, float[] settings = null)
        {
            GameObject green = physx.Add(GameObject.CreatePrimitive(PrimitiveType.Cube));
            green.transform.localScale = new Vector3(2f, 0.1f, 20f);
            green.transform.rotation = Quaternion.Euler(-slopeDegrees, 0f, 0f);
            green.transform.position = -0.05f * green.transform.up;
            green.GetComponent<Collider>().sharedMaterial = MiniGolfPrefabs.LoadSurface("Green");

            Vector3 launch = Quaternion.Euler(-slopeDegrees, 0f, 0f) * velocity;
            return physx.Play(green.transform.up * GolfBall.DefaultBallRadius, launch, maxSeconds, settings);
        }
    }
}
