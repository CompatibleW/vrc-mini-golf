using UdonSharp;
using UnityEngine;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// One hole: where the ball starts, where the cup is, its par and its play area.
    /// The creator builds the geometry; this only needs the markers.
    /// </summary>
    [HelpURL("https://github.com/CompatibleW/vrc-mini-golf/blob/main/Packages/io.github.compatiblew.minigolf/Documentation~/building-holes.md")]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfHole : UdonSharpBehaviour
    {
        [Tooltip("The hole's own name (optional), shown under its number on the tee panel. The number comes from the hole's place in the Hierarchy.")]
        public string holeName = "";
        [Tooltip("Par: the number of strokes the hole is expected to take. At least 1.")]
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

        [Header("Flag")]
        [Tooltip("The flag's art: everything drawn under this object fades out on a player's own screen while their ball is near the cup (the manager's Flag Hide Distance), so it doesn't block the last putt. Put your own flag art under it. Empty: the flag never hides.")]
        public GameObject flag;
        [Tooltip("A see-through material the flag's art fades through, drawn in each part's vertex colours. Empty: the flag hides and shows at once, without fading.")]
        public Material flagFadeMaterial;

        /// <summary>
        /// How deep the cup is, metres: a regulation cup's 4 in. A sunk ball drops to its bottom,
        /// and the package's cup art (Cup Hole) draws a cup this deep. Only a look: the cup's play
        /// is its radius.
        /// </summary>
        public const float CupDepth = 0.1016f;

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

        // ---- The flag --------------------------------------------------------

        /// <summary>The world's flag hide distance when a manager is new, metres.</summary>
        public const float DefaultFlagHideDistance = 1.5f;

        /// <summary>
        /// Whether a hole's flag is hidden on a player's screen: while their own ball (its centre)
        /// is within the hide distance of the cup, until the hole is finished. A distance of 0 (or
        /// less) never hides it.
        /// </summary>
        public static bool HidesFlag(Vector3 ballCentre, Vector3 cupCentre, float hideDistance, bool holeFinished)
        {
            if (holeFinished || hideDistance <= 0f) return false;
            return (ballCentre - cupCentre).sqrMagnitude <= hideDistance * hideDistance;
        }

        /// <summary>Seconds the flag takes to fade all the way out or in.</summary>
        public const float FlagFadeSeconds = 0.3f;

        /// <summary>How much of the flag shows (1 all, 0 none) after fading toward hidden or shown for this many seconds.</summary>
        public static float FadedFlag(float showing, bool hidden, float seconds)
        {
            return Mathf.MoveTowards(showing, hidden ? 0f : 1f, seconds / FlagFadeSeconds);
        }

        // The flag on this player's screen only; nothing here is synced. While it is fully shown its
        // parts draw with their own materials (so a hole's still art keeps batching), while it fades
        // with the see-through fade material, and once it is hidden they are switched off. The fade
        // steps on delayed frames only while it runs: the hole has no per-frame work.
        private bool flagHidden;
        private float flagShowing = 1f;
        private int flagLook = FlagLookOwn;
        private bool flagStepQueued;
        // The flag's parts (renderers switched on when it was first hidden), their own materials, and
        // the fade material in as many slots, gathered the first time it hides.
        private Renderer[] flagParts;
        private Material[][] flagOwnMaterials;
        private Material[][] flagFadeMaterials;
        private MaterialPropertyBlock flagBlock;

        private const int FlagLookOwn = 0;
        private const int FlagLookFading = 1;
        private const int FlagLookOff = 2;

        /// <summary>The local ball: fade this hole's flag out (false) or back in (true) on this player's screen.</summary>
        public void SetFlagShown(bool shown)
        {
            if (flag == null || flagHidden != shown) return;
            flagHidden = !shown;
            if (flagFadeMaterial == null)
            {
                StepFlagFade(FlagFadeSeconds);   // no fade: all the way at once
                return;
            }
            if (flagStepQueued) return;
            flagStepQueued = true;
            SendCustomEventDelayedFrames(nameof(_StepFlagFade), 1);
        }

        /// <summary>Whether the flag is hidden, or fading out, on this player's screen.</summary>
        public bool IsFlagHidden() { return flagHidden; }

        /// <summary>One frame of the fade; queues the next while it isn't done.</summary>
        public void _StepFlagFade()
        {
            flagStepQueued = false;
            if (flag == null) return;   // the flag was removed mid-fade: nothing left to fade
            StepFlagFade(Time.deltaTime);
            if (flagShowing == (flagHidden ? 0f : 1f)) return;
            flagStepQueued = true;
            SendCustomEventDelayedFrames(nameof(_StepFlagFade), 1);
        }

        /// <summary>Fade the flag this many seconds further toward where it is heading.</summary>
        public void StepFlagFade(float seconds)
        {
            if (flag == null) return;
            flagShowing = FadedFlag(flagShowing, flagHidden, flagFadeMaterial != null ? seconds : FlagFadeSeconds);
            GatherFlagParts();
            int look = flagShowing >= 1f ? FlagLookOwn : flagShowing <= 0f ? FlagLookOff : FlagLookFading;
            if (look != flagLook)
            {
                flagLook = look;
                flagBlock.Clear();
                for (int i = 0; i < flagParts.Length; i++)
                {
                    Renderer r = flagParts[i];
                    if (r == null) continue;
                    r.sharedMaterials = look == FlagLookFading ? flagFadeMaterials[i] : flagOwnMaterials[i];
                    r.SetPropertyBlock(flagBlock);
                    r.enabled = look != FlagLookOff;
                }
            }
            if (look != FlagLookFading) return;
            flagBlock.SetColor("_Color", new Color(1f, 1f, 1f, flagShowing));
            foreach (Renderer r in flagParts)
            {
                if (r != null) r.SetPropertyBlock(flagBlock);
            }
        }

        private void GatherFlagParts()
        {
            if (flagParts != null) return;
            flagBlock = new MaterialPropertyBlock();
            Renderer[] all = flag.GetComponentsInChildren<Renderer>(true);
            int count = 0;
            foreach (Renderer r in all)
            {
                if (r.enabled) count++;
            }
            flagParts = new Renderer[count];
            flagOwnMaterials = new Material[count][];
            flagFadeMaterials = new Material[count][];
            int n = 0;
            foreach (Renderer r in all)
            {
                if (!r.enabled) continue;
                flagParts[n] = r;
                Material[] own = r.sharedMaterials;
                Material[] fading = new Material[own.Length];
                for (int s = 0; s < fading.Length; s++) fading[s] = flagFadeMaterial;
                flagOwnMaterials[n] = own;
                flagFadeMaterials[n] = fading;
                n++;
            }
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
