using UdonSharp;
using UnityEngine;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// One hole: where the ball starts, where the cup is, its par and its play area.
    /// The creator builds the geometry; this only needs the markers.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfHole : UdonSharpBehaviour
    {
        public string holeName = "";
        public int par = 3;

        [Tooltip("Where the ball is placed. Put it on the tee pad surface.")]
        public Transform tee;
        [Tooltip("Centre of the cup, level with the green surface.")]
        public Transform cup;
        [Tooltip("Cup radius in metres (real cups are about 0.054).")]
        public float cupRadius = 0.054f;

        [Tooltip("Green speed: on = this hole uses the world's value (GolfManager), off = its own below.")]
        public bool useWorldGreenSpeed = true;
        [Tooltip("Green speed: how quickly a rolling ball slows on this hole's green, m/s². 0.6 ≈ a medium-fast real green (Stimp ~9 ft); 0.46 fast, 0.85 slow. Used only when Use World Green Speed is off.")]
        public float greenSpeed = GolfBall.DefaultGreenSpeed;
        [Tooltip("Cup forgiveness: on = this hole uses the world's value (GolfManager), off = its own below.")]
        public bool useWorldCupForgiveness = true;
        [Tooltip("Cup forgiveness: how much faster than a real ball a ball may cross the cup and still drop in. 1 = physical, higher is more forgiving. Used only when Use World Cup Forgiveness is off.")]
        public float cupForgiveness = GolfBall.DefaultCupForgiveness;

        [Tooltip("Play area. Leaving every one of these is out of bounds (+1). Empty = walls only, no out of bounds.")]
        public Collider[] bounds;
        [Tooltip("Water and other hazards. Entering one returns the ball (+1).")]
        public Collider[] hazards;

        [Tooltip("Contact offset for this hole's own colliders, metres. Unity's 1 cm default makes the ball 'touch' edges early: seams and the foot of a ramp then act like bumps. Applied at start (it isn't saved in the scene).")]
        public float colliderContactOffset = 0.002f;

        [HideInInspector] public GolfCourse course;
        [HideInInspector] public int holeIndex;

        private void Start()
        {
            Collider[] cols = GetComponentsInChildren<Collider>(true);
            foreach (Collider c in cols)
            {
                if (c != null && !c.isTrigger) c.contactOffset = colliderContactOffset;
            }
        }

        /// <summary>This hole's green speed, or the world's when the hole uses the world value.</summary>
        public float GetGreenSpeed(GolfManager manager)
        {
            return useWorldGreenSpeed && manager != null ? manager.rollingDeceleration : greenSpeed;
        }

        /// <summary>This hole's cup forgiveness, or the world's when the hole uses the world value.</summary>
        public float GetCupForgiveness(GolfManager manager)
        {
            return useWorldCupForgiveness && manager != null ? manager.captureForgiveness : cupForgiveness;
        }

        public bool IsInBounds(Vector3 point)
        {
            if (bounds == null || bounds.Length == 0) return true;
            foreach (Collider c in bounds)
            {
                if (ContainsPoint(c, point)) return true;
            }
            return false;
        }

        public bool IsInHazard(Vector3 point)
        {
            if (hazards == null) return false;
            foreach (Collider c in hazards)
            {
                if (ContainsPoint(c, point)) return true;
            }
            return false;
        }

        /// <summary>True when a ball centre is over the cup opening.</summary>
        public bool IsOverCup(Vector3 ballCentre, float ballRadius)
        {
            if (cup == null) return false;
            Vector3 c = cup.position;
            float dx = ballCentre.x - c.x;
            float dz = ballCentre.z - c.z;
            if (dx * dx + dz * dz > cupRadius * cupRadius) return false;
            float dy = ballCentre.y - c.y;
            return dy > -ballRadius && dy < ballRadius * 2.5f;
        }

#if UNITY_EDITOR && !COMPILER_UDONSHARP
        // Scene-view drawing: tee, cup ring, tee-to-cup line, number and par.
        private void OnDrawGizmos()
        {
            if (tee != null)
            {
                Gizmos.color = new Color(0.3f, 1f, 0.4f);
                Gizmos.DrawWireSphere(tee.position, 0.05f);
            }
            if (cup != null)
            {
                UnityEditor.Handles.color = new Color(1f, 0.9f, 0.2f);
                UnityEditor.Handles.DrawWireDisc(cup.position, Vector3.up, cupRadius);
            }
            if (tee != null && cup != null)
            {
                Gizmos.color = new Color(1f, 1f, 1f, 0.5f);
                Gizmos.DrawLine(tee.position + Vector3.up * 0.02f, cup.position + Vector3.up * 0.02f);
                string label = "Hole " + (holeIndex + 1) + "  par " + par + (holeName.Length > 0 ? "\n" + holeName : "");
                UnityEditor.Handles.Label(tee.position + Vector3.up * 0.4f, label);
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (bounds == null) return;
            Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.8f);
            foreach (Collider c in bounds)
            {
                if (c != null) Gizmos.DrawWireCube(c.bounds.center, c.bounds.size);
            }
        }
#endif

        private bool ContainsPoint(Collider c, Vector3 point)
        {
            if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) return false;
            Vector3 closest = c.ClosestPoint(point);
            return (closest - point).sqrMagnitude < 0.000001f;
        }
    }
}
