using System;
using System.Collections.Generic;
using Compatible.MiniGolf.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Real PhysX doing its part of the ball step, the way GolfBall's FixedUpdate runs it: a
    /// rigidbody with no gravity and the package's frictionless Ball material, so PhysX only keeps
    /// the ball out of the geometry and every force comes from StepBall. Build the geometry with
    /// <see cref="Add"/> or <see cref="Piece"/>, then <see cref="Play"/> putts on it; dispose to
    /// clear the scene.
    /// </summary>
    internal sealed class PhysXPutt : IDisposable
    {
        private const float Dt = 1f / 90f;
        /// <summary>Ignore Raycast: the ball's layer unless a test asks for another.</summary>
        private const int IgnoreRaycastLayer = 2;
        /// <summary>GolfHole.colliderContactOffset's default.</summary>
        private const float HoleContactOffset = 0.002f;

        private readonly SimulationMode previousMode;
        private readonly List<GameObject> objects = new List<GameObject>();
        /// <summary>The ball's layer; the ground ray skips it.</summary>
        private readonly int ballLayer;
        /// <summary>Bounce the ball off still walls and bumpers the way GolfBall.OnCollisionEnter does (StillWallHits).</summary>
        private readonly bool bounceOffStillWalls;

        /// <summary>
        /// Putts with the ball on a layer: Ignore Raycast, or the game's ball layer to play by the
        /// project's collision matrix. Still walls only stop the ball unless bounceOffStillWalls,
        /// as the tests written before it expect.
        /// </summary>
        public PhysXPutt(int ballLayer = IgnoreRaycastLayer, bool bounceOffStillWalls = false)
        {
            this.ballLayer = ballLayer;
            this.bounceOffStillWalls = bounceOffStillWalls;
            previousMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
        }

        public void Dispose()
        {
            foreach (GameObject go in objects)
                if (go != null) Object.DestroyImmediate(go);
            Physics.simulationMode = previousMode;
        }

        public GameObject Add(GameObject go)
        {
            objects.Add(go);
            return go;
        }

        /// <summary>A starter piece, its pivot (the centre of its first join) at a point, turned about y.</summary>
        public GameObject Piece(string name, Vector3 pivot, float yaw = 0f)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(MiniGolfPrefabs.LoadPiece(name));
            go.transform.SetPositionAndRotation(pivot, Quaternion.Euler(0f, yaw, 0f));
            // Pieces sit under a hole, which sets its own colliders' contact offset when it starts.
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) c.contactOffset = HoleContactOffset;
            return Add(go);
        }

        /// <summary>What one putt did.</summary>
        public sealed class Run
        {
            public readonly List<Vector3> Path = new List<Vector3>();
            /// <summary>How far the ball was above the green at each point of the path (0 when touching it).</summary>
            public readonly List<float> Gaps = new List<float>();
            public float Travelled;
            public bool Rested;
            public bool Sunk;
            public bool Stuck;
            /// <summary>For a ball left at rest: a moving piece woke it to be pushed, from this spot.</summary>
            public bool Woken;
            public Vector3 WokeAt;
            /// <summary>How many times a moving piece's part hit the ball.</summary>
            public int PartHits;
            /// <summary>How many times the ball bounced off a still wall or bumper (only when the harness bounces it).</summary>
            public int WallHits;
            public Vector3 End => Path[Path.Count - 1];
            public float FurthestZ
            {
                get
                {
                    float z = float.MinValue;
                    foreach (Vector3 p in Path) z = Mathf.Max(z, p.z);
                    return z;
                }
            }

            /// <summary>The highest the ball's centre got.</summary>
            public float Highest
            {
                get
                {
                    float y = float.MinValue;
                    foreach (Vector3 p in Path) y = Mathf.Max(y, p.y);
                    return y;
                }
            }

            /// <summary>How fast the ball was going when its centre first passed z (0 if it never did).</summary>
            public float SpeedAt(float z)
            {
                for (int i = 1; i < Path.Count; i++)
                    if (Path[i].z >= z) return (Path[i] - Path[i - 1]).magnitude / Dt;
                return 0f;
            }

            /// <summary>The highest the ball got off the green while its centre was between two z values.</summary>
            public float HighestHopBetween(float fromZ, float toZ)
            {
                float hop = 0f;
                for (int i = 0; i < Path.Count; i++)
                    if (Path[i].z >= fromZ && Path[i].z <= toZ) hop = Mathf.Max(hop, Gaps[i]);
                return hop;
            }
        }

        /// <summary>
        /// Putt a ball from its centre at start with a launch velocity, and play it out on the
        /// world's default settings, or on these (a cup, say).
        /// </summary>
        public Run Play(Vector3 start, Vector3 velocity, float maxSeconds = 20f, float[] settings = null)
        {
            return Roll(start, velocity, 0.0, 0f, false, maxSeconds, settings);
        }

        /// <summary>
        /// A putt among moving pieces, struck at a server time. A replay that arrives behind seconds
        /// later starts then, with the pieces where they are by then, and catches up the way
        /// GolfBall.Replay does (ADR-0006); the owner's own putt has behind 0.
        /// </summary>
        public Run PlayOnTheClock(Vector3 start, Vector3 velocity, double struckAt, float behind = 0f, float maxSeconds = 20f)
        {
            return Roll(start, velocity, struckAt + behind, behind, false, maxSeconds, null);
        }

        /// <summary>
        /// A ball left at rest at a centre from a server time on: a moving piece about to reach it
        /// wakes it, the way GolfMovingPiece does, and it is pushed and plays out until it rests again.
        /// </summary>
        public Run RestOnTheClock(Vector3 centre, double from, float maxSeconds = 20f)
        {
            return Roll(centre, Vector3.zero, from, 0f, true, maxSeconds, null);
        }

        private Run Roll(Vector3 start, Vector3 velocity, double clock, float behind, bool atRest, float maxSeconds, float[] settings)
        {
            float r = GolfBall.DefaultBallRadius;
            var pieces = new List<GolfMovingPiece>();
            foreach (GameObject go in objects)
                if (go != null) pieces.AddRange(go.GetComponentsInChildren<GolfMovingPiece>());
            GameObject ballGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            StillWallHits stillWalls = null;
            try
            {
                ballGo.layer = ballLayer;
                ballGo.transform.localScale = Vector3.one * (2f * r);
                ballGo.transform.position = start;
                SphereCollider col = ballGo.GetComponent<SphereCollider>();
                col.sharedMaterial = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(MiniGolfPrefabs.MaterialsFolder + "/Ball.physicMaterial");
                col.contactOffset = 0.004f;       // as GolfBall sets it
                Rigidbody rb = ballGo.AddComponent<Rigidbody>();
                rb.mass = 0.046f;
                rb.angularDrag = 0f;
                rb.useGravity = false;
                rb.maxAngularVelocity = GolfBall.DefaultMaxSpin;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                rb.isKinematic = atRest;
                if (bounceOffStillWalls) stillWalls = new StillWallHits(col, r);
                Physics.SyncTransforms();

                if (!atRest) rb.velocity = velocity;
                Vector3[] ball = GolfBall.LaunchedBall(start, velocity);
                settings = settings ?? GolfBall.DefaultSettings();
                var run = new Run();
                Vector3 last = start;
                int groundMask = ~(1 << ballLayer);
                float lastSpeed = 1f;
                Vector3[] partHits = GolfBall.Touch(Vector3.zero, 0f, GolfBall.ZoneInPlay);
                var touching = new HashSet<Collider>();
                for (float t = 0f; t < maxSeconds; t += Dt, clock += Dt)
                {
                    Vector3 pos = rb.position;
                    run.Travelled += (pos - last).magnitude;
                    last = pos;
                    run.Path.Add(pos);
                    run.Gaps.Add(GapAboveGreen(pos, r, groundMask));

                    // Each moving piece's FixedUpdate: its part to where the clock says, and a resting
                    // ball it is about to reach woken to be pushed.
                    foreach (GolfMovingPiece piece in pieces) piece.PoseAt(clock);
                    if (rb.isKinematic)
                    {
                        if (!pieces.Exists(p => p.IsAboutToReach(pos, r, Dt)))
                        {
                            Physics.Simulate(Dt);
                            continue;
                        }
                        run.Woken = true;
                        run.WokeAt = pos;
                        rb.isKinematic = false;
                        ball = GolfBall.LaunchedBall(pos, Vector3.zero);
                    }

                    float speed = GolfBall.ReplaySpeed(behind, Dt);
                    behind = GolfBall.StillBehind(behind, speed, Dt);
                    Vector3[] touch = GolfBall.FindGround(partHits, ball, pos, r, groundMask, GolfBall.ZoneInPlay);
                    ball = GolfBall.StepBall(ball, pos, rb.velocity / lastSpeed, touch, settings, Dt * speed);
                    partHits = GolfBall.Touch(Vector3.zero, 0f, GolfBall.ZoneInPlay);
                    int events = GolfBall.BallEvents(ball);
                    if ((events & (GolfBall.BallAtRest | GolfBall.BallSunk | GolfBall.BallStuck)) != 0)
                    {
                        run.Rested = (events & GolfBall.BallAtRest) != 0;
                        run.Sunk = (events & GolfBall.BallSunk) != 0;
                        run.Stuck = (events & GolfBall.BallStuck) != 0;
                        break;
                    }
                    rb.velocity = GolfBall.BallVelocity(ball) * speed;
                    rb.angularVelocity = GolfBall.BallSpin(ball) * speed;
                    lastSpeed = speed;
                    Physics.Simulate(Dt);
                    partHits = HitsFromMovingParts(pieces, ball, rb.position, r, touching, partHits, ref run.PartHits);
                    if (stillWalls != null) partHits = stillWalls.AddHits(ball, rb.position, partHits, ref run.WallHits);
                }
                if (!run.Rested)
                {
                    // Out of time: count where the last step left it.
                    run.Travelled += (rb.position - last).magnitude;
                    run.Path.Add(rb.position);
                    run.Gaps.Add(GapAboveGreen(rb.position, r, groundMask));
                }
                return run;
            }
            finally
            {
                Object.DestroyImmediate(ballGo);
                stillWalls?.Dispose();
            }
        }

        /// <summary>
        /// What GolfBall.OnCollisionEnter reports for a moving piece's part: each part collider the
        /// ball has just come into contact with (within PhysX's contact offset), as a wall hit with
        /// the part's surface velocity there. (Still walls only stop the ball, unless the harness bounces it off them: StillWallHits.)
        /// </summary>
        private static Vector3[] HitsFromMovingParts(List<GolfMovingPiece> pieces, Vector3[] ball, Vector3 centre, float r, HashSet<Collider> touching, Vector3[] hits, ref int count)
        {
            foreach (GolfMovingPiece piece in pieces)
                foreach (Collider part in piece.movingPart.GetComponentsInChildren<Collider>())
                {
                    Vector3 closest = part.ClosestPoint(centre);
                    float d = Vector3.Distance(closest, centre);
                    if (d > r + 0.005f)
                    {
                        touching.Remove(part);
                        continue;
                    }
                    if (!touching.Add(part) || d < 1e-6f) continue;
                    Vector3 n = (centre - closest) / d;
                    if (GolfBall.IsGround(ball, n)) continue;   // as GolfBall: a floor, not a wall
                    PhysicMaterial m = part.sharedMaterial;
                    hits = GolfBall.AddMovingWallHit(hits, n, m.bounciness, m.dynamicFriction, piece.PartVelocityAt(closest));
                    count++;
                }
            return hits;
        }

        /// <summary>The gap between the ball and the surface under it, measured along that surface's normal.</summary>
        private static float GapAboveGreen(Vector3 centre, float r, int mask)
        {
            if (!Physics.Raycast(centre, Vector3.down, out RaycastHit hit, 2f, mask, QueryTriggerInteraction.Ignore)) return float.PositiveInfinity;
            return Mathf.Max(0f, hit.distance * hit.normal.y - r);
        }
    }
}
