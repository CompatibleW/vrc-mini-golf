using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UdonSharp;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Idle kits do no per-frame work (the spec's performance budget: 80 idle kits in 0.1 ms).
    /// Udon calls a behaviour every frame only if it has a per-frame event and is enabled, so the
    /// kit, putter, scoreboard and panels have none (they run on events and timers), and the ball
    /// switches itself off whenever it isn't rolling or dropping into the cup.
    /// </summary>
    public class IdleKitTests
    {
        private static readonly string[] PerFrameEvents = { "Update", "LateUpdate", "FixedUpdate", "PostLateUpdate" };

        /// <summary>Behaviours allowed a per-frame event, and why it costs nothing when idle.</summary>
        private static readonly Dictionary<string, string> PerFrameAllowed = new Dictionary<string, string>
        {
            { "GolfBall", "switches itself off unless it is rolling or dropping into the cup (NeedsTick)" },
            { "GolfMovingPiece", "a piece of the course, not of a kit: it turns on the server clock whoever plays" },
        };

        [Test]
        public void Only_the_ball_and_moving_pieces_have_per_frame_events()
        {
            List<string> offenders = new List<string>();
            foreach (System.Type type in typeof(GolfPlayerKit).Assembly.GetTypes())
            {
                if (!typeof(UdonSharpBehaviour).IsAssignableFrom(type) || PerFrameAllowed.ContainsKey(type.Name)) continue;
                foreach (string name in PerFrameEvents)
                {
                    MethodInfo m = type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                    if (m != null) offenders.Add(type.Name + "." + name);
                }
            }
            Assert.IsEmpty(offenders, "Udon calls these every frame for every kit, idle or not. Run the work on an event or a timer instead: " + string.Join(", ", offenders));
        }

        [Test]
        public void A_ball_needs_a_tick_only_while_rolling_or_dropping_into_the_cup()
        {
            Assert.IsFalse(GolfBall.NeedsTick(false, false, false, 0f), "hidden");
            Assert.IsFalse(GolfBall.NeedsTick(true, false, false, 0f), "at rest");
            Assert.IsTrue(GolfBall.NeedsTick(true, true, false, 0f), "rolling");
            Assert.IsTrue(GolfBall.NeedsTick(true, false, true, 0f), "just sunk: dropping into the cup");
            Assert.IsFalse(GolfBall.NeedsTick(true, false, true, 10f), "sunk, and down in the cup");
        }

        // ---- The ball switches itself off ----------------------------------

        private GameObject ballObject;
        private GolfBall ball;

        [SetUp]
        public void MakeBall()
        {
            ballObject = new GameObject("Ball");
            ballObject.AddComponent<SphereCollider>().radius = GolfBall.DefaultBallRadius;
            ballObject.AddComponent<Rigidbody>();
            ball = ballObject.AddComponent<GolfBall>();
        }

        [TearDown]
        public void RemoveBall()
        {
            Object.DestroyImmediate(ballObject);
        }

        [Test]
        public void A_hidden_ball_is_switched_off()
        {
            ball._Hide();
            Assert.IsFalse(ball.enabled);
        }

        [Test]
        public void A_ball_waiting_at_rest_is_switched_off()
        {
            ball.PlaceCentreAt(new Vector3(1f, 0f, 2f));
            Assert.IsFalse(ball.enabled);
        }

        [Test]
        public void A_putt_switches_the_ball_on_until_it_is_back_at_rest()
        {
            ball.PlaceCentreAt(Vector3.zero);
            Assert.IsTrue(ball.Strike(new Vector3(2f, 0f, 0f)));
            Assert.IsTrue(ball.enabled, "rolling");
            ball._ReturnToLastRest();   // a penalty puts it back where the putt was taken from
            Assert.IsFalse(ball.enabled, "back at rest");
        }

        [Test]
        public void A_replayed_putt_switches_the_ball_on()
        {
            ball.PlaceCentreAt(Vector3.zero);
            ball.SetPuppet(true);
            Assert.IsTrue(ball.Replay(new Vector3(2f, 0f, 0f), 0.1f));
            Assert.IsTrue(ball.enabled);
        }

        [Test]
        public void A_ball_snapped_to_its_rest_spot_is_switched_off()
        {
            ball.PlaceCentreAt(Vector3.zero);
            ball.SetPuppet(true);
            ball.Replay(new Vector3(2f, 0f, 0f), 0f);
            ball.SnapTo(new Vector3(3f, 0f, 0f));
            Assert.IsFalse(ball.enabled);
        }

        [Test]
        public void A_ball_sinking_into_the_cup_is_switched_on_for_the_drop()
        {
            GameObject holeObject = new GameObject("Hole");
            holeObject.transform.SetParent(ballObject.transform);
            GolfHole hole = holeObject.AddComponent<GolfHole>();
            hole.cup = holeObject.transform;
            ball.PlaceOnSurface(Vector3.zero, hole);
            ball._ForceSink();
            Assert.IsTrue(ball.enabled);
        }

        // ---- The kit's status label ----------------------------------------

        private const int Max = 10;

        private static int[] Step(int[] round, int roundEvent)
        {
            return GolfPlayerKit.StepRound(round, roundEvent, Max, true);
        }

        [Test]
        public void An_idle_kit_shows_no_status_label_to_follow_its_ball()
        {
            int[] started = Step(GolfPlayerKit.NewRound(2), GolfPlayerKit.EventStartRound);
            Assert.IsFalse(GolfPlayerKit.ShowsStatus(new int[0], true), "no round yet");
            Assert.IsFalse(GolfPlayerKit.ShowsStatus(GolfPlayerKit.NewRound(2), true), "a round not started");
            Assert.IsFalse(GolfPlayerKit.ShowsStatus(Step(started, GolfPlayerKit.EventAbandon), true), "abandoned");
            Assert.IsFalse(GolfPlayerKit.ShowsStatus(Step(started, GolfPlayerKit.EventEndRound), true), "finished");
            Assert.IsFalse(GolfPlayerKit.ShowsStatus(started, false), "on no course");
            Assert.IsTrue(GolfPlayerKit.ShowsStatus(started, true), "a hole being played");
            Assert.IsTrue(GolfPlayerKit.ShowsStatus(Step(Step(started, GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink), true), "a hole just finished");
        }
    }
}
