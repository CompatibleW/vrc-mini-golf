using System.Collections.Generic;
using System.Linq;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using VRC.SDK3.Components;
using VRC.SDKBase.Editor.BuildPipeline;
using Names = Compatible.MiniGolf.Editor.MiniGolfValidator.Names;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The validator: each check fires on a scene built to trigger it, and each Fix clears its issue.
    /// Every scene starts from Add to Scene, which has no errors, and breaks one thing.
    /// </summary>
    public class ValidatorTests
    {
        private GolfManager manager;
        private GolfPlayerKit kit;
        private GolfCourse course;
        private GolfHole hole;

        [SetUp]
        public void InstalledScene()
        {
            // Uploads here are recorded in a file of their own, never in the project's.
            UploadedLayouts.FilePath = FileUtil.GetUniqueTempPathInProject();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            course = MiniGolfInstaller.AddToScene();
            hole = course.holes[0];
            manager = Object.FindObjectOfType<GolfManager>(true);
            kit = manager.kitTemplate;
        }

        [TearDown]
        public void ClearScene()
        {
            FileUtil.DeleteFileOrDirectory(UploadedLayouts.FilePath);
            UploadedLayouts.FilePath = UploadedLayouts.ProjectFile;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        private static List<MiniGolfValidator.Issue> Issues(string name)
        {
            return MiniGolfValidator.Validate().Where(i => i.Name == name).ToList();
        }

        private static MiniGolfValidator.Issue Fires(string name, Object target)
        {
            List<MiniGolfValidator.Issue> issues = Issues(name);
            Assert.AreEqual(1, issues.Count, name + " fires once");
            Assert.AreSame(target, issues[0].Target, "the issue names the object at fault");
            Assert.IsFalse(string.IsNullOrEmpty(issues[0].Message), "it says what's wrong");
            return issues[0];
        }

        private static void FiresAsErrorWithNoFix(string name, Object target)
        {
            MiniGolfValidator.Issue issue = Fires(name, target);
            Assert.IsTrue(issue.IsError, name + " is an error");
            Assert.IsFalse(issue.HasFix, name + " has no single right fix");
        }

        /// <summary>The check fires on the object at fault, then its Fix clears it.</summary>
        private static void FixClears(string name, Object target, bool error = true)
        {
            MiniGolfValidator.Issue issue = Fires(name, target);
            Assert.AreEqual(error, issue.IsError, error ? name + " is an error" : name + " is a warning");
            Assert.IsTrue(issue.HasFix, name + " has a Fix");

            issue.Fix();

            CollectionAssert.IsEmpty(Issues(name), name + " is cleared by its Fix");
        }

        private void UnpackKit()
        {
            PrefabUtility.UnpackPrefabInstance(kit.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }

        // ---- The issue list --------------------------------------------------------------------

        [Test]
        public void A_scene_with_no_mini_golf_has_no_issues()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            CollectionAssert.IsEmpty(MiniGolfValidator.Validate());
        }

        [Test]
        public void Every_issue_has_a_stable_name_from_the_list()
        {
            hole.par = 0;
            hole.bounds[0].isTrigger = false;
            kit.putter.face = null;

            List<MiniGolfValidator.Issue> issues = MiniGolfValidator.Validate();

            CollectionAssert.IsSubsetOf(new[] { "par-below-1", "collider-not-trigger", "putter-without-face" }, issues.Select(i => i.Name));
            CollectionAssert.IsSubsetOf(issues.Select(i => i.Name), Names.All);
        }

        [Test]
        public void Stable_names_are_unique_and_short()
        {
            CollectionAssert.AllItemsAreUnique(Names.All);
            foreach (string name in Names.All) StringAssert.IsMatch("^[a-z0-9]+(-[a-z0-9]+)*$", name);
        }

        // ---- The manager and the project -------------------------------------------------------

        [Test]
        public void Courses_without_a_manager_get_one_from_the_Fix()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var lone = new GameObject("Lone Course").AddComponent<GolfCourse>();

            FixClears(Names.NoManager, lone);

            GolfManager added = Object.FindObjectsOfType<GolfManager>(true).Single();
            Assert.IsNotNull(added.kitTemplate, "with the Player Kit template");
            CollectionAssert.AreEqual(new[] { lone }, added.courses);
        }

        [Test]
        public void A_leftover_kit_with_no_manager_or_course_is_an_error_with_no_Fix()
        {
            Object.DestroyImmediate(manager.gameObject);   // the manager and the course under it

            // Deleting the kit and adding a course are both right.
            FiresAsErrorWithNoFix(Names.NoManager, kit);
        }

        [Test]
        public void A_second_manager_is_an_error()
        {
            var second = new GameObject("Another Manager").AddComponent<GolfManager>();
            FiresAsErrorWithNoFix(Names.MoreThanOneManager, second);
        }

        [Test]
        public void A_project_that_isnt_set_up_is_fixed_by_the_Fix()
        {
            int layer = LayerMask.NameToLayer(MiniGolfSetup.BallLayerName);
            Physics.IgnoreLayerCollision(layer, 9, false);   // balls could hit players
            try
            {
                FixClears(Names.ProjectNotSetUp, null);
                Assert.IsTrue(Physics.GetIgnoreLayerCollision(layer, 9));
            }
            finally
            {
                MiniGolfSetup.SetUpProject();
            }
        }

        // ---- The Player Kit --------------------------------------------------------------------

        [Test]
        public void A_manager_with_no_kit_template_is_given_the_kit_in_the_scene()
        {
            manager.kitTemplate = null;

            FixClears(Names.NoKitTemplate, manager);

            Assert.AreSame(kit, manager.kitTemplate);
            Assert.AreEqual(1, Object.FindObjectsOfType<GolfPlayerKit>(true).Length, "no second kit");
        }

        [Test]
        public void A_manager_with_no_kit_at_all_is_given_one_from_the_prefab()
        {
            Object.DestroyImmediate(kit.gameObject);
            manager.kitTemplate = null;

            FixClears(Names.NoKitTemplate, manager);

            Assert.IsNotNull(manager.kitTemplate);
            Assert.AreEqual("", InstallerTests.Errors());
        }

        [Test]
        public void A_kit_without_a_VRCPlayerObject_gets_one_from_the_Fix()
        {
            UnpackKit();
            Object.DestroyImmediate(kit.GetComponent<VRCPlayerObject>());

            FixClears(Names.KitNotPlayerObject, kit);
        }

        [Test]
        public void A_kit_with_no_ball_is_given_the_ball_inside_it()
        {
            GolfBall ball = kit.ball;
            kit.ball = null;

            FixClears(Names.KitWithoutBall, kit);
            Assert.AreSame(ball, kit.ball);
        }

        [Test]
        public void A_ball_on_the_wrong_layer_is_moved_to_the_ball_layer()
        {
            kit.ball.gameObject.layer = 0;

            FixClears(Names.BallWrongLayer, kit.ball.gameObject);
            Assert.AreEqual(LayerMask.NameToLayer(MiniGolfSetup.BallLayerName), kit.ball.gameObject.layer);
        }

        [Test]
        public void A_ball_radius_left_from_an_older_ball_warns_and_the_Fix_matches_it_to_the_ball()
        {
            // A world built on the 48 mm ball keeps its play radius in the scene (ADR 0009),
            // while the Player Kit prefab now gives it a 42.7 mm ball (#84).
            kit.ball.radius = 0.024f;

            string message = Fires(Names.BallRadiusMismatch, kit.ball).Message;
            StringAssert.Contains("48 mm", message, "names the size it plays as");
            StringAssert.Contains("42.7 mm", message, "and the size you see");
            FixClears(Names.BallRadiusMismatch, kit.ball, error: false);
            Assert.AreEqual(0.02135f, kit.ball.radius, 1e-6f, "the radius of the 42.7 mm ball you see");
        }

        [Test]
        public void The_ball_radius_Fix_is_kept_in_the_scene()
        {
            kit.ball.radius = 0.024f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(kit.ball);   // as an older world saved it

            Fires(Names.BallRadiusMismatch, kit.ball).Fix();

            PropertyModification kept = PrefabUtility.GetPropertyModifications(kit.gameObject)
                .Single(m => m.target == PrefabUtility.GetCorrespondingObjectFromSource(kit.ball) && m.propertyPath == nameof(GolfBall.radius));
            Assert.AreEqual(0.02135f, float.Parse(kept.value, System.Globalization.CultureInfo.InvariantCulture), 1e-6f,
                "the scene stores the new radius, so saving keeps it");
        }

        [Test]
        public void A_ball_whose_radius_matches_it_is_left_alone()
        {
            CollectionAssert.IsEmpty(Issues(Names.BallRadiusMismatch), "Add to Scene's 42.7 mm ball");
            Assert.AreEqual(0.02135f, kit.ball.radius, 1e-6f);
        }

        [Test]
        public void A_ball_made_bigger_by_scaling_its_kit_warns_with_its_new_radius()
        {
            kit.transform.localScale = Vector3.one * 2f;   // an 85.4 mm ball

            FixClears(Names.BallRadiusMismatch, kit.ball, error: false);
            Assert.AreEqual(0.0427f, kit.ball.radius, 1e-6f);
        }

        [Test]
        public void A_kit_with_no_putter_is_given_the_putter_inside_it()
        {
            GolfPutter putter = kit.putter;
            kit.putter = null;

            FixClears(Names.KitWithoutPutter, kit);
            Assert.AreSame(putter, kit.putter);
        }

        [Test]
        public void A_putter_outside_the_kit_is_an_error()
        {
            UnpackKit();
            kit.putter.transform.SetParent(null, true);

            FiresAsErrorWithNoFix(Names.PutterOutsideKit, kit.putter);
        }

        [Test]
        public void A_putter_with_no_VRCObjectSync_is_a_warning_with_a_Fix()
        {
            UnpackKit();
            Object.DestroyImmediate(kit.putter.GetComponent<VRCObjectSync>());

            FixClears(Names.PutterNotSynced, kit.putter, error: false);
        }

        [Test]
        public void A_putter_with_no_face_marker_is_an_error()
        {
            kit.putter.face = null;
            FiresAsErrorWithNoFix(Names.PutterWithoutFace, kit.putter);
        }

        [Test]
        public void A_kit_not_linked_to_the_manager_is_linked_by_the_Fix()
        {
            kit.manager = null;

            FixClears(Names.KitWrongManager, kit);
            Assert.AreSame(manager, kit.manager);
        }

        // ---- Courses ---------------------------------------------------------------------------

        [Test]
        public void A_manager_with_no_courses_is_an_error()
        {
            Object.DestroyImmediate(course.gameObject);
            GolfRefresh.RefreshAll();

            // Adding a course and deleting the manager are both right, so no Fix.
            FiresAsErrorWithNoFix(Names.NoCourses, manager);
        }

        [Test]
        public void Stale_lists_are_refreshed_by_the_Fix()
        {
            manager.courses = new GolfCourse[0];
            FixClears(Names.StaleLists, manager);

            course.holes = new GolfHole[0];
            FixClears(Names.StaleLists, course);
            CollectionAssert.AreEqual(new[] { hole }, course.holes);
        }

        [Test]
        public void A_course_with_no_Course_ID_gets_one_from_the_Fix()
        {
            course.courseId = "";

            FixClears(Names.CourseWithoutId, course);
            Assert.IsFalse(string.IsNullOrEmpty(course.courseId));
        }

        [Test]
        public void A_copied_course_gets_a_new_Course_ID_from_the_Fix()
        {
            GolfCourse copy = MiniGolfInstaller.AddToScene();
            copy.courseId = course.courseId;

            FixClears(Names.DuplicateCourseId, copy);
            Assert.AreNotEqual(course.courseId, copy.courseId);
            Assert.IsFalse(string.IsNullOrEmpty(copy.courseId));
        }

        [Test]
        public void The_original_course_keeps_its_Course_ID()
        {
            string original = course.courseId;
            GolfCourse copy = MiniGolfInstaller.AddToScene();
            copy.courseId = original;

            Issues(Names.DuplicateCourseId).Single().Fix();

            Assert.AreEqual(original, course.courseId);
        }

        [Test]
        public void The_creator_can_give_the_new_Course_ID_to_the_course_above_instead()
        {
            // A copy dragged above its original: the course inspector names the twin and lets
            // the creator renew the copy's ID.
            GolfCourse copy = course;
            GolfCourse original = MiniGolfInstaller.AddToScene();
            string id = original.courseId;
            copy.courseId = id;
            Assert.AreSame(original, GolfRefresh.CourseWithSameId(copy));

            GolfRefresh.GiveNewCourseId(copy);

            Assert.AreEqual(id, original.courseId);
            CollectionAssert.IsEmpty(Issues(Names.DuplicateCourseId));
        }

        [Test]
        public void A_layout_version_below_1_is_set_to_1_by_the_Fix()
        {
            course.layoutVersion = 0;

            FixClears(Names.LayoutVersionBelowOne, course);
            Assert.AreEqual(1, course.layoutVersion);
        }

        // ---- Layout changes since the last upload ----------------------------------------------

        /// <summary>A VRChat build that the validator lets go ahead.</summary>
        private static void BuildRequested()
        {
            Assert.IsTrue(new GolfRefreshBeforeBuild().OnBuildRequested(VRCSDKRequestedBuildType.Scene));
        }

        /// <summary>A build that the VRChat SDK reports as built (Build &amp; Test stops here).</summary>
        private static void BuildSucceeds()
        {
            BuildRequested();
            UploadedLayouts.BuildSucceeded();
        }

        /// <summary>A Build and Upload that the VRChat SDK reports as uploaded (the scene's world by default).</summary>
        private static void Upload(string worldId = "")
        {
            BuildSucceeds();
            UploadedLayouts.UploadSucceeded(worldId);
        }

        [Test]
        public void A_course_never_uploaded_has_no_layout_warning()
        {
            hole.par = 5;
            CollectionAssert.IsEmpty(Issues(Names.LayoutChanged));
        }

        [Test]
        public void A_course_unchanged_since_its_last_upload_has_no_layout_warning()
        {
            Upload();
            CollectionAssert.IsEmpty(Issues(Names.LayoutChanged));
        }

        [Test]
        public void A_par_changed_since_the_last_upload_warns_and_Fix_raises_the_layout_version()
        {
            Upload();
            hole.par += 1;

            MiniGolfValidator.Issue issue = Fires(Names.LayoutChanged, course);
            StringAssert.Contains("par", issue.Message, "it says what changed");
            FixClears(Names.LayoutChanged, course, error: false);
            Assert.AreEqual(2, course.layoutVersion);
        }

        [Test]
        public void A_cup_moved_since_the_last_upload_warns()
        {
            Upload();
            hole.cup.position += hole.cup.forward * 0.5f;

            Assert.IsFalse(Fires(Names.LayoutChanged, course).IsError, "a warning");
        }

        [Test]
        public void A_hole_added_since_the_last_upload_warns()
        {
            Upload();
            GolfHoleTools.AddHole(course, hole.cup.position + Vector3.right * 6f);
            GolfRefresh.RefreshAll();

            Fires(Names.LayoutChanged, course);
        }

        [Test]
        public void A_tee_moved_since_the_last_upload_warns()
        {
            Upload();
            hole.tee.position += hole.tee.forward * 0.5f;

            StringAssert.Contains("tee", Fires(Names.LayoutChanged, course).Message);
        }

        [Test]
        public void A_hole_removed_since_the_last_upload_warns()
        {
            Upload();
            Object.DestroyImmediate(hole.gameObject);
            GolfRefresh.RefreshAll();

            StringAssert.Contains("removed", Fires(Names.LayoutChanged, course).Message);
        }

        [Test]
        public void Raising_the_layout_version_by_hand_answers_the_warning()
        {
            Upload();
            hole.tee.position += Vector3.right * 0.5f;
            course.layoutVersion = 2;

            CollectionAssert.IsEmpty(Issues(Names.LayoutChanged));
        }

        [Test]
        public void The_validator_never_raises_the_layout_version_itself()
        {
            Upload();
            hole.par += 1;

            Build(acceptFix: true);
            MiniGolfValidator.FixErrors(MiniGolfValidator.Validate());

            Assert.AreEqual(1, course.layoutVersion);
        }

        [Test]
        public void Moving_the_whole_course_is_not_a_layout_change()
        {
            Upload();
            course.transform.position += new Vector3(20f, 1f, -7f);
            course.transform.rotation = Quaternion.Euler(0f, 90f, 0f);

            CollectionAssert.IsEmpty(Issues(Names.LayoutChanged));
        }

        [Test]
        public void Moving_a_piece_is_not_a_layout_change()
        {
            GameObject piece = MiniGolfPrefabs.InstantiatePiece(MiniGolfPrefabs.Pieces.Straight2, hole.transform, "Add piece");
            Upload();
            piece.transform.position += Vector3.right * 2f;

            CollectionAssert.IsEmpty(Issues(Names.LayoutChanged));
        }

        [Test]
        public void Uploading_without_raising_the_layout_version_makes_the_new_holes_the_baseline()
        {
            Upload();
            hole.par += 1;
            Upload();

            CollectionAssert.IsEmpty(Issues(Names.LayoutChanged));
        }

        [Test]
        public void A_build_that_isnt_uploaded_records_nothing()
        {
            Upload();
            hole.par += 1;
            BuildSucceeds();   // Build & Test

            Fires(Names.LayoutChanged, course);
        }

        [Test]
        public void Uploading_the_last_build_after_a_failed_one_records_the_build_that_was_uploaded()
        {
            Upload();
            hole.par += 1;
            BuildSucceeds();
            int builtPar = hole.par;
            hole.par += 1;
            BuildRequested();   // this build fails, so the SDK uploads the one before
            UploadedLayouts.UploadSucceeded("");

            StringAssert.Contains("par changed from " + builtPar + " to " + hole.par, Fires(Names.LayoutChanged, course).Message,
                "the uploaded build's par is what the holes are compared with");
        }

        [Test]
        public void An_upload_to_another_world_leaves_this_worlds_layout_alone()
        {
            Upload();
            hole.par += 1;
            Upload("wrld_another");

            Fires(Names.LayoutChanged, course);
        }

        [Test]
        public void Uploading_a_build_whose_holes_changed_without_a_raise_asks_first()
        {
            Upload();
            hole.par += 1;
            BuildSucceeds();

            List<string> asked = UploadedLayouts.UnraisedChanges("");
            Assert.AreEqual(1, asked.Count);
            StringAssert.Contains(course.courseName, asked[0]);
            StringAssert.Contains("par", asked[0]);
        }

        [Test]
        public void Uploading_a_build_with_a_raised_layout_version_doesnt_ask()
        {
            Upload();
            hole.par += 1;
            course.layoutVersion = 2;
            BuildSucceeds();

            CollectionAssert.IsEmpty(UploadedLayouts.UnraisedChanges(""));
        }

        [Test]
        public void A_layout_warning_doesnt_block_the_build()
        {
            Upload();
            hole.par += 1;

            Assert.IsTrue(Build(acceptFix: false));
            Assert.AreEqual(0, offers + blocks);
        }

        [Test]
        public void A_course_with_no_holes_is_an_error()
        {
            Object.DestroyImmediate(hole.gameObject);
            GolfRefresh.RefreshAll();

            FiresAsErrorWithNoFix(Names.CourseWithoutHoles, course);
        }

        [Test]
        public void A_course_with_no_putter_rack_is_an_error()
        {
            course.putterRack = null;

            FiresAsErrorWithNoFix(Names.CourseWithoutPutterRack, course);
        }

        // ---- Holes -----------------------------------------------------------------------------

        [Test]
        public void A_par_below_1_is_an_error()
        {
            hole.par = 0;
            FiresAsErrorWithNoFix(Names.ParBelowOne, hole);
        }

        [Test]
        public void A_hole_with_no_tee_or_cup_is_an_error()
        {
            hole.tee = null;
            hole.cup = null;
            FiresAsErrorWithNoFix(Names.HoleWithoutTee, hole);
            FiresAsErrorWithNoFix(Names.HoleWithoutCup, hole);
        }

        [Test]
        public void A_tee_or_cup_with_no_surface_under_it_is_an_error()
        {
            hole.tee.position += Vector3.right * 100f;
            hole.cup.position += Vector3.right * 100f;
            FiresAsErrorWithNoFix(Names.NoSurfaceUnderTee, hole.tee);
            FiresAsErrorWithNoFix(Names.NoSurfaceUnderCup, hole.cup);
        }

        [Test]
        public void A_floating_tee_or_cup_is_a_warning_that_Fix_snaps_to_the_surface()
        {
            float teeY = hole.tee.position.y, cupY = hole.cup.position.y;
            hole.tee.position += Vector3.up * 0.1f;
            hole.cup.position += Vector3.up * 0.1f;

            FixClears(Names.TeeAboveSurface, hole.tee, error: false);
            FixClears(Names.CupAboveSurface, hole.cup, error: false);
            Assert.AreEqual(teeY, hole.tee.position.y, 0.001f);
            Assert.AreEqual(cupY, hole.cup.position.y, 0.001f);
        }

        [Test]
        public void A_hole_from_the_prefab_has_its_flag_set()
        {
            CollectionAssert.IsEmpty(Issues(Names.HoleWithoutFlag));
            CollectionAssert.IsEmpty(Issues(Names.FlagArtOutsideFlag));
        }

        [Test]
        public void A_hole_with_flag_art_but_no_Flag_set_is_a_warning_that_Fix_sets_it()
        {
            GameObject flag = hole.flag;
            hole.flag = null;
            hole.flagFadeMaterial = null;

            FixClears(Names.HoleWithoutFlag, hole, error: false);
            Assert.AreSame(flag, hole.flag);
            Assert.AreSame(MiniGolfPrefabs.LoadMaterial("Flag Fade"), hole.flagFadeMaterial, "and it fades");
        }

        [Test]
        public void A_hole_whose_flag_art_isnt_under_one_object_is_a_warning_with_no_Fix()
        {
            // A hole built by hand (or unpacked before 1.0): the pole and the flag side by side on the cup.
            PrefabUtility.UnpackPrefabInstance(hole.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            GameObject flag = hole.flag;
            foreach (Renderer part in flag.GetComponentsInChildren<Renderer>(true)) part.transform.SetParent(hole.cup, true);
            Object.DestroyImmediate(flag);
            hole.flag = null;

            MiniGolfValidator.Issue issue = Fires(Names.HoleWithoutFlag, hole);
            Assert.IsFalse(issue.IsError, "a warning: the hole still plays");
            Assert.IsFalse(issue.HasFix, "which object is the flag is the creator's call");
        }

        [Test]
        public void Flag_art_added_on_the_cup_beside_the_Flag_is_a_warning_with_no_Fix()
        {
            // A creator who replaced the flag before the Flag object existed put their art on the cup.
            var banner = GameObject.CreatePrimitive(PrimitiveType.Quad);
            banner.name = "Castle Flag";
            Object.DestroyImmediate(banner.GetComponent<Collider>());
            banner.transform.SetParent(hole.cup, false);

            MiniGolfValidator.Issue issue = Fires(Names.FlagArtOutsideFlag, hole);
            Assert.IsFalse(issue.IsError);
            Assert.IsFalse(issue.HasFix, "only the creator can move their art");
            StringAssert.Contains("Castle Flag", issue.Message);

            banner.transform.SetParent(hole.flag.transform, false);
            CollectionAssert.IsEmpty(Issues(Names.FlagArtOutsideFlag), "under the Flag, it fades with it");
        }

        [Test]
        public void A_hole_with_no_flag_art_needs_no_Flag()
        {
            PrefabUtility.UnpackPrefabInstance(hole.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            Object.DestroyImmediate(hole.flag);
            hole.flag = null;

            CollectionAssert.IsEmpty(Issues(Names.HoleWithoutFlag));
        }

        [Test]
        public void An_empty_bounds_slot_is_removed_by_the_Fix()
        {
            Collider bounds = hole.bounds[0];
            hole.bounds = new[] { bounds, null };

            FixClears(Names.EmptyBoundsSlot, hole);
            CollectionAssert.AreEqual(new[] { bounds }, hole.bounds);
        }

        [Test]
        public void A_bounds_collider_that_isnt_a_trigger_is_made_one_by_the_Fix()
        {
            Collider bounds = hole.bounds[0];
            bounds.isTrigger = false;

            FixClears(Names.ColliderNotTrigger, bounds);
            Assert.IsTrue(bounds.isTrigger);
        }

        [Test]
        public void A_hazard_that_isnt_a_trigger_is_made_one_by_the_Fix()
        {
            Collider hazard = GolfHoleTools.AddHazard(hole);
            hazard.isTrigger = false;

            FixClears(Names.ColliderNotTrigger, hazard);
            Assert.IsTrue(hazard.isTrigger);
        }

        [Test]
        public void A_tee_or_cup_outside_the_bounds_is_an_error()
        {
            hole.bounds[0].transform.position += Vector3.right * 100f;
            FiresAsErrorWithNoFix(Names.TeeOutOfBounds, hole.tee);
            FiresAsErrorWithNoFix(Names.CupOutOfBounds, hole.cup);
        }

        /// <summary>A small solid box standing on the hole's green, halfway from tee to cup.</summary>
        private Collider BoxOnTheGreen(string name)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.position = (hole.tee.position + hole.cup.position) / 2f + new Vector3(0.2f, 0.05f, 0f);
            box.transform.localScale = new Vector3(0.1f, 0.1f, 0.3f);
            return box.GetComponent<Collider>();
        }

        [Test]
        public void A_collider_with_no_surface_inside_a_hole_is_a_warning_with_no_Fix()
        {
            Collider rail = BoxOnTheGreen("Dead Rail");

            MiniGolfValidator.Issue issue = Fires(Names.ColliderWithoutSurface, rail);
            Assert.IsFalse(issue.IsError, "a warning");
            Assert.IsFalse(issue.HasFix, "no single right surface");
        }

        [Test]
        public void A_collider_with_a_surface_inside_a_hole_is_fine()
        {
            BoxOnTheGreen("Rail").sharedMaterial = MiniGolfPrefabs.LoadSurface("Wall");

            CollectionAssert.IsEmpty(Issues(Names.ColliderWithoutSurface));
        }

        [Test]
        public void A_hole_ending_in_a_dished_cup_has_no_collider_without_a_surface()
        {
            // The Dished Cup in place of the End round the cup, inside the hole's bounds, with the cup
            // snapped into its dish.
            // Add to Scene's placeholder has an End round the tee and one round the cup, nearer it.
            Transform end = hole.transform.Find("Pieces").Cast<Transform>().Where(t => t.name == MiniGolfPrefabs.Pieces.End)
                .OrderBy(t => Vector3.Distance(t.position, hole.cup.position)).First();
            GameObject dish = MiniGolfPrefabs.InstantiatePiece(MiniGolfPrefabs.Pieces.DishedCup, end.parent, "Add piece");
            dish.transform.SetPositionAndRotation(end.position, end.rotation);
            Object.DestroyImmediate(end.gameObject);
            var bounds = (BoxCollider)hole.bounds[0];
            bounds.size = new Vector3(4f, bounds.size.y, bounds.size.z + 4f);
            GolfHoleTools.SnapToSurface(hole);

            Assert.That(Vector3.Distance(hole.cup.position, dish.transform.Find(MiniGolfPrefabs.Pieces.CupSpot).position), Is.LessThan(1e-4f), "the cup in the dish");
            foreach (string name in new[] { Names.ColliderWithoutSurface, Names.WallBlocksPlayers, Names.CupAboveSurface, Names.NoSurfaceUnderCup, Names.CupOutOfBounds })
                CollectionAssert.IsEmpty(Issues(name), name);
            // And the validator did look at it: a dish whose green had no surface would be reported.
            Collider green = dish.transform.Find("Green").GetComponent<Collider>();
            green.sharedMaterial = null;
            Fires(Names.ColliderWithoutSurface, green);
        }

        [Test]
        public void Triggers_and_colliders_outside_every_hole_need_no_surface()
        {
            BoxOnTheGreen("Trigger").isTrigger = true;
            BoxOnTheGreen("Elsewhere").transform.position += Vector3.right * 100f;

            CollectionAssert.IsEmpty(Issues(Names.ColliderWithoutSurface));
        }

        [Test]
        public void The_worlds_floor_under_a_hole_is_not_inside_it()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.position = hole.transform.position + Vector3.down * 0.05f;
            floor.transform.localScale = new Vector3(10f, 1f, 10f);

            CollectionAssert.IsEmpty(Issues(Names.ColliderWithoutSurface));
        }

        [Test]
        public void A_collider_with_no_surface_doesnt_block_the_build()
        {
            BoxOnTheGreen("Dead Rail");

            Assert.IsTrue(Build(acceptFix: false));
            Assert.AreEqual(0, offers + blocks);
        }

        // ---- Walls and bumpers players walk through (#66) --------------------------------------

        [TestCase("Wall")]
        [TestCase("Bumper")]
        public void A_wall_or_bumper_players_would_bump_into_is_moved_to_the_Walkthrough_layer_by_the_Fix(string surface)
        {
            Collider rail = BoxOnTheGreen("Rail");   // on Default, as a creator's own geometry is
            rail.sharedMaterial = MiniGolfPrefabs.LoadSurface(surface);

            FixClears(Names.WallBlocksPlayers, rail, error: false);
            Assert.AreEqual(LayerMask.NameToLayer("Walkthrough"), rail.gameObject.layer);
            Assert.AreSame(MiniGolfPrefabs.LoadSurface(surface), rail.sharedMaterial, "the ball still bounces off it the same");
        }

        [Test]
        public void A_piece_whose_walls_players_bump_into_is_fixed_by_the_Fix()
        {
            GameObject walls = hole.GetComponentsInChildren<Transform>(true).First(t => t.name == "Walls").gameObject;
            walls.layer = 0;   // an override, or a beta.1 piece that was unpacked
            MiniGolfPrefabs.RecordOverride(walls);

            FixClears(Names.WallBlocksPlayers, walls.GetComponent<Collider>(), error: false);
            Assert.AreEqual(LayerMask.NameToLayer("Walkthrough"), walls.layer);
        }

        [Test]
        public void A_green_or_a_wall_players_already_walk_through_is_fine()
        {
            BoxOnTheGreen("Step").sharedMaterial = MiniGolfPrefabs.LoadSurface("Green");   // players walk on greens
            Collider rail = BoxOnTheGreen("Rail");
            rail.sharedMaterial = MiniGolfPrefabs.LoadSurface("Wall");
            rail.gameObject.layer = LayerMask.NameToLayer("Walkthrough");

            CollectionAssert.IsEmpty(Issues(Names.WallBlocksPlayers));
        }

        // ---- Moving pieces' timing kept in the scene (#107) ---------------------------------------

        /// <summary>A moving piece in the hole as a world built before #107 has it: its timing read from the package's prefab.</summary>
        private GolfMovingPiece OlderMovingPiece(string piece)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(MiniGolfPrefabs.LoadPiece(piece), hole.transform.Find("Pieces"));
            return go.GetComponent<GolfMovingPiece>();
        }

        [Test]
        public void A_moving_piece_whose_timing_isnt_kept_in_the_scene_warns_and_the_Fix_keeps_it_as_it_is()
        {
            GolfMovingPiece windmill = OlderMovingPiece(MiniGolfPrefabs.Pieces.Windmill);
            windmill.phaseOffset = 0.4f;   // the creator timed it, so only its period is read from the prefab
            MiniGolfPrefabs.RecordOverride(windmill);
            float period = windmill.period;

            FixClears(Names.PieceTimingNotKept, windmill, error: false);

            Assert.AreEqual(period, windmill.period, "no change to its timing");
            Assert.AreEqual(0.4f, windmill.phaseOffset);
            CollectionAssert.IsSubsetOf(new[] { nameof(GolfMovingPiece.period), nameof(GolfMovingPiece.phaseOffset) }, InstallerTests.KeptInScene(windmill));
        }

        [Test]
        public void Each_moving_piece_whose_timing_isnt_kept_warns()
        {
            GolfMovingPiece windmill = OlderMovingPiece(MiniGolfPrefabs.Pieces.Windmill);
            GolfMovingPiece slider = OlderMovingPiece(MiniGolfPrefabs.Pieces.Slider);

            CollectionAssert.AreEquivalent(new Object[] { windmill, slider }, Issues(Names.PieceTimingNotKept).Select(i => i.Target));
        }

        [Test]
        public void The_moving_piece_timing_Fix_is_one_undo_step()
        {
            GolfMovingPiece windmill = OlderMovingPiece(MiniGolfPrefabs.Pieces.Windmill);
            Undo.IncrementCurrentGroup();

            Fires(Names.PieceTimingNotKept, windmill).Fix();
            Undo.PerformUndo();

            Fires(Names.PieceTimingNotKept, windmill);
        }

        [Test]
        public void A_moving_piece_placed_by_the_package_or_unpacked_is_left_alone()
        {
            MiniGolfPrefabs.InstantiatePiece(MiniGolfPrefabs.Pieces.Slider, hole.transform.Find("Pieces"), "Test");
            GolfMovingPiece unpacked = OlderMovingPiece(MiniGolfPrefabs.Pieces.Windmill);
            PrefabUtility.UnpackPrefabInstance(unpacked.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

            CollectionAssert.IsEmpty(Issues(Names.PieceTimingNotKept));
        }

        [Test]
        public void A_moving_piece_timed_in_the_creators_own_prefab_is_left_alone_and_one_that_isnt_warns()
        {
            string timed = AssetDatabase.GenerateUniqueAssetPath("Assets/Timed Windmill.prefab");
            string untimed = AssetDatabase.GenerateUniqueAssetPath("Assets/Untimed Windmill.prefab");
            try
            {
                // Two variants of the Windmill made by a creator: one sets its own timing, one doesn't.
                GolfMovingPiece made = OlderMovingPiece(MiniGolfPrefabs.Pieces.Windmill);
                PrefabUtility.SaveAsPrefabAsset(made.gameObject, untimed);
                made.period = 8f;
                made.phaseOffset = 0.5f;
                MiniGolfPrefabs.RecordOverride(made);
                PrefabUtility.SaveAsPrefabAsset(made.gameObject, timed);
                Object.DestroyImmediate(made.gameObject);

                var own = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(timed), hole.transform);
                var other = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(untimed), hole.transform);

                FixClears(Names.PieceTimingNotKept, other.GetComponent<GolfMovingPiece>(), error: false);
                Assert.AreEqual(8f, own.GetComponent<GolfMovingPiece>().period, "the creator's own timing");
                CollectionAssert.DoesNotContain(InstallerTests.KeptInScene(own.GetComponent<GolfMovingPiece>()), nameof(GolfMovingPiece.period), "their prefab still times it");
            }
            finally
            {
                AssetDatabase.DeleteAsset(timed);
                AssetDatabase.DeleteAsset(untimed);
            }
        }

        [Test]
        public void Balls_that_miss_walls_and_bumpers_are_a_warning_with_a_Fix_that_never_blocks_an_update()
        {
            int ball = LayerMask.NameToLayer(MiniGolfSetup.BallLayerName), walkthrough = LayerMask.NameToLayer("Walkthrough");
            Physics.IgnoreLayerCollision(ball, walkthrough, true);   // a project set up before walls moved to Walkthrough
            try
            {
                CollectionAssert.IsEmpty(Issues(Names.ProjectNotSetUp), "not an error: a project set up before 1.0 still uploads");
                FixClears(Names.BallMissesWalls, null, error: false);
                Assert.IsFalse(Physics.GetIgnoreLayerCollision(ball, walkthrough));
            }
            finally
            {
                Physics.IgnoreLayerCollision(ball, walkthrough, false);
            }
        }

        [Test]
        public void A_wall_players_bump_into_doesnt_block_the_build()
        {
            BoxOnTheGreen("Rail").sharedMaterial = MiniGolfPrefabs.LoadSurface("Wall");

            Assert.IsTrue(Build(acceptFix: false));
            Assert.AreEqual(0, offers + blocks);
        }

        // ---- Panels and scoreboards ------------------------------------------------------------

        [Test]
        public void A_panel_with_no_manager_is_linked_by_the_Fix()
        {
            GolfPanel panel = hole.GetComponentInChildren<GolfPanel>(true);
            panel.manager = null;

            FixClears(Names.PanelWithoutManager, panel);
            Assert.AreSame(manager, panel.manager);
        }

        [Test]
        public void A_scoreboard_with_no_manager_or_course_is_linked_by_the_Fix()
        {
            GolfScoreboard board = course.GetComponentInChildren<GolfScoreboard>(true);
            board.manager = null;
            board.course = null;

            FixClears(Names.ScoreboardWithoutManager, board);
            FixClears(Names.ScoreboardWithoutCourse, board);
            Assert.AreSame(manager, board.manager);
            Assert.AreSame(course, board.course);
        }

        [Test]
        public void A_scoreboard_with_no_text_is_given_the_text_inside_it()
        {
            GolfScoreboard board = course.GetComponentInChildren<GolfScoreboard>(true);
            TMPro.TextMeshPro table = board.table;
            board.table = null;

            FixClears(Names.ScoreboardWithoutText, board);
            Assert.AreSame(table, board.table);
        }

        [Test]
        public void A_scoreboard_with_no_text_and_none_inside_it_is_an_error()
        {
            GolfScoreboard board = course.GetComponentInChildren<GolfScoreboard>(true);
            PrefabUtility.UnpackPrefabInstance(course.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            Object.DestroyImmediate(board.table.gameObject);
            board.table = null;

            FiresAsErrorWithNoFix(Names.ScoreboardWithoutText, board);
        }

        // ---- Fixing everything -----------------------------------------------------------------

        [Test]
        public void Fix_all_errors_fixes_every_error_that_has_a_Fix()
        {
            kit.manager = null;
            course.layoutVersion = 0;
            hole.bounds[0].isTrigger = false;
            hole.par = 0;   // no Fix: left for the creator

            List<MiniGolfValidator.Issue> left = MiniGolfValidator.FixErrors(MiniGolfValidator.Validate());

            CollectionAssert.AreEqual(new[] { Names.ParBelowOne }, left.Select(i => i.Name));
        }

        // ---- Before every build ----------------------------------------------------------------

        private int offers;
        private int blocks;

        private bool Build(bool acceptFix)
        {
            LogAssert.ignoreFailingMessages = true;   // the build check logs its errors to the Console
            offers = blocks = 0;
            return MiniGolfValidator.CheckBeforeBuild(errors => { offers++; return acceptFix; }, errors => blocks++);
        }

        [Test]
        public void A_scene_with_no_errors_builds_without_asking()
        {
            hole.tee.position += Vector3.up * 0.1f;   // a warning never blocks

            Assert.IsTrue(Build(acceptFix: false));
            Assert.AreEqual(0, offers + blocks);
        }

        [Test]
        public void A_scene_with_no_mini_golf_builds()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            Assert.IsTrue(new GolfRefreshBeforeBuild().OnBuildRequested(VRCSDKRequestedBuildType.Scene));
        }

        [Test]
        public void An_error_blocks_the_build_when_the_creator_declines_the_Fix()
        {
            GolfCourse copy = MiniGolfInstaller.AddToScene();
            copy.courseId = course.courseId;

            Assert.IsFalse(Build(acceptFix: false));
            Assert.AreEqual(1, offers);
            Assert.AreEqual(course.courseId, copy.courseId, "nothing was changed");
        }

        [Test]
        public void Accepting_the_Fix_fixes_the_errors_and_the_build_goes_ahead()
        {
            GolfCourse copy = MiniGolfInstaller.AddToScene();
            copy.courseId = course.courseId;

            Assert.IsTrue(Build(acceptFix: true));
            Assert.AreNotEqual(course.courseId, copy.courseId);
        }

        [Test]
        public void An_error_with_no_Fix_blocks_the_build_without_offering_one()
        {
            hole.par = 0;

            Assert.IsFalse(Build(acceptFix: true));
            Assert.AreEqual(0, offers);
            Assert.AreEqual(1, blocks);
        }

        [Test]
        public void Errors_left_after_the_Fix_still_block_the_build()
        {
            hole.par = 0;
            course.layoutVersion = 0;

            Assert.IsFalse(Build(acceptFix: true));
            Assert.AreEqual(1, offers);
            Assert.AreEqual(1, blocks);
            Assert.AreEqual(1, course.layoutVersion, "what could be fixed was");
        }

        [Test]
        public void Every_course_has_a_Course_ID_before_a_build()
        {
            // A course added by hand, never selected or refreshed.
            var lone = new GameObject("Hand-made Course").AddComponent<GolfCourse>();
            lone.transform.SetParent(manager.transform);
            Assert.IsTrue(string.IsNullOrEmpty(lone.courseId));

            Build(acceptFix: false);

            Assert.IsFalse(string.IsNullOrEmpty(lone.courseId));
        }
    }
}
