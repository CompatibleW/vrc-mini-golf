using System.Linq;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The cup looks like a real hole in whatever green is under it (#76): the Hole prefab's Cup
    /// Hole is a disc over the cup's opening whose shader draws the inside of a regulation cup
    /// (traced per pixel, so it has depth from every angle and in each eye). It never cuts the
    /// green's mesh, has no collider, uses no lights, and costs the hole one draw call.
    /// </summary>
    public class CupHoleArtTests
    {
        private const long CupHoleId = 6781196281331986227L;

        private static GolfHole Prefab() => MiniGolfPrefabs.Load(MiniGolfPrefabs.Hole).GetComponent<GolfHole>();

        private static MeshRenderer CupHole(GolfHole hole) =>
            hole.cup.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == MiniGolfPrefabs.CupHole);

        [TearDown]
        public void EmptyScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test]
        public void The_cup_hole_keeps_its_object_id()
        {
            // Frozen for 1.x (ADR 0009): a world's overrides on it must still find it.
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(CupHole(Prefab()).gameObject, out string _, out long id);
            Assert.AreEqual(CupHoleId, id);
        }

        [Test]
        public void The_cup_hole_draws_in_one_opaque_pass_on_its_own_material()
        {
            // One material counts one draw call in the budget only if it draws in one pass.
            Material cup = CupHole(Prefab()).sharedMaterial;
            Assert.AreEqual(MiniGolfPrefabs.LoadMaterial(MiniGolfPrefabs.CupHole), cup, "the package's Cup Hole material");
            Assert.IsFalse(ShaderUtil.ShaderHasError(cup.shader), "its shader compiles");
            Assert.AreEqual(1, cup.passCount, "one pass");
            Assert.That(cup.renderQueue, Is.LessThanOrEqualTo((int)RenderQueue.GeometryLast), "opaque");
        }

        [Test]
        public void The_cup_hole_draws_a_regulation_cup_as_wide_as_the_holes_cup_and_as_deep_as_a_sunk_ball_drops()
        {
            Material cup = CupHole(Prefab()).sharedMaterial;
            Assert.AreEqual(Prefab().cupRadius, cup.GetFloat("_Radius"), 1e-6f, "the cup's radius");
            Assert.AreEqual(GolfHole.CupDepth, cup.GetFloat("_Depth"), 1e-6f, "the depth a sunk ball drops to");
        }

        [Test]
        public void The_cup_hole_covers_the_opening_just_over_the_green()
        {
            GolfHole hole = ((GameObject)PrefabUtility.InstantiatePrefab(Prefab().gameObject)).GetComponent<GolfHole>();
            Bounds art = CupHole(hole).bounds;
            Vector3 cup = hole.cup.position;

            Assert.AreEqual(2f * hole.cupRadius, art.size.x, 0.002f, "as wide as the cup");
            Assert.AreEqual(2f * hole.cupRadius, art.size.z, 0.002f, "as wide as the cup");
            Assert.AreEqual(cup.x, art.center.x, 1e-4f);
            Assert.AreEqual(cup.z, art.center.z, 1e-4f);
            Assert.That(art.min.y - cup.y, Is.InRange(0.0005f, 0.003f), "just over the green, so the green never shows through");
            Assert.That(art.size.y, Is.LessThan(0.001f), "flat: the depth is drawn, not modelled");
        }

        [Test]
        public void The_cup_hole_is_still_art_with_no_collider_and_no_shadow()
        {
            MeshRenderer art = CupHole(Prefab());
            Assert.IsTrue(GameObjectUtility.AreStaticEditorFlagsSet(art.gameObject, StaticEditorFlags.BatchingStatic), "batches with the other cups");
            Assert.AreEqual(ShadowCastingMode.Off, art.shadowCastingMode, "a hole casts no shadow");
            Assert.IsNull(art.GetComponent<Collider>(), "the cup is a rule, never a collider");
        }

        [Test]
        public void A_hole_brings_no_lights()
        {
            CollectionAssert.IsEmpty(Prefab().GetComponentsInChildren<Light>(true));
        }
    }
}
