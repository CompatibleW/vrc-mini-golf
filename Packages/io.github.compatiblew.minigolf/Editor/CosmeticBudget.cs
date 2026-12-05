using UnityEngine;

namespace Compatible.MiniGolf.Editor
{
    /// <summary>
    /// What a cosmetic's art costs to draw, against the published budget's trail allowance: 1 draw
    /// call and at most 200 triangles per kit, on a Quest 2 at 72 Hz.
    /// </summary>
    public static class CosmeticBudget
    {
        public const int TrailAllowanceDrawCalls = 1;
        public const int TrailAllowanceTriangles = 200;

        /// <summary>The frame rate the budget is set at (a Quest 2): a trail gains at most one point a frame.</summary>
        public const float BudgetFrameRate = 72f;

        /// <summary>The fastest a ball moves on screen: the hardest putt (the manager's default), replayed at its fastest catch-up.</summary>
        public const float FastestBallSpeed = 8f * GolfBall.FastestReplay;

        /// <summary>The draw calls some art adds: one per material on each of its renderers.</summary>
        public static int DrawCalls(GameObject art)
        {
            if (art == null) return 0;
            int calls = 0;
            foreach (Renderer r in art.GetComponentsInChildren<Renderer>(true)) calls += r.sharedMaterials.Length;
            return calls;
        }

        /// <summary>
        /// The most triangles some art can draw at once: its meshes, and each trail at its longest
        /// (as many points as it can gain over its time, from the frame rate or the fastest ball).
        /// </summary>
        public static int MostTriangles(GameObject art)
        {
            if (art == null) return 0;
            int triangles = 0;
            foreach (MeshFilter f in art.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh != null) triangles += f.sharedMesh.triangles.Length / 3;
            foreach (TrailRenderer t in art.GetComponentsInChildren<TrailRenderer>(true))
                triangles += TrailTriangles(t.time, t.minVertexDistance, t.numCornerVertices, t.numCapVertices);
            return triangles;
        }

        /// <summary>
        /// The most triangles a trail draws: two per segment between its points, plus its rounded
        /// corners and caps. It gains a point each frame the ball has moved minVertexDistance, and
        /// drops each after time seconds.
        /// </summary>
        public static int TrailTriangles(float time, float minVertexDistance, int cornerVertices, int capVertices)
        {
            float perSecond = minVertexDistance > 0f ? Mathf.Min(BudgetFrameRate, FastestBallSpeed / minVertexDistance) : BudgetFrameRate;
            int points = Mathf.CeilToInt(Mathf.Max(0f, time) * perSecond) + 1;
            int segments = points - 1;
            return 2 * segments + Mathf.Max(0, points - 2) * Mathf.Max(0, cornerVertices) + 2 * Mathf.Max(0, capVertices);
        }
    }
}
