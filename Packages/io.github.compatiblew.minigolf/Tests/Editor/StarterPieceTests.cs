using System.Collections.Generic;
using System.Linq;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UdonSharp;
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
            { Pieces.Windmill, new[] { (Vector3.zero, Vector3.back), (new Vector3(0f, 0f, 2f), Vector3.forward) } },
            { Pieces.Slider, new[] { (Vector3.zero, Vector3.back), (new Vector3(0f, 0f, 2f), Vector3.forward) } },
            { Pieces.Loop, new[] { (Vector3.zero, Vector3.back), (new Vector3(1f, 0f, 2f), Vector3.forward) } },
            { Pieces.DishedCup, new[] { (Vector3.zero, Vector3.back), (new Vector3(0f, 0f, 2f), Vector3.forward), (new Vector3(-1f, 0f, 1f), Vector3.left), (new Vector3(1f, 0f, 1f), Vector3.right) } },
        };

        private SimulationMode simulationMode;

        [SetUp]
        public void EmptyScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            simulationMode = Physics.simulationMode;
        }

        [TearDown]
        public void ClearScene()
        {
            Physics.simulationMode = simulationMode;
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
            Assert.That(MiniGolfPrefabs.LoadSurface("Bumper").bounciness, Is.GreaterThan(MiniGolfPrefabs.LoadSurface("Wall").bounciness), "a bumper bounces more than a wall");
            Assert.AreEqual(0f, MiniGolfPrefabs.LoadSurface("Green").bounciness);
            // The golf manager's Default Wall Restitution tooltip quotes these two.
            Assert.AreEqual(0.65f, MiniGolfPrefabs.LoadSurface("Wall").bounciness, 1e-6f, "Wall");
            Assert.AreEqual(0.75f, MiniGolfPrefabs.LoadSurface("Bumper").bounciness, 1e-6f, "Bumper");
        }

        [Test]
        public void Every_starter_piece_ships()
        {
            CollectionAssert.AreEquivalent(new[] { "Straight 1 m", "Straight 2 m", "Corner", "End", "Ramp", "Hump", "Open Square", "Bumper Post", "Bank Wedge", "Windmill", "Slider", "Loop", "Dished Cup" }, Pieces.All);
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

        /// <summary>
        /// Players walk through walls and bumpers, moving parts included, so they never end up
        /// standing on them (#66); they still walk on the green. The collision matrix is VRChat's own.
        /// </summary>
        [TestCaseSource(nameof(AllPieces))]
        public void Players_walk_through_a_pieces_walls_and_bumpers_but_not_its_green(string piece)
        {
            GameObject go = Place(piece);
            int walkthrough = LayerMask.NameToLayer("Walkthrough");
            Assert.AreEqual(17, walkthrough, "VRChat's Walkthrough layer");
            PhysicMaterial green = MiniGolfPrefabs.LoadSurface("Green");
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
            {
                if (c.sharedMaterial == green)
                {
                    Assert.IsTrue(PlayersCollideWith(c.gameObject.layer), c.name + ": players walk on the green");
                }
                else
                {
                    Assert.AreEqual(walkthrough, c.gameObject.layer, c.name + " is on the Walkthrough layer");
                    Assert.IsFalse(PlayersCollideWith(c.gameObject.layer), c.name + ": players walk through it");
                }
            }
        }

        private static bool PlayersCollideWith(int layer)
        {
            return !Physics.GetIgnoreLayerCollision(layer, LayerMask.NameToLayer("Player"))
                || !Physics.GetIgnoreLayerCollision(layer, LayerMask.NameToLayer("PlayerLocal"));
        }

        [TestCaseSource(nameof(AllPieces))]
        public void A_piece_is_static_but_for_its_moving_part_and_drawn_with_the_three_shared_materials_and_lightmap_UVs(string piece)
        {
            GameObject go = Place(piece);
            Material[] shared = Surfaces.Select(MiniGolfPrefabs.LoadMaterial).ToArray();
            GolfMovingPiece moving = go.GetComponent<GolfMovingPiece>();
            Assert.AreEqual(Pieces.Moving.Contains(piece), moving != null, "a moving piece moves its part on the server clock");
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                StaticEditorFlags flags = GameObjectUtility.GetStaticEditorFlags(t.gameObject);
                if (moving != null && t.IsChildOf(moving.movingPart.transform))
                    Assert.AreEqual((StaticEditorFlags)0, flags, t.name + " moves, so it is not static");
                else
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

        public static IEnumerable<string> MovingPieces => Pieces.Moving;

        [TestCaseSource(nameof(MovingPieces))]
        public void A_moving_piece_moves_a_kinematic_part_with_creator_set_period_and_phase_and_no_synced_state(string piece)
        {
            GolfMovingPiece moving = Place(piece).GetComponent<GolfMovingPiece>();
            Assert.IsNotNull(moving.movingPart, "its part");
            Assert.IsTrue(moving.movingPart.isKinematic, "moved by the clock, pushed by nothing");
            Assert.IsFalse(moving.movingPart.useGravity);
            Assert.That(moving.period, Is.GreaterThanOrEqualTo(GolfMovingPiece.ShortestPeriod), "a period");
            Assert.AreEqual(0f, moving.phaseOffset, "no phase offset until the creator sets one");
            Assert.IsNotEmpty(moving.movingPart.GetComponentsInChildren<Collider>(), "the part meets the ball");
            var sync = (UdonBehaviourSyncModeAttribute)System.Attribute.GetCustomAttribute(typeof(GolfMovingPiece), typeof(UdonBehaviourSyncModeAttribute));
            Assert.AreEqual(BehaviourSyncMode.None, sync.behaviourSyncMode, "nothing synced");
        }

        /// <summary>
        /// ADR-0006: nothing moves under a ball. Dropping a ball onto the piece from above the walls
        /// (a ball never gets higher), at any point of the cycle, it only ever lands on something
        /// level enough to rest on if that thing stands still.
        /// </summary>
        [TestCaseSource(nameof(MovingPieces))]
        public void Nothing_moves_under_a_ball(string piece)
        {
            GolfMovingPiece moving = Place(piece).GetComponent<GolfMovingPiece>();
            float r = GolfBall.DefaultBallRadius;
            float from = GreenTop + 0.12f + r;
            float restable = Mathf.Cos(10f * Mathf.Deg2Rad);
            int casts = 0;
            for (int step = 0; step < 16; step++)
            {
                PoseAt(moving, step / 16f);
                for (float x = -0.48f; x <= 0.48f; x += 0.02f)
                    for (float z = 0.02f; z <= 1.98f; z += 0.02f)
                    {
                        if (!Physics.SphereCast(new Vector3(x, from, z), r, Vector3.down, out RaycastHit hit, 1f)) continue;
                        casts++;
                        if (hit.normal.y < restable) continue;
                        Assert.IsFalse(hit.collider.transform.IsChildOf(moving.movingPart.transform),
                            "a ball could rest on the moving " + hit.collider.name + " at (" + x + ", " + z + "), " + step + "/16 through its cycle");
                    }
            }
            Assert.That(casts, Is.GreaterThan(1000));
        }

        [TestCaseSource(nameof(MovingPieces))]
        public void A_moving_piece_is_in_the_same_pose_for_every_caller_at_a_given_server_time(string piece)
        {
            // Two copies of the piece: one put straight at a server time, one that has been
            // running since long before, as on a client that joined early. Both must agree.
            const double serverTime = 86400.0 * 30 + 12.345;
            Physics.simulationMode = SimulationMode.Script;
            GolfMovingPiece lateJoiner = Place(piece).GetComponent<GolfMovingPiece>();
            GolfMovingPiece earlyJoiner = Place(piece).GetComponent<GolfMovingPiece>();
            for (double t = serverTime - 7.3; t < serverTime; t += 0.37)
            {
                earlyJoiner.PoseAt(t);
                Physics.Simulate(0.02f);
            }
            lateJoiner.PoseAt(serverTime);
            earlyJoiner.PoseAt(serverTime);
            Physics.Simulate(0.02f);

            Transform a = lateJoiner.movingPart.transform, b = earlyJoiner.movingPart.transform;
            Assert.That(Vector3.Distance(a.position, b.position), Is.LessThan(1e-5f), "same place");
            Assert.That(Quaternion.Angle(a.rotation, b.rotation), Is.LessThan(0.01f), "same turn");
            // And where the pose function puts it.
            float cycle = GolfMovingPiece.CycleAt(serverTime, lateJoiner.period, lateJoiner.phaseOffset);
            Transform parent = a.parent;
            Quaternion rest = MiniGolfPrefabs.LoadPiece(piece).GetComponent<GolfMovingPiece>().movingPart.transform.localRotation;
            Vector3 restAt = MiniGolfPrefabs.LoadPiece(piece).GetComponent<GolfMovingPiece>().movingPart.transform.localPosition;
            Assert.That(Vector3.Distance(parent.TransformPoint(GolfMovingPiece.PartPosition(lateJoiner.motion, cycle, restAt, rest, lateJoiner.travel)), a.position), Is.LessThan(1e-5f));
            Assert.That(Quaternion.Angle(parent.rotation * GolfMovingPiece.PartRotation(lateJoiner.motion, cycle, rest), a.rotation), Is.LessThan(0.01f));
        }

        /// <summary>Put a moving piece's part where it is at a point of its cycle, and let PhysX catch up.</summary>
        private static void PoseAt(GolfMovingPiece moving, float cycle)
        {
            Physics.simulationMode = SimulationMode.Script;
            moving.PoseAt((cycle - moving.phaseOffset) * Mathf.Max(moving.period, GolfMovingPiece.ShortestPeriod));
            Physics.Simulate(0.001f);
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

        // ---- The dished cup (#75) ----------------------------------------------------------------

        private static readonly Vector3 DishCentre = new Vector3(0f, 0f, 1f);

        [Test]
        public void The_dished_cup_is_an_open_square_whose_back_is_open_and_other_sides_gated_shut()
        {
            GameObject dish = Place(Pieces.DishedCup);
            string[] closed = dish.GetComponentsInChildren<Transform>(false).Select(t => t.name).Where(n => n.StartsWith("Gate")).ToArray();
            CollectionAssert.AreEquivalent(new[] { "Gate Front", "Gate Left", "Gate Right" }, closed, "a cup piece ends a hole: in at the back");
            CollectionAssert.Contains(dish.GetComponentsInChildren<Transform>(true).Select(t => t.name), "Gate Back");
        }

        /// <summary>
        /// The green dishes down to a level floor under the cup, 4 cm below the green and still
        /// above the piece's base, and everywhere between the floor and the dish's rim it is too
        /// steep for a ball to rest on, even on a slow green (0.85 m/s² holds a ball on 7°): so a
        /// ball that dies anywhere in it rolls on to the cup.
        /// </summary>
        [Test]
        public void The_dished_cup_slopes_down_from_every_side_to_a_level_floor_under_the_cup()
        {
            Place(Pieces.DishedCup);
            RaycastHit floor = Down(DishCentre + Vector3.up * 0.2f);
            Assert.AreEqual(GreenTop - 0.04f, floor.point.y, 0.0005f, "the floor, 4 cm below the green");
            Assert.That(floor.point.y, Is.GreaterThan(0.005f), "above the piece's base");
            Assert.That(Vector3.Angle(floor.normal, Vector3.up), Is.LessThan(0.1f), "level");

            float rim = 0f, steepest = 0f;
            for (int a = 0; a < 360; a += 5)
            {
                var outward = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), 0f, Mathf.Sin(a * Mathf.Deg2Rad));
                float last = floor.point.y;
                for (float d = 0.06f; d < 0.9f; d += 0.005f)
                {
                    RaycastHit hit = Down(DishCentre + outward * d + Vector3.up * 0.2f);
                    float slope = Vector3.Angle(hit.normal, Vector3.up);
                    Assert.That(hit.point.y, Is.GreaterThanOrEqualTo(last - 1e-4f), "rising outward at " + a + "°, " + d + " m");
                    last = hit.point.y;
                    if (hit.point.y > GreenTop - 1e-4f)
                    {
                        // The rim curves over into the level green, so the ball doesn't leap off it.
                        Assert.That(slope, Is.LessThan(2f), "flattening out at the rim");
                        Assert.That(Vector3.Angle(Down(hit.point + outward * 0.05f + Vector3.up * 0.2f).normal, Vector3.up), Is.LessThan(0.1f), "level beyond it");
                        rim = Mathf.Max(rim, d);
                        break;
                    }
                    steepest = Mathf.Max(steepest, slope);
                    if (hit.point.y < GreenTop - 0.005f) Assert.That(slope, Is.GreaterThan(7.5f), "too steep to rest on at " + a + "°, " + d + " m");
                }
            }
            TestContext.WriteLine("Dish: rim " + rim + " m from the cup, steepest " + steepest + "°");
            Assert.That(rim, Is.InRange(0.33f, 0.42f), "the dish is about 0.75 m across");
            Assert.That(steepest, Is.LessThan(9f), "gentle enough to see the ball roll in");
        }

        [Test]
        public void The_dished_cup_marks_its_cup_spot_on_the_floor_at_the_centre()
        {
            GameObject dish = Place(Pieces.DishedCup);
            Transform spot = dish.transform.Find(Pieces.CupSpot);
            Assert.IsNotNull(spot, "a cup spot");
            Assert.That(Vector3.Distance(Down(DishCentre + Vector3.up * 0.2f).point, spot.position), Is.LessThan(1e-4f), "on the floor at the dish's centre");
            Assert.IsEmpty(spot.GetComponents<Component>().Where(c => !(c is Transform)), "only a marker");
        }

        [Test]
        public void The_loop_stands_on_a_2_by_2_m_square()
        {
            // Inside its outer walls, as the open square: 2 m across both lanes and 2 m along them.
            foreach (Renderer r in Place(Pieces.Loop).GetComponentsInChildren<Renderer>())
            {
                Bounds b = r.bounds;
                Assert.That(b.min.x, Is.GreaterThanOrEqualTo(-0.5f - 0.06f - 1e-4f), r.name);
                Assert.That(b.max.x, Is.LessThanOrEqualTo(1.5f + 0.06f + 1e-4f), r.name);
                Assert.That(b.min.z, Is.GreaterThanOrEqualTo(-0.06f - 1e-4f), r.name);
                Assert.That(b.max.z, Is.LessThanOrEqualTo(2f + 0.06f + 1e-4f), r.name);
            }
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
