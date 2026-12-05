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
            public const string BallRadiusMismatch = "ball-radius-mismatch";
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
            public const string HoleWithoutFlag = "hole-without-flag";
            public const string FlagArtOutsideFlag = "flag-art-outside-flag";
            public const string NoSurfaceUnderTee = "no-surface-under-tee";
            public const string TeeAboveSurface = "tee-above-surface";
            public const string NoSurfaceUnderCup = "no-surface-under-cup";
            public const string CupAboveSurface = "cup-above-surface";
            public const string EmptyBoundsSlot = "empty-bounds-slot";
            public const string ColliderNotTrigger = "collider-not-trigger";
            public const string TeeOutOfBounds = "tee-out-of-bounds";
            public const string CupOutOfBounds = "cup-out-of-bounds";
            public const string ColliderWithoutSurface = "collider-without-surface";
            public const string WallBlocksPlayers = "wall-blocks-players";
            public const string PieceTimingNotKept = "piece-timing-not-kept";
            public const string BallMissesWalls = "ball-misses-walls";
            public const string PanelWithoutManager = "panel-without-manager";
            public const string ScoreboardWithoutManager = "scoreboard-without-manager";
            public const string ScoreboardWithoutCourse = "scoreboard-without-course";
            public const string ScoreboardWithoutText = "scoreboard-without-text";
            public const string NoCatalog = "no-catalog";
            public const string MoreThanOneCatalog = "more-than-one-catalog";
            public const string CosmeticDefaultNotFirst = "cosmetic-default-not-first";
            public const string CosmeticWithoutId = "cosmetic-without-id";
            public const string DuplicateCosmeticId = "duplicate-cosmetic-id";
            public const string CosmeticWithoutArt = "cosmetic-without-art";
            public const string CosmeticNotMobileSafe = "cosmetic-not-mobile-safe";
            public const string CosmeticWithColliders = "cosmetic-with-colliders";
            public const string PutterHeadNotOnFace = "putter-head-not-on-face";
            public const string NoSoundSet = "no-sound-set";
            public const string KitOverBudget = "kit-over-budget";
            public const string CosmeticOverBudget = "cosmetic-over-budget";
            public const string TrailOverAllowance = "trail-over-allowance";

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
                        Object.FindObjectOfType<GolfPlayerKit>(true) ?? (Object)Object.FindObjectOfType<GolfPanel>(true) ?? (Object)Object.FindObjectOfType<GolfScoreboard>(true)
                        ?? Object.FindObjectOfType<GolfCatalog>(true));
                return report.Issues;
            }
            if (managers.Length > 1)
                report.Error(Names.MoreThanOneManager, "There is more than one golf manager (GolfManager). Delete all but one.", managers[1]);
            GolfManager m = managers[0];

            List<string> pending = MiniGolfSetup.RequiredProjectChanges();
            if (pending.Count > 0)
                report.Error(Names.ProjectNotSetUp, "The project isn't set up for VRC Mini Golf. Fix makes these changes: " + string.Join(" ", pending),
                    null, () => MiniGolfSetup.SetUpProject());
            else if (MiniGolfSetup.BallsMissWalls())
                report.Warning(Names.BallMissesWalls, "Balls pass through VRChat's Walkthrough layer in this project's collision matrix, so they go through the starter pieces' walls and bumpers " +
                    "(which players walk through). Fix makes balls hit that layer.", null, () => MiniGolfSetup.EnsureBallLayer(true));

            CheckKit(m, report);
            CheckCourses(m, report);
            CheckPanels(m, report);
            CheckCatalog(m, report);
            CheckSounds(m, report);
            CheckMovingPieces(report);
            return report.Issues;
        }

        /// <summary>
        /// A moving piece whose Period or Phase offset is still read from the package's prefab
        /// (#107): one placed before the package kept timing in the scene, or one the package
        /// didn't see placed (KeepPlacedPieceTiming). A later version that retimed the Windmill or Slider
        /// prefab would retime it, so a warning whose Fix keeps its timing as it is now in the
        /// scene; the course plays the same either way, and it never blocks (ADR 0009).
        /// </summary>
        private static void CheckMovingPieces(Report report)
        {
            foreach (GolfMovingPiece piece in InHierarchyOrder<GolfMovingPiece>())
            {
                string[] fromPackage = MiniGolfPrefabs.TimingFromPackage(piece);
                if (fromPackage.Length == 0) continue;
                string fields = fromPackage.Length > 1 ? "Period and Phase offset" : fromPackage[0] == nameof(GolfMovingPiece.period) ? "Period" : "Phase offset";
                report.Warning(Names.PieceTimingNotKept, "'" + piece.name + "' reads its " + fields + " from the package's prefab rather than your scene, so a package update " +
                    "that retimed the prefab would retime this piece. Fix keeps its timing as it is now (Period " + Number(piece.period) + " s, Phase offset " +
                    Number(piece.phaseOffset) + ") in your scene.", piece,
                    () => MiniGolfPrefabs.KeepPlayValuesInScene(piece.gameObject));
            }
        }

        private static string Number(float value)
        {
            return value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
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
            if (kit.ball != null) BallRadiusMismatch(kit.ball, report);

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
                else if (putter.head != null)
                    HeadNotOnFace(putter.head.gameObject, putter, "The putter's standard head (the art under its Head)", putter, report);
            }

            if (kit.manager != m)
                report.Error(Names.KitWrongManager, "The Player Kit isn't linked to the golf manager. Fix links it.", kit,
                    () => GolfRefresh.Edit(kit, "Link kit to manager", () => kit.manager = m));

            PerformanceBudget.Cost cost = PerformanceBudget.Kit(kit, null);
            // A warning, not an error: art that was heavier before 1.0 must still upload (ADR 0009).
            if (!cost.Within(PerformanceBudget.KitLimit))
                report.Warning(Names.KitOverBudget, "What every player sees of a Player Kit (its ball, putter and status label) costs " + cost + ", over the kit budget of " +
                    PerformanceBudget.KitLimit + ". With 80 players that can slow the world on Quest. Use fewer materials (one per material is a draw call) or lighter meshes.", kit);
        }


        /// <summary>How far the ball's Radius may be from its collider's before the validator warns, metres (0.1 mm).</summary>
        private const float RadiusTolerance = 0.0001f;

        /// <summary>
        /// A ball whose play radius isn't the size of the ball PhysX moves and players see (#84).
        /// The radius is a play value kept in the world (ADR 0009) while the ball's size comes
        /// from the Player Kit prefab, so an update that changes the ball leaves the old radius
        /// behind; the cup, rest and ground checks then play a ball of the wrong size. A warning,
        /// so the course still uploads and plays as before until the creator presses Fix.
        /// </summary>
        private static void BallRadiusMismatch(GolfBall ball, Report report)
        {
            float actual = ColliderRadius(ball);
            if (actual <= 0f || Mathf.Abs(ball.radius - actual) <= RadiusTolerance) return;
            report.Warning(Names.BallRadiusMismatch, "The ball's Radius plays it as a " + Millimetres(ball.radius * 2f) + " ball, but its collider makes it a " +
                Millimetres(actual * 2f) + " ball, so it drops into the cup, rests and finds the ground as a ball of the wrong size. " +
                "Fix sets the Radius to match the collider.", ball,
                () =>
                {
                    float now = ColliderRadius(ball);   // measured again: the ball may have been resized since
                    if (now > 0f) GolfRefresh.Edit(ball, "Match ball radius", () => ball.radius = now);
                });
        }

        private static string Millimetres(float metres)
        {
            return (metres * 1000f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " mm";
        }

        /// <summary>The radius of the ball as PhysX moves it and players see it: its sphere collider's, at world scale (0 with none).</summary>
        private static float ColliderRadius(GolfBall ball)
        {
            SphereCollider sphere = ball.GetComponent<SphereCollider>();
            if (sphere == null) return 0f;
            Vector3 s = ball.transform.lossyScale;
            return sphere.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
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
            CheckFlag(h, n, report);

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
        /// Flag art on the cup (objects named like a flag) that never fades when a player's ball is
        /// near the cup (#74). A hole with no Flag set warns, with a Fix when one object holds all the
        /// flag art: holes from the prefab get the Flag from the prefab, and one built by hand or
        /// unpacked before 1.0 gets this warning, never a scene edit by an update (ADR 0009). A hole
        /// whose Flag is set but with flag art beside it (art a creator added on the cup before the
        /// Flag object existed) warns with no Fix: only the creator can move their art.
        /// </summary>
        private static void CheckFlag(GolfHole h, string n, Report report)
        {
            Transform[] flagArt = h.cup.GetComponentsInChildren<Transform>(true)
                .Where(t => t != h.cup && t.name.IndexOf("flag", StringComparison.OrdinalIgnoreCase) >= 0
                    && (h.flag == null || (t != h.flag.transform && !t.IsChildOf(h.flag.transform) && !h.flag.transform.IsChildOf(t)))).ToArray();
            if (flagArt.Length == 0) return;
            Transform[] outermost = flagArt.Where(t => !flagArt.Any(other => other != t && t.IsChildOf(other))).ToArray();
            if (h.flag != null)
            {
                report.Warning(Names.FlagArtOutsideFlag, n + ": '" + string.Join("', '", outermost.Select(t => t.name)) + "' on the cup is outside the hole's Flag ('" + h.flag.name +
                    "'), so it doesn't fade out when a player's ball is near the cup. Move it under the Flag.", h);
                return;
            }
            GameObject only = outermost.Length == 1 ? outermost[0].gameObject : null;
            string problem = n + ": the hole has no Flag set, so its flag ('" + string.Join("', '", outermost.Select(t => t.name)) +
                "') never fades out when a player's ball is near the cup. ";
            if (only != null)
                report.Warning(Names.HoleWithoutFlag, problem + "Fix sets the hole's Flag to '" + only.name + "'" +
                    (h.flagFadeMaterial == null ? ", fading through the package's " + MiniGolfPrefabs.FlagFadeMaterial + " material." : "."), h,
                    () => GolfRefresh.Edit(h, "Set hole flag", () =>
                    {
                        h.flag = only;
                        if (h.flagFadeMaterial == null) h.flagFadeMaterial = MiniGolfPrefabs.LoadMaterial(MiniGolfPrefabs.FlagFadeMaterial);
                    }));
            else
                report.Warning(Names.HoleWithoutFlag, problem + "Put all of the flag's art (pole and flag) under one object on the cup, and set the hole's Flag to it.", h);
        }

        /// <summary>
        /// Checks each solid collider inside the hole's bounds that the ball can hit. One with no
        /// surface (physic material) gets a warning: PhysX's default material makes a rail dead. No
        /// Fix: which surface is right (green, wall or bumper) is the creator's call. A wall or
        /// bumper on a layer players collide with gets a warning whose Fix moves it to VRChat's
        /// Walkthrough layer, so players walk through it rather than stand on it (#66); worlds built
        /// before that get it this way, never by an update editing their scene (ADR 0009).
        /// </summary>
        private static void CheckSurfaces(GolfHole h, string n, Report report, HashSet<Collider> reported)
        {
            if (h.bounds == null) return;
            int ballLayer = LayerMask.NameToLayer(MiniGolfSetup.BallLayerName);
            int ballHits = ~0;
            if (ballLayer >= 0)
                for (int layer = 0; layer < 32; layer++)
                    if (Physics.GetIgnoreLayerCollision(ballLayer, layer)) ballHits &= ~(1 << layer);
            PhysicMaterial wall = MiniGolfPrefabs.LoadSurface("Wall"), bumper = MiniGolfPrefabs.LoadSurface("Bumper");
            foreach (Collider b in h.bounds)
            {
                if (b == null || !b.enabled || !b.gameObject.activeInHierarchy) continue;
                foreach (Collider c in CollidersOverlapping(b, ballHits))
                {
                    if (c == b || c.isTrigger || reported.Contains(c)) continue;
                    if (!MostlyInside(c.bounds, b.bounds) || IsKitOrPanel(c)) continue;
                    if (c.sharedMaterial == null)
                    {
                        reported.Add(c);
                        report.Warning(Names.ColliderWithoutSurface, n + ": collider '" + c.name + "' has no surface, so the ball plays off it with Unity's default material " +
                            "(rails go dead, greens grip too hard). Set its Material to the package's Green, Wall or Bumper surface (Runtime/Surfaces).", c);
                    }
                    else if ((c.sharedMaterial == wall || c.sharedMaterial == bumper) && PlayersCollideWith(c.gameObject.layer))
                    {
                        reported.Add(c);
                        GameObject go = c.gameObject;
                        report.Warning(Names.WallBlocksPlayers, n + ": '" + c.name + "' is a " + c.sharedMaterial.name.ToLowerInvariant() + " on the '" + LayerMask.LayerToName(go.layer) +
                            "' layer, which players collide with, so they bump into it and can end up standing on it. Fix moves it to VRChat's Walkthrough layer: " +
                            "players walk through it, and the ball still bounces off it the same.", c,
                            () =>
                            {
                                Undo.RecordObject(go, "Move to the Walkthrough layer");
                                go.layer = MiniGolfSetup.WalkthroughLayer;
                                MiniGolfPrefabs.RecordOverride(go);
                            });
                    }
                }
            }
        }

        /// <summary>
        /// Whether players collide with a layer. VRChat's Walkthrough layer never does, whatever
        /// this project's matrix says: VRChat sets its own layers' collisions.
        /// </summary>
        private static bool PlayersCollideWith(int layer)
        {
            if (layer == MiniGolfSetup.WalkthroughLayer) return false;
            return !Physics.GetIgnoreLayerCollision(layer, MiniGolfSetup.PlayerLayer) || !Physics.GetIgnoreLayerCollision(layer, MiniGolfSetup.PlayerLocalLayer);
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

        // ---- Sounds ----------------------------------------------------------------------------

        private static void CheckSounds(GolfManager m, Report report)
        {
            // A warning, not an error: worlds made before sounds must still upload, silent (ADR 0009).
            if (m.soundSet == null)
                report.Warning(Names.NoSoundSet, "The golf manager has no sound set, so the game is silent (unless a course has its own). Fix adds the starter sounds from the package's prefab.",
                    m, () => MiniGolfInstaller.EnsureSoundSet(m));
        }

        // ---- The catalog ---------------------------------------------------------------------

        private static void CheckCatalog(GolfManager m, Report report)
        {
            GolfCatalog[] catalogs = InHierarchyOrder<GolfCatalog>();
            if (m.catalog == null)
            {
                // A warning, not an error: worlds made before the catalog existed must still upload (ADR 0009).
                if (catalogs.Length > 1)
                    report.Warning(Names.NoCatalog, "The golf manager has no catalog, and the scene has more than one. Keep one and set it as the manager's Catalog. Until then players only get the default look.", m);
                else
                    report.Warning(Names.NoCatalog, catalogs.Length == 1
                            ? "The golf manager has no catalog, so players can't pick cosmetics. Fix sets it to the Catalog '" + catalogs[0].name + "'."
                            : "The golf manager has no catalog, so players can't pick cosmetics. Fix adds one from the package's prefab, with the starter set.",
                        m, () => GolfCatalogTools.EnsureCatalog(m));
            }
            foreach (GolfCatalog extra in catalogs.Where(c => m.catalog != null && c != m.catalog))
                report.Warning(Names.MoreThanOneCatalog, "Catalog '" + extra.name + "' isn't the one the golf manager uses, so nothing in it is offered to players (a world has one catalog). Delete it, or move its entries into '" + m.catalog.name + "'.", extra);
            if (m.catalog != null) CheckCatalogEntries(m.catalog, m.kitTemplate, report);
        }

        private static void CheckCatalogEntries(GolfCatalog c, GolfPlayerKit kit, Report report)
        {
            for (int slot = 0; slot < GolfCatalog.SlotCount; slot++)
            {
                string slotName = GolfCatalogTools.SlotTitles[slot];
                int s = slot;
                if (!GolfCatalogTools.HasDefaultFirst(c, slot))
                    report.Error(Names.CosmeticDefaultNotFirst, "The catalog's " + slotName + " don't start with their default, which every player falls back to. Fix puts it back first.", c,
                        () => GolfCatalogTools.PutDefaultFirst(c, s));

                string[] ids = c.SlotIds(slot) ?? new string[0];
                string[] names = c.SlotNames(slot) ?? new string[0];
                var seen = new Dictionary<string, int>();
                for (int i = 0; i < ids.Length; i++)
                {
                    int index = i;
                    string entry = "'" + (i < names.Length ? names[i] : "") + "' in the catalog's " + slotName;
                    if (string.IsNullOrEmpty(ids[i]))
                        report.Error(Names.CosmeticWithoutId, entry + " has no Cosmetic ID, so players' choice of it can't be saved. Fix gives it one.", c,
                            () => GolfCatalogTools.GiveNewId(c, s, index));
                    else if (seen.TryGetValue(ids[i], out int first))
                        // A copy usually sits below its original, so the later entry is taken as the copy.
                        report.Error(Names.DuplicateCosmeticId, entry + " has the same Cosmetic ID as '" + (first < names.Length ? names[first] : "") + "' (one was copied from the other), so players who pick one get the other. Fix gives the later one a new Cosmetic ID.", c,
                            () => GolfCatalogTools.GiveNewId(c, s, index));
                    else seen.Add(ids[i], i);

                    if (i == 0 || slot == GolfCatalog.SlotColour) continue;   // defaults and colours have no art
                    Object art = GolfCatalogTools.ArtAt(c, slot, i);
                    if (art == null)
                        report.Error(Names.CosmeticWithoutArt, entry + " has no art, so it would look like the default. Give it its art, or remove the entry.", c);
                    else
                    {
                        string problem = MobileProblem(art);
                        if (problem != null)
                            report.Warning(Names.CosmeticNotMobileSafe, entry + ": " + problem + ", so it may not show on Quest or phones. " +
                                "Change it in the art's import settings for Android and iOS.", c);
                        CheckCosmeticArt(art as GameObject, slot, entry, kit, c, report);
                    }
                }
            }
        }

        /// <summary>
        /// A trail's or putter head's art: art only (nothing the ball or putter could hit), a head
        /// lined up to the face marker and keeping the kit within its budget, and a trail within
        /// the trail allowance.
        /// </summary>
        private static void CheckCosmeticArt(GameObject art, int slot, string entry, GolfPlayerKit kit, GolfCatalog c, Report report)
        {
            if (art == null) return;
            Collider collider = art.GetComponentInChildren<Collider>(true);
            // Warnings, not errors: art that did nothing before trails and heads shipped must still upload (ADR 0009).
            if (collider != null)
                report.Warning(Names.CosmeticWithColliders, entry + " has a collider (on '" + collider.name + "'), so it could move the ball or get in the putter's way. " +
                    "Remove the colliders from its art: cosmetics are only art.", c);
            if (slot == GolfCatalog.SlotTrail) TrailOverAllowance(art, entry, c, report);
            if (slot != GolfCatalog.SlotHead || kit == null) return;
            if (kit.putter != null) HeadNotOnFace(art, kit.putter, entry, c, report);
            HeadOverBudget(art, kit, entry, c, report);
        }

        /// <summary>
        /// Warns when a head takes a kit that is within its budget with the standard head over it.
        /// (A kit over it anyway has its own warning.)
        /// </summary>
        private static void HeadOverBudget(GameObject art, GolfPlayerKit kit, string entry, GolfCatalog c, Report report)
        {
            if (!PerformanceBudget.Kit(kit, null).Within(PerformanceBudget.KitLimit)) return;
            PerformanceBudget.Cost cost = PerformanceBudget.Kit(kit, art);
            if (cost.Within(PerformanceBudget.KitLimit)) return;
            report.Warning(Names.CosmeticOverBudget, entry + " takes the kit of every player who picks it to " + cost + ", over the kit budget of " + PerformanceBudget.KitLimit +
                ". With 80 players that can slow the world on Quest. Give its art fewer materials (one per material is a draw call; the package's Solid Colours fits) or a lighter mesh.", c);
        }

        /// <summary>Warns when a trail can draw more than the trail allowance: 1 draw call and 200 triangles a kit.</summary>
        private static void TrailOverAllowance(GameObject art, string entry, GolfCatalog c, Report report)
        {
            int calls = CosmeticBudget.DrawCalls(art), triangles = CosmeticBudget.MostTriangles(art);
            if (calls <= CosmeticBudget.TrailAllowanceDrawCalls && triangles <= CosmeticBudget.TrailAllowanceTriangles) return;
            report.Warning(Names.TrailOverAllowance, entry + " can draw " + calls + " draw calls and " + triangles + " triangles behind each ball, over the trail allowance of " +
                CosmeticBudget.TrailAllowanceDrawCalls + " draw call and " + CosmeticBudget.TrailAllowanceTriangles + " triangles. " +
                "Use one TrailRenderer with one material, and a shorter Time or a longer Min Vertex Distance.", c);
        }

        /// <summary>Warns when a putter head's art isn't lined up to the putter's face marker (HeadAlignmentProblem).</summary>
        private static void HeadNotOnFace(GameObject art, GolfPutter putter, string head, Object target, Report report)
        {
            string misaligned = HeadAlignmentProblem(art, putter);
            if (misaligned != null)
                report.Warning(Names.PutterHeadNotOnFace, head + " isn't lined up to the putter's face marker: " + misaligned + ". The putter strikes from the face marker whatever the art, " +
                    "so the ball would seem to be struck by thin air or from inside the head. Move the art so its face passes through the face marker; its origin sits where the shaft ends (the putter's Head).", target);
        }

        /// <summary>How far a head's face may sit from the face marker and still count as lined up, metres.</summary>
        private const float HeadFaceTolerance = 0.003f;

        /// <summary>
        /// Why a putter head's art isn't lined up to the putter's face marker, or null when it is:
        /// placed at the putter's Head (its origin where the shaft ends), the front of the art must
        /// pass through the face marker, and the marker must lie on it, between heel and toe and
        /// between sole and top. Art with no meshes isn't checked.
        /// </summary>
        public static string HeadAlignmentProblem(GameObject art, GolfPutter putter)
        {
            if (art == null || putter == null || putter.head == null || putter.face == null) return null;
            Transform head = putter.head;
            Vector3 face = head.InverseTransformPoint(putter.face.position);
            Vector3 forward = head.InverseTransformDirection(putter.face.forward).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 up = Vector3.Cross(forward, side);

            float front = float.MinValue, sideMin = float.MaxValue, sideMax = float.MinValue, upMin = float.MaxValue, upMax = float.MinValue;
            bool any = false;
            Matrix4x4 artFromWorld = art.transform.worldToLocalMatrix;
            foreach (MeshFilter f in art.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null || f.GetComponent<MeshRenderer>() == null) continue;
                Matrix4x4 toArt = artFromWorld * f.transform.localToWorldMatrix;
                Bounds b = f.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 d = toArt.MultiplyPoint3x4(corner) - face;
                    front = Mathf.Max(front, Vector3.Dot(d, forward));
                    sideMin = Mathf.Min(sideMin, Vector3.Dot(d, side));
                    sideMax = Mathf.Max(sideMax, Vector3.Dot(d, side));
                    upMin = Mathf.Min(upMin, Vector3.Dot(d, up));
                    upMax = Mathf.Max(upMax, Vector3.Dot(d, up));
                    any = true;
                }
            }
            if (!any) return null;
            if (front < -HeadFaceTolerance) return "its face is " + Centimetres(-front) + " behind the face marker";
            if (front > HeadFaceTolerance) return "its face is " + Centimetres(front) + " in front of the face marker";
            if (sideMin > 0f || sideMax < 0f) return "the face marker is off the end of its face";
            if (upMin > 0f || upMax < 0f) return "the face marker is above or below its face";
            return null;
        }

        private static string Centimetres(float metres)
        {
            return (metres * 100f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " cm";
        }

        private static readonly TextureImporterFormat[] DesktopOnlyFormats =
        {
            TextureImporterFormat.DXT1, TextureImporterFormat.DXT5, TextureImporterFormat.DXT1Crunched, TextureImporterFormat.DXT5Crunched,
            TextureImporterFormat.BC4, TextureImporterFormat.BC5, TextureImporterFormat.BC6H, TextureImporterFormat.BC7,
        };

        /// <summary>
        /// Why art may not render on Quest or phones, or null: a texture in it (a pattern's mask,
        /// or one used by a trail's or putter head's materials) imported for Android or iOS in a
        /// desktop-only format, or a material whose shader is broken.
        /// </summary>
        private static string MobileProblem(Object art)
        {
            var textures = new List<Texture>();
            if (art is Texture t) textures.Add(t);
            else if (art is GameObject go)
            {
                foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
                    foreach (Material mat in r.sharedMaterials)
                    {
                        if (mat == null) continue;
                        if (mat.shader == null || ShaderUtil.ShaderHasError(mat.shader)) return "material '" + mat.name + "' has a broken shader";
                        foreach (int id in mat.GetTexturePropertyNameIDs())
                            if (mat.GetTexture(id) != null) textures.Add(mat.GetTexture(id));
                    }
            }
            foreach (Texture texture in textures)
            {
                if (!(AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture)) is TextureImporter importer)) continue;
                foreach (string platform in new[] { "Android", "iPhone" })
                {
                    TextureImporterPlatformSettings settings = importer.GetPlatformTextureSettings(platform);
                    if (settings.overridden && DesktopOnlyFormats.Contains(settings.format))
                        return "texture '" + texture.name + "' is set to " + settings.format + " for " + (platform == "iPhone" ? "iOS" : platform) + ", a format phones can't read";
                }
            }
            return null;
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
                || Object.FindObjectOfType<GolfPanel>(true) != null || Object.FindObjectOfType<GolfScoreboard>(true) != null
                || Object.FindObjectOfType<GolfCatalog>(true) != null;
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
