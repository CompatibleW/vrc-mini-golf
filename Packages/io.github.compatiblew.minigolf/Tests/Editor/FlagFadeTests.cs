using System.Linq;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The flag fades out on a player's own screen while their own ball is near the cup (#74), so
    /// it doesn't block the last putt, and fades back in when the ball leaves, the hole is finished
    /// or the round ends. Nothing is synced: each player's flags follow only their own ball.
    /// </summary>
    public class FlagFadeTests
    {
        private static readonly Vector3 Cup = new Vector3(2f, 0.5f, 7f);
        private const float Distance = 1.5f;

        // ---- The rule --------------------------------------------------------------------------

        [Test]
        public void A_ball_within_the_hide_distance_of_the_cup_hides_the_flag()
        {
            Assert.IsTrue(GolfHole.HidesFlag(Cup + new Vector3(0.6f, 0.02f, -0.8f), Cup, Distance, false));
            Assert.IsTrue(GolfHole.HidesFlag(Cup, Cup, Distance, false), "right over the cup");
        }

        [Test]
        public void A_ball_beyond_the_hide_distance_leaves_the_flag()
        {
            Assert.IsFalse(GolfHole.HidesFlag(Cup + new Vector3(1.2f, 0f, -1.2f), Cup, Distance, false));   // 1.7 m away
        }

        [Test]
        public void A_ball_exactly_at_the_hide_distance_hides_the_flag()
        {
            Assert.IsTrue(GolfHole.HidesFlag(Cup + new Vector3(0.9f, 0f, 1.2f), Cup, Distance, false));     // 1.5 m away
        }

        [Test]
        public void Height_counts_toward_the_distance()
        {
            // 1 m across and 1.2 m up (a ledge over the cup) is 1.56 m away.
            Assert.IsFalse(GolfHole.HidesFlag(Cup + new Vector3(1f, 1.2f, 0f), Cup, Distance, false));
        }

        [Test]
        public void A_hide_distance_of_zero_never_hides_the_flag()
        {
            Assert.IsFalse(GolfHole.HidesFlag(Cup, Cup, 0f, false));
            Assert.IsFalse(GolfHole.HidesFlag(Cup, Cup, -1f, false), "a negative distance reads as zero");
        }

        [Test]
        public void A_finished_hole_shows_its_flag_wherever_the_ball_is()
        {
            Assert.IsFalse(GolfHole.HidesFlag(Cup + new Vector3(0.3f, 0f, 0f), Cup, Distance, true));
        }

        // ---- A hole's flag fading --------------------------------------------------------------

        private GameObject root;
        private GolfHole hole;
        private Material art, fade;
        private Renderer pole, cloth;

        [SetUp]
        public void MakeHole()
        {
            root = new GameObject("Flag test");
            hole = NewHole("Hole", Vector3.zero);
            art = new Material(Shader.Find("Standard"));
            fade = new Material(Shader.Find("Sprites/Default"));
            hole.flagFadeMaterial = fade;
            pole = Part(PrimitiveType.Cylinder, "Flag Pole", hole.flag.transform, art);
            cloth = Part(PrimitiveType.Cube, "Flag Cloth", hole.flag.transform, art);
        }

        [TearDown]
        public void RemoveHole()
        {
            if (root != null) Object.DestroyImmediate(root);   // a test that opens a new scene has already removed it
        }

        /// <summary>A hole with a cup and an empty flag object under it.</summary>
        private GolfHole NewHole(string name, Vector3 cupAt)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform);
            GolfHole h = go.AddComponent<GolfHole>();
            h.cup = new GameObject("Cup").transform;
            h.cup.SetParent(go.transform);
            h.cup.position = cupAt;
            h.flag = new GameObject("Flag");
            h.flag.transform.SetParent(h.cup, false);
            return h;
        }

        private static Renderer Part(PrimitiveType type, string name, Transform parent, params Material[] materials)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterials = materials;
            return r;
        }

        private static void AssertDrawnWith(Renderer r, params Material[] materials)
        {
            Assert.IsTrue(r.enabled, r.name + " shows");
            CollectionAssert.AreEqual(materials, r.sharedMaterials, r.name + "'s materials");
        }

        [Test]
        public void Hiding_the_flag_fades_it_out_then_switches_its_art_off()
        {
            hole.SetFlagShown(false);
            Assert.IsTrue(hole.IsFlagHidden());

            hole.StepFlagFade(GolfHole.FlagFadeSeconds / 2f);
            AssertDrawnWith(pole, fade);
            AssertDrawnWith(cloth, fade);

            hole.StepFlagFade(GolfHole.FlagFadeSeconds);
            Assert.IsFalse(pole.enabled, "pole hidden");
            Assert.IsFalse(cloth.enabled, "cloth hidden");
            CollectionAssert.AreEqual(new[] { art }, pole.sharedMaterials, "keeps its own material for when it shows again");
        }

        [Test]
        public void Showing_the_flag_again_fades_it_back_in_with_its_own_materials()
        {
            hole.SetFlagShown(false);
            hole.StepFlagFade(GolfHole.FlagFadeSeconds);

            hole.SetFlagShown(true);
            Assert.IsFalse(hole.IsFlagHidden());
            hole.StepFlagFade(GolfHole.FlagFadeSeconds / 2f);
            AssertDrawnWith(cloth, fade);

            hole.StepFlagFade(GolfHole.FlagFadeSeconds);
            AssertDrawnWith(pole, art);
            AssertDrawnWith(cloth, art);
        }

        [Test]
        public void A_fade_turned_round_halfway_comes_back_from_where_it_was()
        {
            hole.SetFlagShown(false);
            hole.StepFlagFade(GolfHole.FlagFadeSeconds * 0.25f);
            hole.SetFlagShown(true);

            hole.StepFlagFade(GolfHole.FlagFadeSeconds * 0.3f);
            AssertDrawnWith(pole, art);
        }

        [Test]
        public void Replaced_flag_art_hides_whatever_it_is()
        {
            Material banner = new Material(Shader.Find("Standard")), trim = new Material(Shader.Find("Standard"));
            Object.DestroyImmediate(pole.gameObject);
            Object.DestroyImmediate(cloth.gameObject);
            Transform mount = new GameObject("Mount").transform;
            mount.SetParent(hole.flag.transform, false);
            Renderer custom = Part(PrimitiveType.Quad, "Banner", mount, banner, trim);

            hole.SetFlagShown(false);
            hole.StepFlagFade(GolfHole.FlagFadeSeconds);
            Assert.IsFalse(custom.enabled);

            hole.SetFlagShown(true);
            hole.StepFlagFade(GolfHole.FlagFadeSeconds);
            AssertDrawnWith(custom, banner, trim);
        }

        [Test]
        public void Without_a_fade_material_the_flag_hides_and_shows_at_once()
        {
            hole.flagFadeMaterial = null;

            hole.SetFlagShown(false);
            Assert.IsFalse(pole.enabled);

            hole.SetFlagShown(true);
            AssertDrawnWith(pole, art);
        }

        [Test]
        public void A_hole_without_a_flag_has_nothing_to_hide()
        {
            GolfHole bare = NewHole("Bare", Vector3.zero);
            bare.flag = null;

            bare.SetFlagShown(false);
            bare.StepFlagFade(GolfHole.FlagFadeSeconds);
            Assert.IsFalse(bare.IsFlagHidden());
        }

        // ---- The local player's ball ------------------------------------------------------------

        [Test]
        public void The_world_flag_hide_distance_is_1_5_m_by_default()
        {
            var go = new GameObject("Manager");
            go.transform.SetParent(root.transform);
            Assert.AreEqual(1.5f, go.AddComponent<GolfManager>().flagHideDistance);
        }

        private GolfManager manager;

        /// <summary>A player's ball on the test hole (its kit linked to a manager), at rest here.</summary>
        private GolfBall BallAt(Vector3 centre, bool ownBall = true)
        {
            if (manager == null)
            {
                manager = new GameObject("Manager").AddComponent<GolfManager>();
                manager.transform.SetParent(root.transform);
            }
            GolfPlayerKit kit = new GameObject("Kit").AddComponent<GolfPlayerKit>();
            kit.transform.SetParent(root.transform);
            kit.manager = manager;
            GameObject ballObject = new GameObject("Ball");
            ballObject.transform.SetParent(kit.transform);
            ballObject.AddComponent<SphereCollider>().radius = GolfBall.DefaultBallRadius;
            ballObject.AddComponent<Rigidbody>();
            GolfBall ball = ballObject.AddComponent<GolfBall>();
            ball.kit = kit;
            ball.SetPuppet(!ownBall);
            ball.SetHole(hole);
            ball.PlaceCentreAt(centre);
            return ball;
        }

        private static readonly Vector3 NearCup = new Vector3(0.5f, 0.02f, -0.6f);
        private static readonly Vector3 FarFromCup = new Vector3(0f, 0.02f, -4f);

        [Test]
        public void Your_ball_coming_to_rest_near_the_cup_hides_the_flag_and_leaving_shows_it()
        {
            GolfBall ball = BallAt(FarFromCup);
            Assert.IsFalse(hole.IsFlagHidden(), "far from the cup");

            ball.PlaceCentreAt(NearCup);
            Assert.IsTrue(hole.IsFlagHidden(), "near the cup");

            ball.PlaceCentreAt(FarFromCup);   // e.g. a penalty puts it back where it was putted from
            Assert.IsFalse(hole.IsFlagHidden(), "back out of range");
        }

        [Test]
        public void Another_players_ball_near_the_cup_leaves_your_flag()
        {
            BallAt(NearCup, false);
            Assert.IsFalse(hole.IsFlagHidden());
        }

        [Test]
        public void A_world_with_a_hide_distance_of_zero_never_hides_the_flag()
        {
            GolfBall ball = BallAt(FarFromCup);
            manager.flagHideDistance = 0f;

            ball.PlaceCentreAt(Vector3.up * GolfBall.DefaultBallRadius);
            Assert.IsFalse(hole.IsFlagHidden());
        }

        [Test]
        public void The_flag_shows_again_when_the_hole_is_finished()
        {
            GolfBall ball = BallAt(NearCup);

            ball._HoleFinished();   // e.g. the max-stroke cap, with the ball still beside the cup
            Assert.IsFalse(hole.IsFlagHidden());
        }

        [Test]
        public void The_flag_shows_again_when_the_ball_drops_into_the_cup()
        {
            GolfBall ball = BallAt(NearCup);

            ball._ForceSink();
            Assert.IsFalse(hole.IsFlagHidden());
        }

        [Test]
        public void The_flag_shows_again_when_the_round_ends_or_is_abandoned()
        {
            GolfBall ball = BallAt(NearCup);

            ball._Hide();
            Assert.IsFalse(hole.IsFlagHidden());
        }

        [Test]
        public void Moving_on_to_the_next_hole_shows_the_last_ones_flag_and_watches_the_new_one()
        {
            GolfHole next = NewHole("Next hole", new Vector3(10f, 0f, 0f));
            GolfBall ball = BallAt(NearCup);

            ball.PlaceOnSurface(new Vector3(10f, 0f, -1f), next);   // its tee, 1 m from its cup
            Assert.IsFalse(hole.IsFlagHidden(), "the finished hole's flag");
            Assert.IsTrue(next.IsFlagHidden(), "the new hole's flag, with the tee this close to the cup");
        }

        // ---- The Hole prefab ---------------------------------------------------------------------

        [Test]
        public void The_hole_prefabs_flag_holds_its_pole_and_cloth_and_fades_through_a_see_through_material()
        {
            GolfHole prefab = MiniGolfPrefabs.Load(MiniGolfPrefabs.Hole).GetComponent<GolfHole>();

            Assert.IsNotNull(prefab.flag);
            Assert.IsTrue(prefab.flag.transform.IsChildOf(prefab.cup), "on the cup");
            CollectionAssert.AreEquivalent(new[] { "Flag Pole", "Flag Cloth" },
                prefab.flag.GetComponentsInChildren<Renderer>(true).Select(r => r.name));
            CollectionAssert.IsEmpty(prefab.cup.GetComponentsInChildren<Renderer>(true)
                .Where(r => !r.transform.IsChildOf(prefab.flag.transform)).Select(r => r.name).Where(n => n != "Cup Hole"),
                "nothing else on the cup but the hole in the green");
            Assert.IsNotNull(prefab.flagFadeMaterial);
            Assert.That(prefab.flagFadeMaterial.renderQueue, Is.GreaterThanOrEqualTo((int)UnityEngine.Rendering.RenderQueue.Transparent), "see-through");
        }

        [Test]
        public void The_flags_pole_and_cloth_keep_their_object_ids()
        {
            // Frozen for 1.x (ADR 0009): a world's overrides on them must still find them.
            GolfHole prefab = MiniGolfPrefabs.Load(MiniGolfPrefabs.Hole).GetComponent<GolfHole>();
            var ids = prefab.flag.GetComponentsInChildren<Renderer>(true).Select(r =>
            {
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(r.gameObject, out string _, out long id);
                return id;
            });
            CollectionAssert.AreEquivalent(new[] { 6728793678799677995L, 5169669493496734389L }, ids);
        }

        [Test]
        public void Add_Hole_adds_a_hole_whose_flag_fades()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            try
            {
                GolfCourse course = MiniGolfInstaller.AddToScene();
                GolfHole added = GolfHoleTools.AddHole(course, new Vector3(30f, 0f, 0f));

                Assert.IsNotNull(added.flag);
                Assert.IsTrue(added.flag.transform.IsChildOf(added.cup));
                Assert.IsNotNull(added.flagFadeMaterial);
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }
}
