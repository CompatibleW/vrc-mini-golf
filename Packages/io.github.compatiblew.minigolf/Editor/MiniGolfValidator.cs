using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Components;
using Object = UnityEngine.Object;

namespace Compatible.MiniGolf.Editor
{
    /// <summary>
    /// The validator: checks the open scenes' mini golf setup and returns a list of issues. It runs
    /// from Tools > VRC Mini Golf > Validate Scene, the manager's Validate button and before every
    /// VRChat build or upload, where errors block (see <see cref="CheckBeforeBuild"/>).
    /// </summary>
    public static class MiniGolfValidator
    {
        public enum Severity { Error, Warning }

        /// <summary>One problem: how bad it is, its stable name, what's wrong and what to do, where, and its Fix if it has one.</summary>
        public sealed class Issue
        {
            public Severity Severity { get; }
            /// <summary>Short and stable (for example <c>collider-not-trigger</c>): the issue's entry in the Validator reference.</summary>
            public string Name { get; }
            /// <summary>The problem and how to fix it, in plain words.</summary>
            public string Message { get; }
            /// <summary>The object at fault, or null for a project-wide problem.</summary>
            public Object Target { get; }
            /// <summary>The one-click fix, or null when the problem has no single right fix.</summary>
            public Action Fix { get; }

            public bool IsError => Severity == Severity.Error;
            public bool HasFix => Fix != null;

            internal Issue(Severity severity, string name, string message, Object target, Action fix)
            {
                Severity = severity;
                Name = name;
                Message = message;
                Target = target;
                Fix = fix;
            }

            public override string ToString() => Name + ": " + Message;
        }

        /// <summary>Every issue's stable name. They never change, so each can have its own entry in the Validator reference.</summary>
        public static class Names
        {
            public const string NoManager = "no-manager";
            public const string MoreThanOneManager = "more-than-one-manager";
            public const string ProjectNotSetUp = "project-not-set-up";
            public const string NoKitTemplate = "no-kit-template";
            public const string KitNotPlayerObject = "kit-not-player-object";
            public const string KitWithoutBall = "kit-without-ball";
            public const string BallWrongLayer = "ball-wrong-layer";
            public const string KitWithoutPutter = "kit-without-putter";
            public const string PutterOutsideKit = "putter-outside-kit";
            public const string PutterNotSynced = "putter-not-synced";
            public const string PutterWithoutFace = "putter-without-face";
            public const string KitWrongManager = "kit-wrong-manager";
            public const string NoCourses = "no-courses";
            public const string StaleLists = "stale-lists";
            public const string CourseWithoutId = "course-without-id";
            public const string DuplicateCourseId = "duplicate-course-id";
            public const string LayoutVersionBelowOne = "layout-version-below-1";
            public const string LayoutChanged = "layout-changed";
            public const string CourseWithoutHoles = "course-without-holes";
            public const string CourseWithoutPutterRack = "course-without-putter-rack";
            public const string ParBelowOne = "par-below-1";
            public const string HoleWithoutTee = "hole-without-tee";
            public const string HoleWithoutCup = "hole-without-cup";
            public const string NoSurfaceUnderTee = "no-surface-under-tee";
            public const string TeeAboveSurface = "tee-above-surface";
            public const string NoSurfaceUnderCup = "no-surface-under-cup";
            public const string CupAboveSurface = "cup-above-surface";
            public const string EmptyBoundsSlot = "empty-bounds-slot";
            public const string ColliderNotTrigger = "collider-not-trigger";
            public const string TeeOutOfBounds = "tee-out-of-bounds";
            public const string CupOutOfBounds = "cup-out-of-bounds";
            public const string ColliderWithoutSurface = "collider-without-surface";
            public const string PanelWithoutManager = "panel-without-manager";
            public const string ScoreboardWithoutManager = "scoreboard-without-manager";
            public const string ScoreboardWithoutCourse = "scoreboard-without-course";
            public const string ScoreboardWithoutText = "scoreboard-without-text";

            /// <summary>All the stable names: what the Validator reference (#48) must cover, entry by entry.</summary>
            public static readonly IReadOnlyList<string> All = typeof(Names)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.IsLiteral && f.FieldType == typeof(string))
                .Select(f => (string)f.GetRawConstantValue())
                .ToArray();
        }

        /// <summary>How far above the surface a tee or cup may sit before the validator warns.</summary>
        private const float MaxGap = 0.03f;

        [MenuItem("Tools/VRC Mini Golf/Validate Scene", priority = 21)]
        public static void ValidateMenu()
        {
            MiniGolfValidatorWindow.Open();
        }

        /// <summary>The issues found so far.</summary>
        private sealed class Report
        {
            public readonly List<Issue> Issues = new List<Issue>();

            public void Error(string name, string message, Object target, Action fix = null) =>
                Issues.Add(new Issue(Severity.Error, name, message, target, fix));

            public void Warning(string name, string message, Object target, Action fix = null) =>
                Issues.Add(new Issue(Severity.Warning, name, message, target, fix));
        }

        /// <summary>
        /// Every problem in the open scenes, errors and warnings, without changing anything. A
        /// scene with no mini golf in it has none.
        /// </summary>
        public static List<Issue> Validate()
        {
            var report = new Report();
            if (!HasMiniGolf()) return report.Issues;
            Physics.SyncTransforms();   // newly built colliders aren't raycastable until synced

            GolfManager[] managers = InHierarchyOrder<GolfManager>();
            if (managers.Length == 0)
            {
                GolfCourse course = InHierarchyOrder<GolfCourse>().FirstOrDefault();
                if (course != null)
                    report.Error(Names.NoManager, "There are courses but no golf manager (GolfManager). Fix adds one, with the Player Kit template.",
                        course, () => MiniGolfInstaller.AddManagerToScene());
                else
                    report.Error(Names.NoManager, "There are mini golf objects but no golf manager (GolfManager). Delete them, or use Tools > VRC Mini Golf > Add to Scene to add a working course.",
                        Object.FindObjectOfType<GolfPlayerKit>(true) ?? (Object)Object.FindObjectOfType<GolfPanel>(true) ?? Object.FindObjectOfType<GolfScoreboard>(true));
                return report.Issues;
            }
            if (managers.Length > 1)
                report.Error(Names.MoreThanOneManager, "There is more than one golf manager (GolfManager). Delete all but one.", managers[1]);
            GolfManager m = managers[0];

            List<string> pending = MiniGolfSetup.PendingProjectChanges();
            if (pending.Count > 0)
                report.Error(Names.ProjectNotSetUp, "The project isn't set up for VRC Mini Golf. Fix makes these changes: " + string.Join(" ", pending),
                    null, () => MiniGolfSetup.SetUpProject());

            CheckKit(m, report);
            CheckCourses(m, report);
            CheckPanels(m, report);
            return report.Issues;
        }

        private static void CheckKit(GolfManager m, Report report)
        {
            GolfPlayerKit kit = m.kitTemplate;
            if (kit == null)
            {
                GolfPlayerKit[] kits = InHierarchyOrder<GolfPlayerKit>();
                if (kits.Length > 1)
                    report.Error(Names.NoKitTemplate, "The golf manager has no Player Kit template, and the scene has more than one Player Kit. Keep one and set it as the manager's Kit Template.", m);
                else
                    report.Error(Names.NoKitTemplate, kits.Length == 1
                            ? "The golf manager has no Player Kit template. Fix sets it to the Player Kit '" + kits[0].name + "'."
                            : "The golf manager has no Player Kit template. Fix adds one from the package's prefab.",
                        m, () => MiniGolfInstaller.EnsureKitTemplate(m));
                return;
            }

            if (kit.GetComponent<VRCPlayerObject>() == null)
                report.Error(Names.KitNotPlayerObject, "The Player Kit has no VRCPlayerObject, so players won't each get their own. Fix adds it.", kit,
                    () => Undo.AddComponent<VRCPlayerObject>(kit.gameObject));

            int layer = LayerMask.NameToLayer(MiniGolfSetup.BallLayerName);
            if (kit.ball == null)
            {
                GolfBall only = OnlyOneInside<GolfBall>(kit);
                report.Error(Names.KitWithoutBall, only != null
                        ? "The Player Kit has no ball. Fix sets it to '" + only.name + "', the ball inside the kit."
                        : "The Player Kit has no ball. Set its Ball to the GolfBall inside the kit.",
                    kit, only != null ? () => GolfRefresh.Edit(kit, "Set kit ball", () => kit.ball = only) : (Action)null);
            }
            else if (layer >= 0 && kit.ball.gameObject.layer != layer)
            {
                GameObject ball = kit.ball.gameObject;
                report.Error(Names.BallWrongLayer, "The ball isn't on the " + MiniGolfSetup.BallLayerName + " layer, so it can hit players. Fix moves it there.", ball,
                    () =>
                    {
                        Undo.RecordObject(ball, "Set ball layer");
                        ball.layer = LayerMask.NameToLayer(MiniGolfSetup.BallLayerName);
                        MiniGolfPrefabs.RecordOverride(ball);
                    });
            }

            if (kit.putter == null)
            {
                GolfPutter only = OnlyOneInside<GolfPutter>(kit);
                report.Error(Names.KitWithoutPutter, only != null
                        ? "The Player Kit has no putter. Fix sets it to '" + only.name + "', the putter inside the kit."
                        : "The Player Kit has no putter. Set its Putter to the GolfPutter inside the kit.",
                    kit, only != null ? () => GolfRefresh.Edit(kit, "Set kit putter", () => kit.putter = only) : (Action)null);
            }
            else
            {
                GolfPutter putter = kit.putter;
                if (!putter.transform.IsChildOf(kit.transform))
                    report.Error(Names.PutterOutsideKit, "The putter is outside the Player Kit, so players won't each get their own. Move it inside the kit, or set the kit's Putter to the one inside it.", putter);
                if (putter.GetComponent<VRCObjectSync>() == null)
                    report.Warning(Names.PutterNotSynced, "The putter has no VRCObjectSync, so other players won't see it move. Fix adds it.", putter,
                        () => Undo.AddComponent<VRCObjectSync>(putter.gameObject));
                if (putter.face == null)
                    report.Error(Names.PutterWithoutFace, "The putter has no face marker, so it can't putt. Set its Face to the transform at the centre of the putter's face, pointing the way it hits.", putter);
            }

            if (kit.manager != m)
                report.Error(Names.KitWrongManager, "The Player Kit isn't linked to the golf manager. Fix links it.", kit,
                    () => GolfRefresh.Edit(kit, "Link kit to manager", () => kit.manager = m));
        }

        private static void CheckCourses(GolfManager m, Report report)
        {
            GolfCourse[] courses = InHierarchyOrder<GolfCourse>();
            if (courses.Length == 0)
            {
                // No Fix: adding a course and deleting the manager are both right.
                report.Error(Names.NoCourses, "There are no courses. Use Tools > VRC Mini Golf > Add to Scene to add one, or delete the golf manager.", m);
                return;
            }
            if (!GolfRefresh.SameItems(m.courses, courses))
                report.Error(Names.StaleLists, "The golf manager's list of courses is out of date. Fix refreshes it.", m, GolfRefresh.RefreshAll);

            Dictionary<string, LayoutFingerprint.CourseLayout> uploadedLayouts = UploadedLayouts.InWorld(UploadedLayouts.SceneWorldId());
            var ids = new Dictionary<string, GolfCourse>();
            var reportedWithoutSurface = new HashSet<Collider>();   // each reported once, even inside two holes
            foreach (GolfCourse c in courses)
            {
                if (string.IsNullOrEmpty(c.courseId))
                    report.Error(Names.CourseWithoutId, "Course '" + c.courseName + "' has no Course ID, so players' rounds and personal bests on it can't be saved. Fix gives it one.", c,
                        () => GolfRefresh.EnsureCourseId(c));
                else if (ids.TryGetValue(c.courseId, out GolfCourse first))
                    // A copy usually sits below its original, so the later course is taken as the copy.
                    report.Error(Names.DuplicateCourseId, "Courses '" + first.courseName + "' and '" + c.courseName + "' have the same Course ID (one was copied from the other), so they would share players' saved rounds and personal bests. " +
                        "Fix gives '" + c.courseName + "' a new Course ID. If '" + c.courseName + "' is the original, use the button in '" + first.courseName + "''s inspector instead.", c,
                        () => GolfRefresh.GiveNewCourseId(c));
                else ids.Add(c.courseId, c);

                if (c.layoutVersion < 1)
                    report.Error(Names.LayoutVersionBelowOne, "Course '" + c.courseName + "' has a layout version below 1. Fix sets it to 1.", c,
                        () => GolfRefresh.Edit(c, "Set layout version", () => c.layoutVersion = 1));
                CheckLayoutSinceUpload(c, uploadedLayouts, report);

                if (c.putterRack == null)
                    // No Fix: the rack belongs to the course's start station, which may be missing or moved.
                    report.Error(Names.CourseWithoutPutterRack, "Course '" + c.courseName + "' has no putter rack, so players' putters have nowhere to rest between rounds and no rack to start a round from. " +
                        "Set the course's Putter Rack to the Putter Rack in its start station (add a Start Station from the package's prefabs if it has none).", c);

                if (!GolfRefresh.HoleListUpToDate(c))
                    report.Error(Names.StaleLists, "Course '" + c.courseName + "''s list of holes is out of date. Fix refreshes it.", c, GolfRefresh.RefreshAll);
                if (c.GetHoleCount() == 0)
                {
                    report.Error(Names.CourseWithoutHoles, "Course '" + c.courseName + "' has no holes. Use Add Hole in the course's inspector, or delete the course.", c);
                    continue;
                }
                for (int i = 0; i < c.holes.Length; i++)
                    if (c.holes[i] != null) CheckHole(c.holes[i], c.courseName + " hole " + (i + 1), report, reportedWithoutSurface);
            }
        }

        /// <summary>
        /// Warns when the course's holes changed since its last upload and its layout version
        /// wasn't raised. Only the creator knows whether players' saves still fit, so the warning
        /// never blocks and nothing raises the version unless they press Fix.
        /// </summary>
        private static void CheckLayoutSinceUpload(GolfCourse c, Dictionary<string, LayoutFingerprint.CourseLayout> uploadedLayouts, Report report)
        {
            if (string.IsNullOrEmpty(c.courseId) || !uploadedLayouts.TryGetValue(c.courseId, out LayoutFingerprint.CourseLayout uploaded)) return;
            string change = LayoutFingerprint.ChangeSinceUpload(uploaded, LayoutFingerprint.Of(c));
            if (change == null) return;
            int raised = uploaded.layoutVersion + 1;
            report.Warning(Names.LayoutChanged, "Course '" + c.courseName + "' has changed since its last upload (" + change + ") without its layout version being raised, so players keep their saved rounds and personal bests on it. " +
                "If those no longer fit the holes, raise the layout version, which resets them when you upload: Fix raises it to " + raised + ". If they still fit, upload as it is.", c,
                () => GolfRefresh.Edit(c, "Raise layout version", () => c.layoutVersion = raised));
        }

        private static void CheckHole(GolfHole h, string n, Report report, HashSet<Collider> reportedWithoutSurface)
        {
            CheckSurfaces(h, n, report, reportedWithoutSurface);
            if (h.par < 1) report.Error(Names.ParBelowOne, n + ": par is " + h.par + ". Set it to at least 1.", h);
            if (h.tee == null) report.Error(Names.HoleWithoutTee, n + ": no tee. Set the hole's Tee to the marker where the ball starts.", h);
            if (h.cup == null) report.Error(Names.HoleWithoutCup, n + ": no cup. Set the hole's Cup to the marker at the centre of the cup.", h);
            if (h.tee == null || h.cup == null) return;

            Transform tee = h.tee, cup = h.cup;
            if (!SurfaceBelow(tee.position, out float teeGap))
                report.Error(Names.NoSurfaceUnderTee, n + ": there's no ground under the tee. Move the tee onto the hole's surface.", tee);
            else if (teeGap > MaxGap)
                report.Warning(Names.TeeAboveSurface, n + ": the tee floats " + Mathf.RoundToInt(teeGap * 100f) + " cm above the ground. Fix drops it onto the surface.", tee,
                    () => GolfHoleTools.SnapToSurface(tee));
            if (!SurfaceBelow(cup.position, out float cupGap))
                report.Error(Names.NoSurfaceUnderCup, n + ": there's no green under the cup, so the ball can't reach it. Move the cup onto the hole's green.", cup);
            else if (cupGap > MaxGap)
                report.Warning(Names.CupAboveSurface, n + ": the cup sits " + Mathf.RoundToInt(cupGap * 100f) + " cm above the green, so balls roll under it. Fix drops it onto the surface.", cup,
                    () => GolfHoleTools.SnapToSurface(cup));

            if (h.bounds != null && h.bounds.Length > 0)
            {
                if (h.bounds.Any(b => b == null))
                    report.Error(Names.EmptyBoundsSlot, n + ": the hole's Bounds list has an empty slot. Fix removes it.", h,
                        () => GolfRefresh.Edit(h, "Remove empty bounds slots", () => h.bounds = h.bounds.Where(b => b != null).ToArray()));
                foreach (Collider b in h.bounds)
                    if (b != null && !b.isTrigger) ColliderNotTrigger(b, n + ": bounds collider '" + b.name + "' isn't a trigger, so the ball would hit it.", report);
                if (!h.IsInBounds(tee.position + Vector3.up * MaxGap))
                    report.Error(Names.TeeOutOfBounds, n + ": the tee is outside the hole's bounds, so every putt is out of bounds. Move the tee, or grow the bounds to cover it.", tee);
                if (!h.IsInBounds(cup.position + Vector3.up * MaxGap))
                    report.Error(Names.CupOutOfBounds, n + ": the cup is outside the hole's bounds, so the ball goes out of bounds before it can drop. Move the cup, or grow the bounds to cover it.", cup);
            }
            if (h.hazards != null)
                foreach (Collider z in h.hazards)
                    if (z != null && !z.isTrigger) ColliderNotTrigger(z, n + ": hazard '" + z.name + "' isn't a trigger, so the ball would hit it.", report);
        }

        /// <summary>
        /// Warns about each solid collider inside the hole's bounds that the ball can hit and that
        /// has no surface (physic material): PhysX's default material makes a rail dead. No Fix:
        /// which surface is right (green, wall or bumper) is the creator's call.
        /// </summary>
        private static void CheckSurfaces(GolfHole h, string n, Report report, HashSet<Collider> reported)
        {
            if (h.bounds == null) return;
            int ballLayer = LayerMask.NameToLayer(MiniGolfSetup.BallLayerName);
            int ballHits = ~0;
            if (ballLayer >= 0)
                for (int layer = 0; layer < 32; layer++)
                    if (Physics.GetIgnoreLayerCollision(ballLayer, layer)) ballHits &= ~(1 << layer);
            foreach (Collider b in h.bounds)
            {
                if (b == null || !b.enabled || !b.gameObject.activeInHierarchy) continue;
                foreach (Collider c in CollidersOverlapping(b, ballHits))
                {
                    if (c == b || c.isTrigger || c.sharedMaterial != null || reported.Contains(c)) continue;
                    if (!MostlyInside(c.bounds, b.bounds) || IsKitOrPanel(c)) continue;
                    reported.Add(c);
                    report.Warning(Names.ColliderWithoutSurface, n + ": collider '" + c.name + "' has no surface, so the ball plays off it with Unity's default material " +
                        "(rails go dead, greens grip too hard). Set its Material to the package's Green, Wall or Bumper surface (Runtime/Surfaces).", c);
                }
            }
        }

        /// <summary>The solid colliders on the given layers that overlap a bounds collider (a box exactly, any other shape by its box).</summary>
        private static Collider[] CollidersOverlapping(Collider bounds, int layers)
        {
            if (bounds is BoxCollider box)
            {
                Transform t = box.transform;
                Vector3 halfSize = Vector3.Scale(box.size, t.lossyScale) / 2f;
                halfSize = new Vector3(Mathf.Abs(halfSize.x), Mathf.Abs(halfSize.y), Mathf.Abs(halfSize.z));
                return Physics.OverlapBox(t.TransformPoint(box.center), halfSize, t.rotation, layers, QueryTriggerInteraction.Ignore);
            }
            return Physics.OverlapBox(bounds.bounds.center, bounds.bounds.extents, Quaternion.identity, layers, QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// At least half of the collider lies within the bounds along each horizontal axis: a rail
        /// or obstacle on the hole, not the world's floor under it.
        /// </summary>
        private static bool MostlyInside(Bounds collider, Bounds bounds)
        {
            return MostlyWithin(collider.min.x, collider.max.x, bounds.min.x, bounds.max.x)
                && MostlyWithin(collider.min.z, collider.max.z, bounds.min.z, bounds.max.z);
        }

        private static bool MostlyWithin(float min, float max, float boundsMin, float boundsMax)
        {
            float overlap = Mathf.Min(max, boundsMax) - Mathf.Max(min, boundsMin);
            return overlap >= (max - min) / 2f;
        }

        /// <summary>The kit's and the panels' own colliders: the ball never plays off them.</summary>
        private static bool IsKitOrPanel(Collider c)
        {
            return c.GetComponentInParent<GolfBall>(true) != null || c.GetComponentInParent<GolfPlayerKit>(true) != null
                || c.GetComponentInParent<GolfPanel>(true) != null;
        }

        private static void ColliderNotTrigger(Collider collider, string problem, Report report)
        {
            report.Error(Names.ColliderNotTrigger, problem + " Fix makes it a trigger.", collider, () =>
            {
                Undo.RecordObject(collider, "Make collider a trigger");
                collider.isTrigger = true;
                MiniGolfPrefabs.RecordOverride(collider);
            });
        }

        private static void CheckPanels(GolfManager m, Report report)
        {
            foreach (GolfPanel p in InHierarchyOrder<GolfPanel>())
                if (p.manager == null)
                    report.Error(Names.PanelWithoutManager, "Panel '" + p.name + "' has no golf manager. Fix links it to the manager.", p,
                        () => GolfRefresh.Edit(p, "Link panel to manager", () => p.manager = m));
            foreach (GolfScoreboard b in InHierarchyOrder<GolfScoreboard>())
            {
                if (b.manager == null)
                    report.Error(Names.ScoreboardWithoutManager, "Scoreboard '" + b.name + "' has no golf manager. Fix links it to the manager.", b,
                        () => GolfRefresh.Edit(b, "Link scoreboard to manager", () => b.manager = m));
                if (b.course == null)
                {
                    GolfCourse parent = b.GetComponentInParent<GolfCourse>(true);
                    report.Error(Names.ScoreboardWithoutCourse, parent != null
                            ? "Scoreboard '" + b.name + "' has no course. Fix links it to '" + parent.courseName + "', the course it's in."
                            : "Scoreboard '" + b.name + "' has no course. Set its Course to the course it shows.",
                        b, parent != null ? () => GolfRefresh.Edit(b, "Link scoreboard to course", () => b.course = parent) : (Action)null);
                }
                if (b.table == null)
                {
                    TextMeshPro only = OnlyOneInside<TextMeshPro>(b);
                    report.Error(Names.ScoreboardWithoutText, only != null
                            ? "Scoreboard '" + b.name + "' has no text to write the scores into. Fix sets its Table to '" + only.name + "', the text inside it."
                            : "Scoreboard '" + b.name + "' has no text to write the scores into. Set its Table to a TextMeshPro.",
                        b, only != null ? () => GolfRefresh.Edit(b, "Set scoreboard text", () => b.table = only) : (Action)null);
                }
            }
        }

        // ---- Fixing --------------------------------------------------------------------------

        /// <summary>
        /// Apply the Fix of every error that has one, as one undo step, and validate again (fixing
        /// one problem can reveal another). Returns the issues left.
        /// </summary>
        public static List<Issue> FixErrors(List<Issue> issues)
        {
            Undo.SetCurrentGroupName("Fix VRC Mini Golf problems");
            int group = Undo.GetCurrentGroup();
            for (int pass = 0; pass < 3; pass++)
            {
                List<Issue> fixable = issues.Where(i => i.IsError && i.HasFix).ToList();
                if (fixable.Count == 0) break;
                foreach (Issue i in fixable) i.Fix();
                GolfRefresh.RefreshAll();
                issues = Validate();
            }
            Undo.CollapseUndoOperations(group);
            return issues;
        }

        // ---- Before every build --------------------------------------------------------------

        /// <summary>
        /// The check before every VRChat build or upload: refresh the lists (which also gives every
        /// course a Course ID), validate and log the issues. Warnings never block. When there are
        /// errors, <paramref name="offerFix"/> is asked whether to fix the ones that have a Fix; any
        /// errors left are passed to <paramref name="blocked"/>. True when the build may go ahead.
        /// </summary>
        public static bool CheckBeforeBuild(Func<IReadOnlyList<Issue>, bool> offerFix, Action<IReadOnlyList<Issue>> blocked)
        {
            GolfRefresh.RefreshAll();
            List<Issue> issues = Validate();
            Log(issues);
            List<Issue> errors = issues.Where(i => i.IsError).ToList();
            if (errors.Count == 0) return true;
            if (errors.Any(i => i.HasFix))
            {
                if (!offerFix(errors)) return false;
                issues = FixErrors(issues);
                errors = issues.Where(i => i.IsError).ToList();
                if (errors.Count == 0) return true;
                Log(errors);
            }
            blocked(errors);
            return false;
        }

        /// <summary>Write the issues to the Console; clicking a line selects the object at fault.</summary>
        public static void Log(IEnumerable<Issue> issues)
        {
            foreach (Issue i in issues)
            {
                string line = "[VRC Mini Golf] " + i;
                if (i.IsError) Debug.LogError(line, i.Target);
                else Debug.LogWarning(line, i.Target);
            }
        }

        // ---- Helpers -------------------------------------------------------------------------

        private static bool HasMiniGolf()
        {
            return Object.FindObjectOfType<GolfManager>(true) != null || Object.FindObjectOfType<GolfCourse>(true) != null
                || Object.FindObjectOfType<GolfHole>(true) != null || Object.FindObjectOfType<GolfPlayerKit>(true) != null
                || Object.FindObjectOfType<GolfPanel>(true) != null || Object.FindObjectOfType<GolfScoreboard>(true) != null;
        }

        private static T[] InHierarchyOrder<T>() where T : Component
        {
            return Object.FindObjectsOfType<T>(true).OrderBy(c => GolfRefresh.HierarchyOrder(c.transform)).ToArray();
        }

        /// <summary>The one component of this type inside an object, or null when there are none or several.</summary>
        private static T OnlyOneInside<T>(Component owner) where T : Component
        {
            T[] found = owner.GetComponentsInChildren<T>(true);
            return found.Length == 1 ? found[0] : null;
        }

        private static bool SurfaceBelow(Vector3 p, out float gap)
        {
            // The same surface Snap to surface would put the marker on.
            bool found = GolfHoleTools.SurfaceBelow(p, 0.05f, out Vector3 surface, 0.95f);
            gap = found ? Mathf.Max(0f, p.y - surface.y) : 0f;
            return found;
        }
    }
}
