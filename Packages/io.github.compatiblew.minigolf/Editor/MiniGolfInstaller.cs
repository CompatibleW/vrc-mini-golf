using System.Collections.Generic;
using System.Linq;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase;

namespace Compatible.MiniGolf.Editor
{
    /// <summary>
    /// The installer: Tools > VRC Mini Golf > Add to Scene. In a scene with no golf manager it
    /// places the manager, the player kit template, the catalog and a course you can play in ClientSim straight
    /// away; in a scene that has one, it adds only another course.
    /// </summary>
    public static class MiniGolfInstaller
    {
        private const float GreenTop = 0.05f;      // a piece's green, above its base
        private const float LaneLength = 5f;
        private const float CourseGap = 3f;

        [MenuItem("Tools/VRC Mini Golf/Add to Scene", priority = 0)]
        private static void AddToSceneMenu()
        {
            bool hasManager = Object.FindObjectsOfType<GolfManager>(true).Length > 0;
            List<string> projectChanges = MiniGolfSetup.PendingProjectChanges();
            bool openGettingStarted = false;
            if (!hasManager || projectChanges.Count > 0)
            {
                int choice = EditorUtility.DisplayDialogComplex("Add VRC Mini Golf to the scene",
                    ConfirmationText(projectChanges, hasManager), "Add to Scene", "Cancel", "Add and open Getting started");
                if (choice == 1) return;
                openGettingStarted = choice == 2;
            }
            GolfCourse course = AddToScene();
            if (course == null) return;
            Selection.activeGameObject = course.gameObject;
            EditorGUIUtility.PingObject(course.gameObject);
            if (openGettingStarted) Application.OpenURL(GettingStartedUrl());
        }

        /// <summary>Getting started: the package's documentation link (the published page when the package can't be found).</summary>
        public static string GettingStartedUrl()
        {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(MiniGolfInstaller).Assembly);
            return package != null && !string.IsNullOrEmpty(package.documentationUrl)
                ? package.documentationUrl
                : MiniGolfDocs.PageUrl(MiniGolfDocs.GettingStartedPage);
        }

        private static string ConfirmationText(List<string> projectChanges, bool hasManager)
        {
            string text = "";
            if (projectChanges.Count > 0)
                text += "Changes to your project:\n" + string.Join("\n", projectChanges.Select(c => "• " + c)) + "\n\n";
            text += hasManager
                ? "Adds another course to this scene: a start station, a scoreboard and one placeholder hole."
                : "Adds to this scene: a golf manager, the player kit template, the world's catalog of cosmetics, its starter sounds and a course with a start station, a scoreboard and one placeholder hole you can play in ClientSim straight away.";
            if (!hasManager && Object.FindObjectOfType<VRC_SceneDescriptor>() == null)
                text += " The scene has no VRChat world descriptor, so it also adds one (VRCWorld) and a ground plane.";
            text += "\n\nNext: Getting started explains how to build your own holes.";
            return text;
        }

        /// <summary>
        /// Add to Scene without asking: sets up the project, then adds a manager and the kit template
        /// if the scene has no manager, and always one new course. Returns the new course, or null
        /// when the project can't be set up.
        /// </summary>
        public static GolfCourse AddToScene()
        {
            int ballLayer = MiniGolfSetup.SetUpProject();
            if (ballLayer < 0) return null;

            Undo.SetCurrentGroupName("Add to Scene");
            int group = Undo.GetCurrentGroup();

            GolfManager manager = Object.FindObjectsOfType<GolfManager>(true).FirstOrDefault();
            bool newWorld = false;
            if (manager == null)
            {
                newWorld = Object.FindObjectOfType<VRC_SceneDescriptor>() == null;
                manager = AddManager(ballLayer);
            }

            GolfCourse[] existing = Object.FindObjectsOfType<GolfCourse>(true);
            GolfCourse course = AddCourse(manager, existing.Length + 1);
            if (existing.Length > 0) PlaceBeside(course, existing);
            if (newWorld) AddWorld(course);

            GolfRefresh.RefreshAll();
            Undo.CollapseUndoOperations(group);
            return course;
        }

        /// <summary>
        /// Add a golf manager to a scene that has courses but no manager, with the Player Kit
        /// template (the one already in the scene, or a new one). The validator's Fix for a
        /// missing manager. Returns null when the project can't be set up.
        /// </summary>
        public static GolfManager AddManagerToScene()
        {
            int ballLayer = MiniGolfSetup.SetUpProject();
            if (ballLayer < 0) return null;
            Undo.SetCurrentGroupName("Add golf manager");
            int group = Undo.GetCurrentGroup();
            GolfManager manager = AddManager(ballLayer);
            GolfRefresh.RefreshAll();
            Undo.CollapseUndoOperations(group);
            return manager;
        }

        /// <summary>
        /// Give a manager with no Player Kit template one: the only kit in the scene, or a new one
        /// from the prefab when there is none. With several kits it does nothing (which to keep is
        /// the creator's choice).
        /// </summary>
        public static void EnsureKitTemplate(GolfManager manager)
        {
            if (manager.kitTemplate != null) return;
            int ballLayer = MiniGolfSetup.EnsureBallLayer(true);
            if (ballLayer >= 0) EnsureKitTemplate(manager, ballLayer);
        }

        private static GolfManager AddManager(int ballLayer)
        {
            var managerGo = new GameObject("Mini Golf");
            Undo.RegisterCreatedObjectUndo(managerGo, "Add to Scene");
            var manager = UdonSharpUndo.AddComponent<GolfManager>(managerGo);
            EnsureKitTemplate(manager, ballLayer);
            GolfCatalogTools.EnsureCatalog(manager);
            EnsureSoundSet(manager);
            return manager;
        }

        /// <summary>
        /// Give a manager with no sound set the starter one, from the package's prefab. The
        /// validator's Fix for a world made before sounds.
        /// </summary>
        public static GolfSoundSet EnsureSoundSet(GolfManager manager)
        {
            if (manager.soundSet != null) return manager.soundSet;
            GameObject go = MiniGolfPrefabs.Instantiate(MiniGolfPrefabs.SoundSet, manager.transform, "Add sound set");
            var set = go.GetComponent<GolfSoundSet>();
            GolfRefresh.Edit(manager, "Set sound set", () => manager.soundSet = set);
            return set;
        }

        private static void EnsureKitTemplate(GolfManager manager, int ballLayer)
        {
            GolfPlayerKit[] kits = Object.FindObjectsOfType<GolfPlayerKit>(true);
            if (kits.Length > 1) return;
            GolfPlayerKit kit = kits.Length == 1 ? kits[0] : AddKit(ballLayer);
            GolfRefresh.Edit(kit, "Set Player Kit template", () => kit.manager = manager);
            GolfRefresh.Edit(manager, "Set Player Kit template", () => manager.kitTemplate = kit);
        }

        private static GolfPlayerKit AddKit(int ballLayer)
        {
            GameObject kitGo = MiniGolfPrefabs.Instantiate(MiniGolfPrefabs.PlayerKit, null, "Add to Scene");
            kitGo.transform.position = new Vector3(-4f, 0f, -6f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(kitGo.transform);
            var kit = kitGo.GetComponent<GolfPlayerKit>();
            // The prefab can't know which index this project's ball layer got.
            if (kit.ball.gameObject.layer != ballLayer)
            {
                kit.ball.gameObject.layer = ballLayer;
                PrefabUtility.RecordPrefabInstancePropertyModifications(kit.ball.gameObject);
            }
            MiniGolfPrefabs.KeepPlayValuesInScene(kit);
            return kit;
        }

        private static GolfCourse AddCourse(GolfManager manager, int number)
        {
            GameObject courseGo = MiniGolfPrefabs.Instantiate(MiniGolfPrefabs.Course, manager.transform, "Add to Scene");
            courseGo.name = "Course " + number;
            PrefabUtility.RecordPrefabInstancePropertyModifications(courseGo);
            var course = courseGo.GetComponent<GolfCourse>();
            course.courseName = "Course " + number;
            GolfRefresh.Commit(course);
            MiniGolfPrefabs.KeepPlayValuesInScene(course);

            GameObject holeGo = MiniGolfPrefabs.Instantiate(MiniGolfPrefabs.Hole, course.transform, "Add to Scene");
            holeGo.transform.localPosition = new Vector3(0f, GreenTop, 0f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(holeGo.transform);
            var hole = holeGo.GetComponent<GolfHole>();
            hole.par = 2;
            GolfRefresh.Commit(hole);
            MiniGolfPrefabs.KeepPlayValuesInScene(hole);
            AddPlaceholderGeometry(holeGo.transform);
            return course;
        }

        /// <summary>
        /// A 5 m lane of starter pieces under the first hole, centred on it with its green level
        /// with the hole: an End round the tee, a 2 m and a 1 m straight, and an End round the cup.
        /// The creator replaces it with their own.
        /// </summary>
        private static void AddPlaceholderGeometry(Transform hole)
        {
            var root = new GameObject("Pieces").transform;
            root.SetParent(hole, false);
            root.SetAsFirstSibling();
            float baseY = -GreenTop, half = LaneLength / 2f;
            Piece(root, MiniGolfPrefabs.Pieces.End, new Vector3(0f, baseY, 1f - half), 180f);
            Piece(root, MiniGolfPrefabs.Pieces.Straight2, new Vector3(0f, baseY, 1f - half), 0f);
            Piece(root, MiniGolfPrefabs.Pieces.Straight1, new Vector3(0f, baseY, 3f - half), 0f);
            Piece(root, MiniGolfPrefabs.Pieces.End, new Vector3(0f, baseY, half - 1f), 0f);
        }

        private static void Piece(Transform parent, string pieceName, Vector3 pivot, float yaw)
        {
            GameObject piece = MiniGolfPrefabs.InstantiatePiece(pieceName, parent, "Add to Scene");
            piece.transform.localPosition = pivot;
            piece.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(piece.transform);
        }

        /// <summary>Move a new course to the side of the existing ones, so they never overlap.</summary>
        private static void PlaceBeside(GolfCourse course, GolfCourse[] existing)
        {
            Bounds others = Footprint(existing[0]);
            foreach (GolfCourse c in existing) others.Encapsulate(Footprint(c));
            Bounds mine = Footprint(course);
            course.transform.position += new Vector3(others.max.x + CourseGap - mine.min.x, 0f, 0f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(course.transform);
        }

        private static Bounds Footprint(GolfCourse course)
        {
            Bounds b = new Bounds(course.transform.position, Vector3.zero);
            foreach (Renderer r in course.GetComponentsInChildren<Renderer>(true)) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>For a scene with no world yet: a VRChat world descriptor facing the course, and ground.</summary>
        private static void AddWorld(GolfCourse course)
        {
            Bounds area = Footprint(course);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            Undo.RegisterCreatedObjectUndo(ground, "Add to Scene");
            ground.transform.position = new Vector3(area.center.x, 0f, area.center.z);
            ground.transform.localScale = new Vector3(4f, 1f, 4f);   // 40 m square: room for a few more courses
            GameObjectUtility.SetStaticEditorFlags(ground, StaticEditorFlags.BatchingStatic);

            foreach (string guid in AssetDatabase.FindAssets("VRCWorld t:Prefab"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith("/VRCWorld.prefab")) continue;
                var world = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                Undo.RegisterCreatedObjectUndo(world, "Add to Scene");
                world.transform.SetPositionAndRotation(course.transform.position + new Vector3(-1.2f, 0f, -5.5f), Quaternion.identity);
                return;
            }
            Debug.LogWarning("[VRC Mini Golf] VRCWorld prefab not found; add a VRChat world descriptor yourself.");
        }
    }
}
