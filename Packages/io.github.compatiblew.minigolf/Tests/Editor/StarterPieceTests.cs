using System.Collections.Generic;
using System.Linq;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Pieces = Compatible.MiniGolf.Editor.MiniGolfPrefabs.Pieces;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The shipped surfaces and starter pieces, as a creator gets them: on the 1 m grid with
    /// pivots at join centres, measured as the spec says, one green collider each, static, with
    /// lightmap UVs and the three shared materials.
    /// </summary>
    public class StarterPieceTests
    {
        private const float GreenTop = 0.05f;
        private static readonly string[] Surfaces = { "Green", "Wall", "Bumper" };

        /// <summary>Each piece's joins: the centre of the join on the piece's base, and the way out of the piece.</summary>
        private static readonly Dictionary<string, (Vector3 centre, Vector3 outward)[]> Joins = new Dictionary<string, (Vector3, Vector3)[]>
        {
            { Pieces.Straight1, new[] { (Vector3.zero, Vector3.back), (new Vector3(0f, 0f, 1f), Vector3.forward) } },
            { Pieces.Straight2, new[] { (Vector3.zero, Vector3.back), (new Vector3(0f, 0f, 2f), Vector3.forward) } },
            { Pieces.Corner, new[] { (Vector3.zero, Vector3.back), (new Vector3(0.5f, 0f, 0.5f), Vector3.right) } },
            { Pieces.End, new[] { (Vector3.zero, Vector3.back) } },
            { Pieces.Ramp, new[] { (Vector3.zero, Vector3.back), (new Vector3(0f, 0.5f, 2f), Vector3.forward) } },
            { Pieces.Hump, new[] { (Vector3.zero, Vector3.back), (new Vector3(0f, 0f, 2f), Vector3.forward) } },
            { Pieces.OpenSquare, new[] { (Vector3.zero, Vector3.back), (new Vector3(0f, 0f, 2f), Vector3.forward), (new Vector3(-1f, 0f, 1f), Vector3.left), (new Vector3(1f, 0f, 1f), Vector3.right) } },
            { Pieces.BumperPost, new (Vector3, Vector3)[0] },
            { Pieces.BankWedge, new (Vector3, Vector3)[0] },
        };

        [SetUp]
        public void EmptyScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [TearDown]
        public void ClearScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        private static GameObject Place(string piece)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(MiniGolfPrefabs.LoadPiece(piece));
            Physics.SyncTransforms();
            return go;
        }

        private static RaycastHit Down(Vector3 from)
        {
            Assert.IsTrue(Physics.Raycast(from + Vector3.up, Vector3.down, out RaycastHit hit, 2f), "something below " + from);
            return hit;
        }

        public static IEnumerable<string> AllPieces => Pieces.All;

        [Test]
        public void The_Green_Wall_and_Bumper_surfaces_ship_as_named_assets()
        {
            foreach (string name in Surfaces)
            {
                PhysicMaterial surface = MiniGolfPrefabs.LoadSurface(name);
                Assert.IsNotNull(surface, name);
                Assert.AreEqual(name, surface.name);
            }
            Assert.That(MiniGolfPrefabs.LoadSurface("Bumper").bounciness, Is.GreaterThan(MiniGolfPrefabs.LoadSurface("Wall").bounciness), "rubber bounces more than wood");
            Assert.AreEqual(0f, MiniGolfPrefabs.LoadSurface("Green").bounciness);
        }

        [Test]
        public void Every_starter_piece_ships()
        {
            CollectionAssert.AreEquivalent(new[] { "Straight 1 m", "Straight 2 m", "Corner", "End", "Ramp", "Hump", "Open Square", "Bumper Post", "Bank Wedge" }, Pieces.All);
            foreach (string piece in Pieces.All) Assert.IsNotNull(MiniGolfPrefabs.LoadPiece(piece), piece);
        }

        /// <summary>
        /// Every join sits on the grid, the first at the pivot, and the green there is flush: 5 cm
        /// above the base, level, and ending at the join. A join centre is the middle of a 1 m
        /// cell's side, so after a corner it lies half a metre off the 1 m lines.
        /// </summary>
        [TestCaseSource(nameof(AllPieces))]
        public void Joins_are_on_the_grid_with_the_pivot_at_the_first_and_the_green_flush_there(string piece)
        {
            Place(piece);
            (Vector3 centre, Vector3 outward)[] joins = Joins[piece];
            if (joins.Length > 0) Assert.AreEqual(Vector3.zero, joins[0].centre, "pivot at the centre of the first join");
            foreach ((Vector3 centre, Vector3 outward) in joins)
            {
                Assert.AreEqual(0f, Mathf.Repeat(centre.x, 0.5f), 1e-5f, "on the grid");
                Assert.AreEqual(0f, Mathf.Repeat(centre.z, 0.5f), 1e-5f, "on the grid");
                Assert.AreEqual(0f, Mathf.Repeat(centre.y, 0.5f), 1e-5f, "heights change in 0.5 m steps");
                Vector3 beyond = centre + outward * 0.08f;   // past any gate wall closing the join
                if (Physics.Raycast(beyond + Vector3.up, Vector3.down, out RaycastHit past, 2f))
                    Assert.That(past.point.y, Is.LessThan(centre.y + GreenTop - 0.001f), "the green ends at " + centre);
                Vector3 across = Vector3.Cross(Vector3.up, outward);
                foreach (float side in new[] { -0.45f, 0f, 0.45f })
                {
                    RaycastHit hit = Down(centre - outward * 0.002f + across * side);
                    Assert.AreEqual(centre.y + GreenTop, hit.point.y, 0.0002f, "flush with its neighbour at " + centre);
                    // The ramp's curved foot starts in 1° steps, so its first is half a degree.
                    Assert.That(Vector3.Angle(hit.normal, Vector3.up), Is.LessThan(1f), "level at " + centre);
                }
            }
        }

        [Test]
        public void A_straight_is_1_m_wide_inside_walls_12_cm_high_and_6_cm_thick()
        {
            Place(Pieces.Straight1);
            var middle = new Vector3(0f, GreenTop + 0.06f, 0.5f);
            foreach (Vector3 side in new[] { Vector3.left, Vector3.right })
            {
                Assert.IsTrue(Physics.Raycast(middle, side, out RaycastHit inner, 2f));
                Assert.AreEqual(0.5f, inner.distance, 0.0005f, "inside face");
                Assert.IsTrue(Physics.Raycast(middle + side * 1.5f, -side, out RaycastHit outer, 2f));
                Assert.AreEqual(0.56f, Mathf.Abs(outer.point.x), 0.0005f, "outside face");
                Assert.AreEqual(GreenTop + 0.12f, Down(middle + side * 0.53f).point.y, 0.0005f, "top");
            }
        }

        [TestCaseSource(nameof(AllPieces))]
        public void A_piece_has_one_green_collider_and_a_surface_on_every_collider(string piece)
        {
            GameObject go = Place(piece);
            Collider[] colliders = go.GetComponentsInChildren<Collider>(true);
            CollectionAssert.IsNotEmpty(colliders);
            foreach (Collider c in colliders)
            {
                Assert.IsFalse(c.isTrigger, c.name);
                Assert.IsNotNull(c.sharedMaterial, c.name + " has a surface");
                CollectionAssert.Contains(Surfaces.Select(MiniGolfPrefabs.LoadSurface).ToArray(), c.sharedMaterial, c.name + " uses a shipped surface");
            }
            Collider[] greens = colliders.Where(c => c.sharedMaterial == MiniGolfPrefabs.LoadSurface("Green")).ToArray();
            bool isObstacle = piece == Pieces.BumperPost || piece == Pieces.BankWedge;
            Assert.AreEqual(isObstacle ? 0 : 1, greens.Length, "green colliders");
            if (!isObstacle) Assert.IsInstanceOf<MeshCollider>(greens[0], "one smooth mesh");
        }

        [TestCaseSource(nameof(AllPieces))]
        public void A_piece_is_static_and_drawn_with_the_three_shared_materials_and_lightmap_UVs(string piece)
        {
            GameObject go = Place(piece);
            Material[] shared = Surfaces.Select(MiniGolfPrefabs.LoadMaterial).ToArray();
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                StaticEditorFlags flags = GameObjectUtility.GetStaticEditorFlags(t.gameObject);
                Assert.IsTrue(flags.HasFlag(StaticEditorFlags.BatchingStatic) && flags.HasFlag(StaticEditorFlags.ContributeGI), t.name + " is static");
            }
            foreach (MeshRenderer r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                foreach (Material m in r.sharedMaterials) CollectionAssert.Contains(shared, m, r.name + " uses a shared material");
                Mesh mesh = r.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(mesh.vertexCount, mesh.uv2.Length, r.name + " has lightmap UVs");
            }
        }

        [Test]
        public void The_three_materials_are_mobile_safe_with_no_textures()
        {
            foreach (string name in Surfaces)
            {
                Material m = MiniGolfPrefabs.LoadMaterial(name);
                Assert.AreEqual("VRChat/Mobile/Standard Lite", m.shader.name, name);
                foreach (string texture in m.GetTexturePropertyNames()) Assert.IsNull(m.GetTexture(texture), name + "." + texture);
            }
        }

        [Test]
        public void The_open_square_opens_front_and_back_with_gates_on_its_sides()
        {
            GameObject square = Place(Pieces.OpenSquare);
            string[] closed = square.GetComponentsInChildren<Transform>(false).Select(t => t.name).Where(n => n.StartsWith("Gate")).ToArray();
            CollectionAssert.AreEquivalent(new[] { "Gate Left", "Gate Right" }, closed);
            CollectionAssert.IsSubsetOf(new[] { "Gate Back", "Gate Front" }, square.GetComponentsInChildren<Transform>(true).Select(t => t.name));
        }

        [Test]
        public void The_hump_is_too_steep_to_rest_on_at_its_crest()
        {
            Place(Pieces.Hump);
            float steepest = 0f, crestSlope = 90f;
            for (float z = 0.3f; z < 1.7f; z += 0.002f)
            {
                RaycastHit hit = Down(new Vector3(0f, 0.2f, z));
                float slope = Vector3.Angle(hit.normal, Vector3.up);
                steepest = Mathf.Max(steepest, slope);
                if (Mathf.Abs(z - 1f) < 0.1f) crestSlope = Mathf.Min(crestSlope, slope);
            }
            Assert.That(crestSlope, Is.GreaterThan(7f), "no resting on the crest, even on a slow green");
            Assert.That(steepest, Is.GreaterThan(5f));
        }

        [Test]
        public void The_ramp_is_2_m_long_and_rises_half_a_metre()
        {
            Place(Pieces.Ramp);
            Assert.AreEqual(GreenTop, Down(new Vector3(0f, 0f, 0.001f)).point.y, 0.0005f);
            Assert.AreEqual(0.5f + GreenTop, Down(new Vector3(0f, 0.5f, 1.999f)).point.y, 0.0005f);
            float steepest = 0f;
            for (float z = 0f; z < 2f; z += 0.01f) steepest = Mathf.Max(steepest, Vector3.Angle(Down(new Vector3(0f, 0.6f, z)).normal, Vector3.up));
            Assert.That(steepest, Is.InRange(14f, 20f));
        }

        [Test]
        public void Every_piece_stays_light()
        {
            var counts = new List<string>();
            foreach (string piece in Pieces.All)
            {
                int triangles = MiniGolfPrefabs.LoadPiece(piece).GetComponentsInChildren<MeshFilter>(true).Sum(f => f.sharedMesh.triangles.Length / 3);
                counts.Add(piece + " " + triangles);
                Assert.That(triangles, Is.LessThanOrEqualTo(400), piece);
            }
            TestContext.WriteLine("Triangles: " + string.Join(", ", counts));
        }
    }
}
