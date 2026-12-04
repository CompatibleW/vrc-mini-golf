using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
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

            public static readonly string[] All = { Straight1, Straight2, Corner, End, Ramp, Hump, OpenSquare, BumperPost, BankWedge };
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

        /// <summary>Place a starter piece, as one undoable step.</summary>
        public static GameObject InstantiatePiece(string pieceName, Transform parent, string undoName)
        {
            return Place(LoadPiece(pieceName), parent, undoName);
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
        /// Record these fields of a prefab instance's component as overrides, even where they still
        /// equal the prefab's value, so the scene holds them and a prefab update can't change them.
        /// </summary>
        private static void KeepInScene(Component instance, string[] propertyPaths)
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
            if (added) PrefabUtility.SetPropertyModifications(root, mods.ToArray());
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
}
