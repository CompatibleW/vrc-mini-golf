using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// What GolfBall.OnCollisionEnter does with a still wall or bumper, for PhysXPutt's ball (edit
    /// mode sends no collision messages, so contacts are found here): each collider the ball comes
    /// into contact with (within PhysX's contact offset) that isn't ground or a moving piece's part,
    /// on a layer the ball collides with, becomes a wall hit with that collider's surface.
    /// </summary>
    internal sealed class StillWallHits : IDisposable
    {
        private const float Reach = 0.005f;   // as PhysXPutt's moving-part hits

        private readonly Collider ball;
        private readonly SphereCollider probe;
        private HashSet<Collider> touching = new HashSet<Collider>();

        public StillWallHits(SphereCollider ballCollider, float radius)
        {
            ball = ballCollider;
            // A trigger the size of the ball plus the reach, posed at the ball for each test and
            // otherwise kept far away.
            var go = new GameObject("Still wall probe") { layer = ballCollider.gameObject.layer };
            go.transform.position = Vector3.down * 1000f;
            probe = go.AddComponent<SphereCollider>();
            probe.isTrigger = true;
            probe.radius = radius + Reach;
        }

        public void Dispose()
        {
            Object.DestroyImmediate(probe.gameObject);
        }

        /// <summary>The touch plus a hit for each wall the ball at centre has just come into contact with, counting them.</summary>
        public Vector3[] AddHits(Vector3[] ballState, Vector3 centre, Vector3[] touch, ref int count)
        {
            var now = new HashSet<Collider>();
            int layer = ball.gameObject.layer;
            foreach (Collider c in Physics.OverlapSphere(centre, probe.radius, ~0, QueryTriggerInteraction.Ignore))
            {
                if (c == ball || Physics.GetIgnoreLayerCollision(layer, c.gameObject.layer)) continue;
                GolfMovingPiece piece = c.GetComponentInParent<GolfMovingPiece>();
                if (piece != null && piece.IsPart(c)) continue;   // PhysXPutt reports those itself, with the part's velocity
                Transform t = c.transform;
                if (!Physics.ComputePenetration(probe, centre, Quaternion.identity, c, t.position, t.rotation, out Vector3 n, out float _)) continue;
                if (GolfBall.IsGround(ballState, n)) continue;   // floor, ramp or loop, not a wall
                now.Add(c);
                PhysicMaterial m = c.sharedMaterial;
                if (touching.Contains(c) || m == null) continue;
                touch = GolfBall.AddWallHit(touch, n, m.bounciness, m.dynamicFriction);
                count++;
            }
            touching = now;
            return touch;
        }
    }
}
