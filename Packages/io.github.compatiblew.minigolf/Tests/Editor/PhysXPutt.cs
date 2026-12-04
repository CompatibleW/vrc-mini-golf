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
        private const int BallLayer = 2;   // Ignore Raycast, so the ground ray skips the ball itself

        private readonly SimulationMode previousMode;
        private readonly List<GameObject> objects = new List<GameObject>();

        public PhysXPutt()
        {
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
            float r = GolfBall.DefaultBallRadius;
            GameObject ballGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            try
            {
                ballGo.layer = BallLayer;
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
                Physics.SyncTransforms();

                rb.velocity = velocity;
                Vector3[] ball = GolfBall.LaunchedBall(start, velocity);
                settings = settings ?? GolfBall.DefaultSettings();
                var run = new Run();
                Vector3 last = start;
                const int groundMask = ~(1 << BallLayer);
                for (float t = 0f; t < maxSeconds; t += Dt)
                {
                    Vector3 pos = rb.position;
                    run.Travelled += (pos - last).magnitude;
                    last = pos;
                    run.Path.Add(pos);
                    run.Gaps.Add(GapAboveGreen(pos, r, groundMask));

                    Vector3 n = Vector3.zero;
                    float mu = GolfBall.DefaultSurfaceFriction;
                    if (Physics.Raycast(pos, Vector3.down, out RaycastHit hit, r + 0.01f, groundMask, QueryTriggerInteraction.Ignore))
                    {
                        n = hit.normal;
                        if (hit.collider.sharedMaterial != null) mu = hit.collider.sharedMaterial.dynamicFriction;
                    }
                    ball = GolfBall.StepBall(ball, pos, rb.velocity, GolfBall.Touch(n, mu, GolfBall.ZoneInPlay), settings, Dt);
                    int events = GolfBall.BallEvents(ball);
                    if ((events & (GolfBall.BallAtRest | GolfBall.BallSunk)) != 0)
                    {
                        run.Rested = (events & GolfBall.BallAtRest) != 0;
                        run.Sunk = (events & GolfBall.BallSunk) != 0;
                        break;
                    }
                    rb.velocity = GolfBall.BallVelocity(ball);
                    rb.angularVelocity = GolfBall.BallSpin(ball);
                    Physics.Simulate(Dt);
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
            }
        }

        /// <summary>The gap between the ball and the surface under it, measured along that surface's normal.</summary>
        private static float GapAboveGreen(Vector3 centre, float r, int mask)
        {
            if (!Physics.Raycast(centre, Vector3.down, out RaycastHit hit, 2f, mask, QueryTriggerInteraction.Ignore)) return float.PositiveInfinity;
            return Mathf.Max(0f, hit.distance * hit.normal.y - r);
        }
    }
}
