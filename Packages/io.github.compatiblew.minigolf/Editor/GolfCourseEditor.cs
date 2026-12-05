using System.Collections.Generic;
using System.Linq;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDKBase.Editor.BuildPipeline;

namespace Compatible.MiniGolf.Editor
{
    /// <summary>Course inspector: Add Hole. Holes are numbered automatically.</summary>
    [CustomEditor(typeof(GolfCourse))]
    public class GolfCourseEditor : UnityEditor.Editor
    {
        private void OnEnable()
        {
            // A course added by hand gets its Course ID as soon as it is shown.
            foreach (Object selected in targets) GolfRefresh.EnsureCourseId(selected as GolfCourse);
        }

        public override void OnInspectorGUI()
        {
            if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target)) return;
            var course = (GolfCourse)target;

            GolfCourse twin = GolfRefresh.CourseWithSameId(course);
            if (twin != null)
            {
                // The validator's Fix guesses that the later course in the Hierarchy is the copy;
                // this lets the creator say which one it is.
                EditorGUILayout.HelpBox("'" + twin.courseName + "' has the same Course ID: one was copied from the other. " +
                    "If this course is the copy, give it a new Course ID. Players' saved rounds and personal bests stay with the other one.", MessageType.Error);
                if (GUILayout.Button("This Is the Copy: Give It a New Course ID")) GolfRefresh.GiveNewCourseId(course);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Holes: " + course.GetHoleCount() + "   Par: " + course.GetTotalPar(), EditorStyles.boldLabel);
            if (GUILayout.Button(new GUIContent("Add Hole", "Adds a tee, a cup with its flag, a bounds box and a tee panel on the surface under the Scene view's focus point. Build the hole's look around them.")))
            {
                GolfHole hole = GolfHoleTools.AddHole(course, GolfHoleTools.SceneFocusPoint(course.transform.position));
                Selection.activeGameObject = hole.gameObject;
            }
            EditorGUILayout.Space();
            EditorGUI.BeginChangeCheck();
            base.OnInspectorGUI();
            if (EditorGUI.EndChangeCheck()) GolfRefresh.RefreshCourse(course);
        }
    }

    /// <summary>Hole inspector: Add Hazard and Snap to surface.</summary>
    [CustomEditor(typeof(GolfHole))]
    public class GolfHoleEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target)) return;
            var hole = (GolfHole)target;

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Add Hazard", "Adds a hazard trigger box to this hole. Resize it with the Box Collider's Edit Collider button.")))
                {
                    Collider hazard = GolfHoleTools.AddHazard(hole);
                    Selection.activeGameObject = hazard.gameObject;
                }
                if (GUILayout.Button(new GUIContent("Snap to surface", "Drops the tee and the cup onto the surface below each of them. A cup on a Dished Cup goes to the centre of its dish.")))
                {
                    GolfHoleTools.SnapToSurface(hole);
                }
            }
            EditorGUILayout.Space();
            EditorGUI.BeginChangeCheck();
            base.OnInspectorGUI();
            if (EditorGUI.EndChangeCheck() && hole.course != null) GolfRefresh.RefreshCourse(hole.course);
        }
    }

    [CustomEditor(typeof(GolfManager))]
    public class GolfManagerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target)) return;
            if (GUILayout.Button("Validate")) MiniGolfValidator.ValidateMenu();
            EditorGUILayout.Space();
            base.OnInspectorGUI();
        }
    }

    /// <summary>
    /// Keeps the course and hole lists, hole numbers and panel titles in step with the hierarchy,
    /// so a creator never presses Refresh: on every hierarchy change and before every build.
    /// </summary>
    [InitializeOnLoad]
    public static class GolfRefresh
    {
        private static bool scheduled;

        static GolfRefresh()
        {
            EditorApplication.hierarchyChanged += ScheduleRefresh;
        }

        private static void ScheduleRefresh()
        {
            if (scheduled) return;
            scheduled = true;
            EditorApplication.delayCall += () =>
            {
                scheduled = false;
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (PrefabStageUtility.GetCurrentPrefabStage() != null) return;
                RefreshAll();
            };
        }

        /// <summary>
        /// Bring every list and link in the open scenes up to date. Changes only what is out of
        /// step, so running it when nothing changed leaves the scene untouched. These are derived
        /// values, so they stay off the undo stack (an undo would only restore a stale list).
        /// </summary>
        public static void RefreshAll()
        {
            GolfManager[] managers = Object.FindObjectsOfType<GolfManager>(true);
            GolfCourse[] courses = Object.FindObjectsOfType<GolfCourse>(true)
                .OrderBy(c => HierarchyOrder(c.transform)).ToArray();
            foreach (GolfCourse c in courses) RefreshCourse(c);
            GolfManager manager = managers.Length > 0 ? managers[0] : null;
            foreach (GolfManager m in managers)
            {
                if (SameItems(m.courses, courses)) continue;
                m.courses = courses;
                Commit(m);
            }
            if (manager == null) return;

            foreach (GolfPlayerKit kit in Object.FindObjectsOfType<GolfPlayerKit>(true))
            {
                if (kit.manager != null) continue;
                kit.manager = manager;
                Commit(kit);
            }
            foreach (GolfPanel panel in Object.FindObjectsOfType<GolfPanel>(true))
            {
                if (panel.manager != null) continue;
                panel.manager = manager;
                Commit(panel);
            }
            foreach (GolfScoreboard board in Object.FindObjectsOfType<GolfScoreboard>(true))
            {
                if (board.manager != null) continue;
                board.manager = manager;
                Commit(board);
            }
        }

        /// <summary>
        /// Give a course its permanent Course ID if it has none yet; one it has is never changed.
        /// A course inside a prefab asset (or open in prefab mode) is left without one, so
        /// that each instance placed in a scene gets its own.
        /// </summary>
        public static void EnsureCourseId(GolfCourse course)
        {
            if (course == null || !string.IsNullOrEmpty(course.courseId)) return;
            if (EditorUtility.IsPersistent(course) || PrefabStageUtility.GetPrefabStage(course.gameObject) != null) return;
            Undo.RecordObject(course, "Assign Course ID");
            course.courseId = System.Guid.NewGuid().ToString("N");
            Commit(course);
        }

        /// <summary>
        /// Give a course copied from another a new Course ID, so players' saves on the copy start
        /// afresh. The validator's Fix for duplicate Course IDs.
        /// </summary>
        public static void GiveNewCourseId(GolfCourse course)
        {
            Undo.RecordObject(course, "New Course ID");
            course.courseId = "";
            EnsureCourseId(course);
        }

        /// <summary>Another course in the open scenes with this course's Course ID, or null.</summary>
        public static GolfCourse CourseWithSameId(GolfCourse course)
        {
            if (string.IsNullOrEmpty(course.courseId)) return null;
            return Object.FindObjectsOfType<GolfCourse>(true).FirstOrDefault(c => c != course && c.courseId == course.courseId);
        }

        /// <summary>
        /// True when the course's hole list, hole numbers and links match the hierarchy, so
        /// <see cref="RefreshCourse"/> would change none of them.
        /// </summary>
        public static bool HoleListUpToDate(GolfCourse course)
        {
            GolfHole[] holes = course.GetComponentsInChildren<GolfHole>(true);
            if (!SameItems(course.holes, holes)) return false;
            for (int i = 0; i < holes.Length; i++)
                if (holes[i].course != course || holes[i].holeIndex != i) return false;
            return true;
        }

        /// <summary>Holes = child GolfHoles in hierarchy order; number them and title their panels.</summary>
        public static void RefreshCourse(GolfCourse course)
        {
            EnsureCourseId(course);
            GolfHole[] holes = course.GetComponentsInChildren<GolfHole>(true);
            if (!SameItems(course.holes, holes))
            {
                course.holes = holes;
                Commit(course);
            }
            for (int i = 0; i < holes.Length; i++)
            {
                GolfHole hole = holes[i];
                if (hole.course != course || hole.holeIndex != i)
                {
                    hole.course = course;
                    hole.holeIndex = i;
                    Commit(hole);
                }
                string wanted = "Hole " + (i + 1);
                if (hole.gameObject.name.StartsWith("Hole") && hole.gameObject.name != wanted)
                {
                    hole.gameObject.name = wanted;
                    EditorUtility.SetDirty(hole.gameObject);
                    MiniGolfPrefabs.RecordOverride(hole.gameObject);
                }

                string title = "Hole " + (i + 1) + "   Par " + hole.par + (hole.holeName.Length > 0 ? "\n<size=70%>" + hole.holeName + "</size>" : "");
                foreach (GolfPanel panel in hole.GetComponentsInChildren<GolfPanel>(true))
                    if (panel.course == null) SetTitle(panel, title);
            }
            string courseTitle = "<b>" + course.courseName + "</b>  <size=70%>(" + holes.Length + (holes.Length == 1 ? " hole" : " holes") + ")</size>";
            foreach (GolfPanel panel in course.GetComponentsInChildren<GolfPanel>(true))
                if (panel.course == course) SetTitle(panel, courseTitle);
        }

        private static void SetTitle(GolfPanel panel, string title)
        {
            if (panel.titleText == null || panel.titleText.text == title) return;
            panel.titleText.text = title;
            EditorUtility.SetDirty(panel.titleText);
            MiniGolfPrefabs.RecordOverride(panel.titleText);
        }

        /// <summary>Change a U# behaviour as one undoable edit, and save it (see <see cref="Commit"/>).</summary>
        public static void Edit(UdonSharpBehaviour b, string undoName, System.Action change)
        {
            Undo.RecordObject(b, undoName);
            change();
            Commit(b);
        }

        /// <summary>Save an edit to a U# behaviour, in a scene object or a prefab instance.</summary>
        public static void Commit(UdonSharpBehaviour b)
        {
            if (UdonSharpEditorUtility.GetBackingUdonBehaviour(b) != null) UdonSharpEditorUtility.CopyProxyToUdon(b);
            EditorUtility.SetDirty(b);
            MiniGolfPrefabs.RecordOverride(b);
        }

        internal static bool SameItems<T>(T[] a, T[] b) where T : Object
        {
            if (a == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>Sorts objects the way the Hierarchy window lists them.</summary>
        internal static string HierarchyOrder(Transform t)
        {
            string key = "";
            for (; t != null; t = t.parent) key = t.GetSiblingIndex().ToString("D5") + "/" + key;
            return key;
        }
    }

    /// <summary>
    /// Before every VRChat build or upload: bring the lists up to date and run the validator.
    /// Errors block the build, after a dialog that offers to fix the ones that have a Fix. A build
    /// that goes ahead takes the courses' layouts, kept if it succeeds and is uploaded.
    /// </summary>
    public class GolfRefreshBeforeBuild : IVRCSDKBuildRequestedCallback
    {
        public int callbackOrder => 0;

        public bool OnBuildRequested(VRCSDKRequestedBuildType requestedBuildType)
        {
            if (requestedBuildType != VRCSDKRequestedBuildType.Scene) return true;
            if (!MiniGolfValidator.CheckBeforeBuild(OfferFix, Blocked)) return false;
            UploadedLayouts.BuildRequested();   // kept only if this build succeeds and is uploaded
            return true;
        }

        private static bool OfferFix(IReadOnlyList<MiniGolfValidator.Issue> errors)
        {
            if (Application.isBatchMode) return false;
            int fixable = errors.Count(i => i.HasFix);
            string text = Summary(errors) + "\n\n" + (fixable == errors.Count
                ? "Fix can fix " + (errors.Count == 1 ? "it" : "all of them") + "."
                : "Fix can fix " + fixable + " of them; the rest you fix yourself.");
            return EditorUtility.DisplayDialog("VRC Mini Golf: problems block the build", text, "Fix", "Cancel build");
        }

        private static void Blocked(IReadOnlyList<MiniGolfValidator.Issue> errors)
        {
            if (Application.isBatchMode) return;
            if (!EditorUtility.DisplayDialog("VRC Mini Golf: problems block the build",
                    Summary(errors) + "\n\nFix them, then build again.", "Show problems", "OK")) return;
            MiniGolfValidatorWindow.Open();
        }

        private static string Summary(IReadOnlyList<MiniGolfValidator.Issue> errors)
        {
            const int shown = 6;
            string text = (errors.Count == 1 ? "1 problem blocks" : errors.Count + " problems block") + " the build (all are listed in the Console):\n"
                + string.Join("\n", errors.Take(shown).Select(i => "• " + i.Message));
            if (errors.Count > shown) text += "\n• …and " + (errors.Count - shown) + " more.";
            return text;
        }
    }
}
