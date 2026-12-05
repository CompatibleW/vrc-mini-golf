using System.Linq;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Trails (the catalog's trail slot): a trail takes the ball's colour unless its art sets one,
    /// and draws only while the ball rolls here, which is only ever a ball being played out (the
    /// player's own, or another player's replayed within the replay distance, ADR-0008). Each
    /// player can hide other players' trails.
    /// </summary>
    public class TrailTests
    {
        private static readonly Vector3 Viewer = new Vector3(3f, 0f, -2f);

        // ---- Who sees a trail ----------------------------------------------------------------

        [Test]
        public void The_players_own_ball_draws_its_trail_while_it_rolls()
        {
            Assert.IsTrue(GolfBall.ShowsTrail(true, true, true));
            Assert.IsTrue(GolfBall.ShowsTrail(true, false, true), "hiding other players' trails keeps your own");
        }

        [Test]
        public void A_ball_at_rest_draws_no_trail()
        {
            Assert.IsFalse(GolfBall.ShowsTrail(true, true, false));
            Assert.IsFalse(GolfBall.ShowsTrail(false, true, false));
        }

        [Test]
        public void Another_players_replayed_ball_draws_its_trail_unless_the_player_hides_other_players_trails()
        {
            Assert.IsTrue(GolfBall.ShowsTrail(false, true, true));
            Assert.IsFalse(GolfBall.ShowsTrail(false, false, true));
        }

        [Test]
        public void A_ball_beyond_the_replay_distance_is_never_rolled_here_so_draws_no_trail()
        {
            bool rollsHere = GolfBall.PlaysOut(false, Viewer + new Vector3(0f, 0f, 30f), Viewer, 25f);
            Assert.IsFalse(GolfBall.ShowsTrail(false, true, rollsHere));
        }

        // ---- The trail's colour --------------------------------------------------------------

        private static readonly Color Teal = new Color(0.15f, 0.65f, 0.6f, 1f);

        [Test]
        public void A_white_trail_takes_the_balls_colour_and_keeps_its_own_fade()
        {
            Color[] c = GolfBall.TrailColours(new Color(1f, 1f, 1f, 0.8f), new Color(1f, 1f, 1f, 0f), Teal);
            Assert.AreEqual(new Color(0.15f, 0.65f, 0.6f, 0.8f), c[0], "start");
            Assert.AreEqual(new Color(0.15f, 0.65f, 0.6f, 0f), c[1], "end");
        }

        [Test]
        public void A_trail_whose_art_sets_a_colour_keeps_it()
        {
            Color red = new Color(1f, 0.1f, 0.1f, 0.9f), violet = new Color(0.6f, 0.2f, 1f, 0f);
            Color[] c = GolfBall.TrailColours(red, violet, Teal);
            Assert.AreEqual(red, c[0]);
            Assert.AreEqual(violet, c[1]);
        }

        // ---- A ball with a trail -------------------------------------------------------------

        private GameObject root;
        private GolfBall ball;
        private GolfManager manager;
        private GameObject whiteTrail;

        [SetUp]
        public void MakeBall()
        {
            root = new GameObject("Trail test");
            manager = new GameObject("Manager").AddComponent<GolfManager>();
            manager.transform.SetParent(root.transform);
            GolfPlayerKit kit = new GameObject("Kit").AddComponent<GolfPlayerKit>();
            kit.transform.SetParent(root.transform);
            kit.manager = manager;

            GameObject ballObject = new GameObject("Ball");
            ballObject.transform.SetParent(kit.transform);
            ballObject.AddComponent<SphereCollider>().radius = GolfBall.DefaultBallRadius;
            ballObject.AddComponent<Rigidbody>();
            ball = ballObject.AddComponent<GolfBall>();
            ball.kit = kit;

            whiteTrail = new GameObject("White trail");
            whiteTrail.transform.SetParent(root.transform);
            TrailRenderer t = whiteTrail.AddComponent<TrailRenderer>();
            t.startColor = new Color(1f, 1f, 1f, 0.8f);
            t.endColor = new Color(1f, 1f, 1f, 0f);
            t.emitting = false;
        }

        [TearDown]
        public void RemoveBall()
        {
            Object.DestroyImmediate(root);
        }

        private TrailRenderer DrawnTrail()
        {
            return ball.GetComponentInChildren<TrailRenderer>(false);
        }

        [Test]
        public void The_chosen_trail_follows_the_ball_in_the_balls_colour()
        {
            ball.SetTrail(whiteTrail, Teal);
            TrailRenderer t = DrawnTrail();
            Assert.IsNotNull(t, "the trail's art is on the ball");
            // The renderer keeps colours in 8 bits a channel, so they come back a hair off.
            Assert.That(((Vector4)(t.startColor - new Color(0.15f, 0.65f, 0.6f, 0.8f))).magnitude, Is.LessThan(0.01f), "was " + t.startColor);
            Assert.That(((Vector4)(whiteTrail.GetComponent<TrailRenderer>().startColor - new Color(1f, 1f, 1f, 0.8f))).magnitude, Is.LessThan(0.01f),
                "the catalog's art is left as it is");
        }

        [Test]
        public void A_trail_with_its_own_colours_keeps_every_one_of_them()
        {
            GameObject rainbow = GolfCatalogTools.StarterSet
                .Where(s => s.Name == "Rainbow").Select(s => UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(s.ArtPath)).Single();
            int keys = rainbow.GetComponent<TrailRenderer>().colorGradient.colorKeys.Length;
            Assert.That(keys, Is.GreaterThan(2), "the rainbow has its own colours");

            ball.SetTrail(rainbow, Teal);
            Assert.AreEqual(keys, DrawnTrail().colorGradient.colorKeys.Length);
        }

        [Test]
        public void Choosing_No_trail_takes_the_trail_off_the_ball()
        {
            ball.SetTrail(whiteTrail, Teal);
            ball.SetTrail(null, Teal);
            Assert.IsNull(DrawnTrail());
            ball.PlaceCentreAt(Vector3.zero);
            Assert.IsTrue(ball.Strike(new Vector3(2f, 0f, 0f)));
            Assert.IsFalse(ball.IsTrailDrawing());
        }

        [Test]
        public void A_putt_draws_the_trail_until_the_ball_is_back_at_rest()
        {
            ball.SetTrail(whiteTrail, Teal);
            ball.PlaceCentreAt(Vector3.zero);
            Assert.IsFalse(ball.IsTrailDrawing(), "at rest");
            Assert.IsTrue(ball.Strike(new Vector3(2f, 0f, 0f)));
            Assert.IsTrue(ball.IsTrailDrawing(), "rolling");
            ball._ReturnToLastRest();   // a penalty puts it back where the putt was taken from
            Assert.IsFalse(ball.IsTrailDrawing(), "back at rest");
            Assert.AreEqual(0, DrawnTrail().positionCount, "the jump back leaves no streak");
        }

        [Test]
        public void Another_players_replayed_putt_draws_its_trail_and_snapping_to_the_rest_spot_wipes_it()
        {
            ball.SetPuppet(true);
            ball.SetTrail(whiteTrail, Teal);
            ball.PlaceCentreAt(Vector3.zero);
            Assert.IsTrue(ball.Replay(new Vector3(2f, 0f, 0f), 0f));
            Assert.IsTrue(ball.IsTrailDrawing(), "replayed");
            ball.SnapTo(new Vector3(3f, 0f, 0f));
            Assert.IsFalse(ball.IsTrailDrawing(), "at its rest spot");
            Assert.AreEqual(0, DrawnTrail().positionCount);
        }

        [Test]
        public void A_replay_ending_a_hair_from_the_owners_rest_spot_keeps_its_trail_fading_but_a_jump_wipes_it()
        {
            Assert.IsFalse(GolfBall.JumpWipesTrail(Vector3.zero, new Vector3(0.01f, 0f, 0.02f)), "the correction at the end of a replay");
            Assert.IsTrue(GolfBall.JumpWipesTrail(Vector3.zero, new Vector3(0.5f, 0f, 0f)), "a ball that appears at its rest spot");
        }

        [Test]
        public void A_player_who_hides_other_players_trails_sees_only_their_own()
        {
            manager.SetShowOtherTrails(false);
            ball.SetTrail(whiteTrail, Teal);
            ball.PlaceCentreAt(Vector3.zero);

            ball.SetPuppet(true);
            Assert.IsTrue(ball.Replay(new Vector3(2f, 0f, 0f), 0f));
            Assert.IsFalse(ball.IsTrailDrawing(), "another player's ball");

            ball.SetPuppet(false);
            ball.PlaceCentreAt(Vector3.zero);
            Assert.IsTrue(ball.Strike(new Vector3(2f, 0f, 0f)));
            Assert.IsTrue(ball.IsTrailDrawing(), "their own ball");
        }

        // ---- The trail allowance (1 draw call and 200 triangles per kit) ------------------------

        [Test]
        public void A_trail_draws_two_triangles_per_point_it_keeps()
        {
            // 0.5 s at 72 frames a second: 36 new points and the one it started from, 36 segments.
            Assert.AreEqual(72, CosmeticBudget.TrailTriangles(0.5f, 0.01f, 0, 0));
            // Points only every 0.5 m: even the fastest ball (16 m/s) gains just 32 a second.
            Assert.AreEqual(32, CosmeticBudget.TrailTriangles(0.5f, 0.5f, 0, 0));
            Assert.AreEqual(72 + 35 * 2 + 2 * 3, CosmeticBudget.TrailTriangles(0.5f, 0.01f, 2, 3), "rounded corners and caps cost more");
        }

        [Test]
        public void There_are_three_starter_trails_each_within_the_trail_allowance()
        {
            var trails = GolfCatalogTools.StarterSet.Where(s => s.Slot == GolfCatalog.SlotTrail).ToList();
            Assert.AreEqual(3, trails.Count, "No trail plus three");
            foreach (var s in trails)
            {
                GameObject art = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(s.ArtPath);
                Assert.IsNotNull(art, s.Name + "'s art");
                Assert.IsNotNull(art.GetComponentInChildren<TrailRenderer>(true), s.Name + " is a trail");
                Assert.AreEqual(CosmeticBudget.TrailAllowanceDrawCalls, CosmeticBudget.DrawCalls(art), s.Name + ": draw calls");
                Assert.That(CosmeticBudget.MostTriangles(art), Is.LessThanOrEqualTo(CosmeticBudget.TrailAllowanceTriangles), s.Name + ": triangles");
                Assert.IsFalse(art.GetComponentInChildren<TrailRenderer>(true).emitting, s.Name + " draws only once the ball rolls");
            }
        }

        [Test]
        public void A_hidden_ball_draws_no_trail()
        {
            ball.SetTrail(whiteTrail, Teal);
            ball.PlaceCentreAt(Vector3.zero);
            ball.Strike(new Vector3(2f, 0f, 0f));
            ball._Hide();
            Assert.IsFalse(ball.IsTrailDrawing());
        }
    }
}
