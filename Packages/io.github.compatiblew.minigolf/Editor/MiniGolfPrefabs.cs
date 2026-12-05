using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Compatible.MiniGolf.Editor
{
    /// <summary>
    /// The package's prefabs and shared assets, and placing instances of them. Their GUIDs and
    /// the object IDs inside them are frozen for 1.x (ADR 0009): edit them in Unity, never
    /// regenerate them.
    /// </summary>
    public static class MiniGolfPrefabs
    {
        public const string PrefabsFolder = MiniGolfSetup.PackageRoot + "/Runtime/Prefabs";
        public const string MaterialsFolder = MiniGolfSetup.PackageRoot + "/Runtime/Materials";
        public const string SurfacesFolder = MiniGolfSetup.PackageRoot + "/Runtime/Surfaces";
        public const string PiecesFolder = MiniGolfSetup.PackageRoot + "/Runtime/Pieces";

        // The prefabs placed by the editor tools. Start Station, Scoreboard and Tee Panel come
        // nested inside Course and Hole.
        public const string Course = "Course";
        public const string Hole = "Hole";
        public const string PlayerKit = "Player Kit";
        /// <summary>The world's catalog of cosmetics: one per world, placed with the manager.</summary>
        public const string Catalog = "Catalog";
        /// <summary>The world's sound set, with the starter sounds: one per world, placed with the manager.</summary>
        public const string SoundSet = "Sound Set";

        /// <summary>
        /// The starter pieces, in <see cref="PiecesFolder"/>. Each has its pivot at the centre of
        /// its first join, on its base, and runs along +z from there.
        /// </summary>
        public static class Pieces
        {
            public const string Straight1 = "Straight 1 m";
            public const string Straight2 = "Straight 2 m";
            public const string Corner = "Corner";
            public const string End = "End";
            public const string Ramp = "Ramp";
            public const string Hump = "Hump";
            public const string OpenSquare = "Open Square";
            public const string BumperPost = "Bumper Post";
            public const string BankWedge = "Bank Wedge";
            /// <summary>A moving piece: sails turning in front of a house the ball rolls through.</summary>
            public const string Windmill = "Windmill";
            /// <summary>A moving piece: a block sliding across the green and back.</summary>
            public const string Slider = "Slider";
            /// <summary>A loop of 0.3 m radius on a 2 × 2 m square: in along one lane, out along its neighbour (+x), heading on.</summary>
            public const string Loop = "Loop";
            /// <summary>
            /// An open square whose green dishes down to a cup at its centre (#75), so a ball that dies
            /// near the cup rolls in. Its <see cref="CupSpot"/> marks where the cup goes.
            /// </summary>
            public const string DishedCup = "Dished Cup";

            /// <summary>
            /// A marker object in a piece made for a cup (the Dished Cup): where the cup goes, on its
            /// green. Snap to surface puts a cup on the piece there.
            /// </summary>
            public const string CupSpot = "Cup Spot";

            public static readonly string[] All = { Straight1, Straight2, Corner, End, Ramp, Hump, OpenSquare, BumperPost, BankWedge, Windmill, Slider, Loop, DishedCup };
            /// <summary>The pieces with a part that moves on the server clock (GolfMovingPiece).</summary>
            public static readonly string[] Moving = { Windmill, Slider };
        }

        public static GameObject Load(string prefabName)
        {
            return LoadFrom(PrefabsFolder, prefabName);
        }

        public static GameObject LoadPiece(string pieceName)
        {
            return LoadFrom(PiecesFolder, pieceName);
        }

        private static GameObject LoadFrom(string folder, string prefabName)
        {
            string path = folder + "/" + prefabName + ".prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) throw new System.InvalidOperationException("[VRC Mini Golf] Missing prefab " + path + ". Reinstall the package.");
            return prefab;
        }

        /// <summary>Place an instance of one of the package's prefabs, as one undoable step.</summary>
        public static GameObject Instantiate(string prefabName, Transform parent, string undoName)
        {
            return Place(Load(prefabName), parent, undoName);
        }

        /// <summary>Place a starter piece, as one undoable step. A moving piece's timing is kept in the scene.</summary>
        public static GameObject InstantiatePiece(string pieceName, Transform parent, string undoName)
        {
            GameObject piece = Place(LoadPiece(pieceName), parent, undoName);
            KeepPlayValuesInScene(piece);
            return piece;
        }

        private static GameObject Place(GameObject prefab, Transform parent, string undoName)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
                go.transform.SetAsLastSibling();
            }
            Undo.RegisterCreatedObjectUndo(go, undoName);
            return go;
        }

        /// <summary>The see-through material a hole's flag fades through (GolfHole.flagFadeMaterial).</summary>
        public const string FlagFadeMaterial = "Flag Fade";

        /// <summary>The cup's art on the Hole prefab, and its material and mesh: a real-looking hole in the green (#76).</summary>
        public const string CupHole = "Cup Hole";

        public static Material LoadMaterial(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/" + name + ".mat");
        }

        public static PhysicMaterial LoadSurface(string name)
        {
            return AssetDatabase.LoadAssetAtPath<PhysicMaterial>(SurfacesFolder + "/" + name + ".physicMaterial");
        }

        /// <summary>
        /// Save an edit made by code to an object in a prefab instance as an override. (The
        /// inspector does this itself; without it, the edit is lost when the scene is saved.)
        /// </summary>
        public static void RecordOverride(Object edited)
        {
            if (PrefabUtility.IsPartOfPrefabInstance(edited)) PrefabUtility.RecordPrefabInstancePropertyModifications(edited);
        }

        // ---- Play values live in the world (ADR 0009) --------------------------------------

        private static readonly string[] HolePlayValues =
        {
            nameof(GolfHole.par), nameof(GolfHole.cupRadius), nameof(GolfHole.useWorldGreenSpeed), nameof(GolfHole.greenSpeed),
            nameof(GolfHole.useWorldCupForgiveness), nameof(GolfHole.cupForgiveness), nameof(GolfHole.colliderContactOffset),
        };
        private static readonly string[] CourseValues = { nameof(GolfCourse.layoutVersion) };
        private static readonly string[] BallPlayValues = { nameof(GolfBall.radius) };
        private static readonly string[] PutterPlayValues = { nameof(GolfPutter.faceRadius) };
        private static readonly string[] KitPlayValues =
        {
            nameof(GolfPlayerKit.autoSize), nameof(GolfPlayerKit.manualLength), nameof(GolfPlayerKit.headScale),
            nameof(GolfPlayerKit.freeSwing), nameof(GolfPlayerKit.showAimGuide),
        };
        /// <summary>A moving piece's timing (ADR 0006): where its part is at any server time.</summary>
        private static readonly string[] MovingPiecePlayValues = { nameof(GolfMovingPiece.period), nameof(GolfMovingPiece.phaseOffset) };

        /// <summary>
        /// Store a new hole's play values in the scene, so that a default changed by a later
        /// package update reaches only holes made after it.
        /// </summary>
        public static void KeepPlayValuesInScene(GolfHole hole)
        {
            KeepInScene(hole, HolePlayValues);
        }

        /// <summary>Store a new course's layout version in the scene: only the creator ever changes it.</summary>
        public static void KeepPlayValuesInScene(GolfCourse course)
        {
            KeepInScene(course, CourseValues);
        }

        /// <summary>Store the kit template's play values in the scene (see <see cref="KeepPlayValuesInScene(GolfHole)"/>).</summary>
        public static void KeepPlayValuesInScene(GolfPlayerKit kit)
        {
            KeepInScene(kit, KitPlayValues);
            if (kit.ball != null) KeepInScene(kit.ball, BallPlayValues);
            if (kit.putter != null) KeepInScene(kit.putter, PutterPlayValues);
        }

        /// <summary>
        /// Store the timing (Period, Phase offset) of every moving piece in something just placed
        /// (a piece, or a hole or prefab of the creator's holding some) where it was placed (#107),
        /// so a later package version that retimes the Windmill or Slider prefab never retimes a
        /// piece already placed. Only timing still read from the package's own prefabs is stored:
        /// timing a prefab of the creator's sets stays in that prefab. As its own undo step unless
        /// <paramref name="undoable"/> is false (placed by hand: undoing the placement undoes it all).
        /// </summary>
        public static void KeepPlayValuesInScene(GameObject placed, bool undoable = true)
        {
            foreach (GolfMovingPiece piece in placed.GetComponentsInChildren<GolfMovingPiece>(true))
            {
                string[] fromPackage = TimingFromPackage(piece);
                if (fromPackage.Length > 0) KeepInScene(piece, fromPackage, undoable);
            }
        }

        /// <summary>
        /// The moving piece's timing fields (Period, Phase offset) that still take their value from
        /// one of the package's prefabs, so a package update could change them: set neither on the
        /// piece where it is placed nor in any prefab of the creator's in between.
        /// </summary>
        public static string[] TimingFromPackage(GolfMovingPiece piece)
        {
            return MovingPiecePlayValues.Where(path => FromPackage(piece, path)).ToArray();
        }

        /// <summary>
        /// Whether a field's value comes from the package's assets: walking from the object to the
        /// prefab it is an instance of, and on to that prefab's own source, the first one that sets
        /// the field (overrides it, or isn't an instance at all) is one of the package's.
        /// </summary>
        private static bool FromPackage(Object o, string propertyPath)
        {
            while (PrefabUtility.IsPartOfPrefabInstance(o))
            {
                Object source = PrefabUtility.GetCorrespondingObjectFromSource(o);
                if (source == null) return false;   // its prefab is missing: nothing to update from
                PropertyModification[] mods = PrefabUtility.GetPropertyModifications(o) ?? new PropertyModification[0];
                if (mods.Any(m => m.target == source && m.propertyPath == propertyPath)) return InPackage(o);
                o = source;
            }
            return InPackage(o);
        }

        private static bool InPackage(Object o)
        {
            return EditorUtility.IsPersistent(o) && AssetDatabase.GetAssetPath(o).StartsWith(MiniGolfSetup.PackageRoot + "/");
        }

        /// <summary>
        /// Record these fields of a prefab instance's component as overrides, even where they still
        /// equal the prefab's value, so the scene holds them and a prefab update can't change them.
        /// </summary>
        private static void KeepInScene(Component instance, string[] propertyPaths, bool undoable = true)
        {
            Object source = PrefabUtility.GetCorrespondingObjectFromSource(instance);
            GameObject root = PrefabUtility.GetNearestPrefabInstanceRoot(instance);
            if (source == null || root == null) return;
            // Edits not yet recorded as overrides would be lost when the list is set below.
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                RecordOverride(t.gameObject);
                foreach (Component c in t.GetComponents<Component>())
                    if (c != null) RecordOverride(c);
            }
            List<PropertyModification> mods = (PrefabUtility.GetPropertyModifications(root) ?? new PropertyModification[0]).ToList();
            var serialized = new SerializedObject(instance);
            bool added = false;
            foreach (string path in propertyPaths)
            {
                if (mods.Any(m => m.target == source && m.propertyPath == path)) continue;
                SerializedProperty p = serialized.FindProperty(path);
                if (p == null) throw new System.ArgumentException("No field '" + path + "' on " + instance.GetType().Name);
                mods.Add(new PropertyModification { target = source, propertyPath = path, value = ValueOf(p) });
                added = true;
            }
            if (!added) return;
            // One undo step with the edit that called for it, and a scene to save.
            if (undoable) Undo.RegisterCompleteObjectUndo(PrefabUtility.GetPrefabInstanceHandle(root), "Keep play values in scene");
            PrefabUtility.SetPropertyModifications(root, mods.ToArray());
            if (root.scene.IsValid()) EditorSceneManager.MarkSceneDirty(root.scene);
        }

        private static string ValueOf(SerializedProperty p)
        {
            switch (p.propertyType)
            {
                case SerializedPropertyType.Float: return p.floatValue.ToString("R", CultureInfo.InvariantCulture);
                case SerializedPropertyType.Boolean: return p.boolValue ? "1" : "0";
                case SerializedPropertyType.Integer: return p.intValue.ToString(CultureInfo.InvariantCulture);
                default: throw new System.NotSupportedException("Can't keep a " + p.propertyType + " field (" + p.propertyPath + ") in the scene.");
            }
        }
    }

    /// <summary>
    /// Keeps the timing of a moving piece a creator places by hand (dragged in from the Project
    /// window, pasted or duplicated) in the scene, as the package's own tools do (#107). It acts
    /// only on objects created in the editor (an undone delete brings one back the same way),
    /// never on a scene being opened: pieces already in a scene get the validator's
    /// piece-timing-not-kept warning instead (ADR 0009).
    /// </summary>
    [InitializeOnLoad]
    internal static class KeepPlacedPieceTiming
    {
        static KeepPlacedPieceTiming()
        {
            ObjectChangeEvents.changesPublished += OnChanges;
        }

        private static void OnChanges(ref ObjectChangeEventStream stream)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            for (int i = 0; i < stream.length; i++)
            {
                if (stream.GetEventType(i) != ObjectChangeKind.CreateGameObjectHierarchy) continue;
                stream.GetCreateGameObjectHierarchyEvent(i, out CreateGameObjectHierarchyEventArgs created);
                if (EditorUtility.InstanceIDToObject(created.instanceId) is GameObject placed && !EditorUtility.IsPersistent(placed))
                    MiniGolfPrefabs.KeepPlayValuesInScene(placed, undoable: false);
            }
        }
    }
}
