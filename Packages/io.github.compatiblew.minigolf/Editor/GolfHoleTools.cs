using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Compatible.MiniGolf.Editor
{
    /// <summary>The course and hole inspector buttons: Add Hole, Add Hazard, Snap to surface.</summary>
    public static class GolfHoleTools
    {
        private const int IgnoreRaycastLayer = 2;
        /// <summary>How far above the Scene view's focus point Add Hole looks for the surface.</summary>
        private const float FocusSearchHeight = 2f;
        /// <summary>How far above a tee or cup Snap to surface looks: enough for one sunk into the green, not enough to reach a roof.</summary>
        private const float SnapSearchHeight = 0.1f;

        /// <summary>
        /// Add a hole's working parts (tee, cup with flag, bounds, tee panel) as the course's last
        /// hole, on the surface under a point. The tee and cup are then each snapped to the surface
        /// below them.
        /// </summary>
        public static GolfHole AddHole(GolfCourse course, Vector3 point)
        {
            Undo.SetCurrentGroupName("Add Hole");
            int group = Undo.GetCurrentGroup();
            GameObject go = MiniGolfPrefabs.Instantiate(MiniGolfPrefabs.Hole, course.transform, "Add Hole");
            var hole = go.GetComponent<GolfHole>();
            MiniGolfPrefabs.KeepPlayValuesInScene(hole);
            // The focus point often sits a little under the geometry it frames, so look from higher up.
            go.transform.position = SurfaceBelow(point, FocusSearchHeight, out Vector3 surface)
                ? surface
                : new Vector3(point.x, course.transform.position.y, point.z);
            MiniGolfPrefabs.RecordOverride(go.transform);
            SnapToSurface(hole);
            GolfRefresh.RefreshAll();
            Undo.CollapseUndoOperations(group);
            return hole;
        }

        /// <summary>Add a hazard trigger box at the middle of the hole and list it in the hole's hazards.</summary>
        public static Collider AddHazard(GolfHole hole)
        {
            Undo.SetCurrentGroupName("Add Hazard");
            int group = Undo.GetCurrentGroup();
            var go = new GameObject("Hazard");
            go.layer = IgnoreRaycastLayer; // never blocks interact or pickup rays
            Undo.RegisterCreatedObjectUndo(go, "Add Hazard");
            go.transform.SetParent(hole.transform, false);
            Vector3 middle = hole.tee != null && hole.cup != null ? (hole.tee.position + hole.cup.position) / 2f : hole.transform.position;
            go.transform.position = middle;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(0.6f, 0.3f, 0.6f);
            box.center = new Vector3(0f, 0.1f, 0f);

            Undo.RecordObject(hole, "Add Hazard");
            hole.hazards = (hole.hazards ?? new Collider[0]).Where(h => h != null).Append(box).ToArray();
            GolfRefresh.Commit(hole);
            Undo.CollapseUndoOperations(group);
            return box;
        }

        /// <summary>
        /// Drop the hole's tee and cup onto the surface below each of them. A cup on a piece made
        /// for one (the Dished Cup) goes to the piece's cup spot, the centre of its dish.
        /// </summary>
        public static void SnapToSurface(GolfHole hole)
        {
            if (hole.tee != null) SnapToSurface(hole.tee);
            if (hole.cup != null) SnapToCup(hole.cup);
        }

        /// <summary>Move a marker onto the surface below it (or just above it). False when there is none.</summary>
        public static bool SnapToSurface(Transform marker)
        {
            if (!SurfaceBelow(marker.position, SnapSearchHeight, out Vector3 surface)) return false;
            return MoveTo(marker, surface);
        }

        /// <summary>
        /// Move a cup onto the surface below it, or, when that surface is a piece with a cup spot,
        /// onto the spot. False when there is no surface.
        /// </summary>
        private static bool SnapToCup(Transform cup)
        {
            if (!SurfaceBelow(cup.position, SnapSearchHeight, out Vector3 surface, out Collider hit)) return false;
            Transform spot = CupSpotOf(hit);
            return MoveTo(cup, spot != null ? spot.position : surface);
        }

        /// <summary>The cup spot of the piece a collider is part of (its own object or the piece's root), or null.</summary>
        private static Transform CupSpotOf(Collider surface)
        {
            Transform own = surface.transform;
            Transform spot = own.Find(MiniGolfPrefabs.Pieces.CupSpot);
            if (spot == null && own.parent != null) spot = own.parent.Find(MiniGolfPrefabs.Pieces.CupSpot);
            return spot;
        }

        private static bool MoveTo(Transform marker, Vector3 surface)
        {
            if (marker.position == surface) return true;
            Undo.RecordObject(marker, "Snap to surface");
            marker.position = surface;
            MiniGolfPrefabs.RecordOverride(marker);
            return true;
        }

        /// <summary>The Scene view's focus point, or the fallback when no Scene view is open.</summary>
        public static Vector3 SceneFocusPoint(Vector3 fallback)
        {
            SceneView view = SceneView.lastActiveSceneView;
            return view != null ? view.pivot : fallback;
        }

        /// <summary>
        /// The first solid surface below a point, looking from <paramref name="searchFrom"/> metres
        /// above it (so a marker sunk just under the surface still finds it) down to
        /// <paramref name="searchDepth"/> metres below it. Triggers, balls and Ignore Raycast objects
        /// aren't surfaces.
        /// </summary>
        public static bool SurfaceBelow(Vector3 point, float searchFrom, out Vector3 surface, float searchDepth = 50f)
        {
            return SurfaceBelow(point, searchFrom, out surface, out Collider _, searchDepth);
        }

        /// <summary>The first solid surface below a point (see above), and the collider it is on (null when there is none).</summary>
        private static bool SurfaceBelow(Vector3 point, float searchFrom, out Vector3 surface, out Collider collider, float searchDepth = 50f)
        {
            Physics.SyncTransforms();   // newly placed colliders aren't raycastable until synced
            int mask = ~(1 << IgnoreRaycastLayer);
            int ballLayer = LayerMask.NameToLayer(MiniGolfSetup.BallLayerName);
            if (ballLayer >= 0) mask &= ~(1 << ballLayer);
            if (Physics.Raycast(point + Vector3.up * searchFrom, Vector3.down, out RaycastHit hit, searchFrom + searchDepth, mask, QueryTriggerInteraction.Ignore))
            {
                surface = hit.point;
                collider = hit.collider;
                return true;
            }
            surface = point;
            collider = null;
            return false;
        }
    }
}
