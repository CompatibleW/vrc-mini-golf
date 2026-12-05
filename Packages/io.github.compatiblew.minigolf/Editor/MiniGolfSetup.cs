using System.Collections.Generic;
using System.IO;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Compatible.MiniGolf.Editor
{
    /// <summary>
    /// The project-wide part of Add to Scene: the U# assembly definition, a program asset per
    /// script, and the ball layer + collision matrix. Safe to run again.
    /// </summary>
    public static class MiniGolfSetup
    {
        public const string PackageRoot = "Packages/io.github.compatiblew.minigolf";
        public const string RuntimeAsmdef = PackageRoot + "/Runtime/Compatible.MiniGolf.Runtime.asmdef";
        public const string UdonAsmdefPath = PackageRoot + "/Runtime/Compatible.MiniGolf.Runtime.U#.asset";
        public const string ScriptsFolder = PackageRoot + "/Runtime/Scripts";
        public const string ProgramsFolder = PackageRoot + "/Runtime/Programs";
        public const string BallLayerName = GolfBall.BallLayerName;

        /// <summary>
        /// VRChat's Walkthrough layer: players walk through what is on it, everything else collides
        /// with it. Walls and bumpers go on it (#66), so players never stand on them; the ball still
        /// bounces off them.
        /// </summary>
        public const int WalkthroughLayer = 17;
        /// <summary>VRChat's layers for other players and the local player.</summary>
        public const int PlayerLayer = 9, PlayerLocalLayer = 10;

        // VRChat's reserved layers the ball must never collide with.
        private static readonly int[] BallIgnores =
        {
            5,  // UI
            PlayerLayer,
            PlayerLocalLayer,
            12, // UiMenu
            13, // Pickup (the putter is a trigger anyway)
            14, // PickupNoEnvironment
            18, // MirrorReflection
            19, // InternalUI
        };

        /// <summary>
        /// What <see cref="SetUpProject"/> would still change in this project, in plain words for
        /// the installer's confirmation. Empty when the project is already set up.
        /// </summary>
        public static List<string> PendingProjectChanges()
        {
            List<string> changes = RequiredProjectChanges();
            if (BallsMissWalls()) changes.Add("Sets the collision matrix so that balls hit walls and bumpers (VRChat's Walkthrough layer).");
            return changes;
        }

        /// <summary>
        /// The changes in <see cref="PendingProjectChanges"/> the game has needed since before 1.0,
        /// without which it can't play. (Balls hitting the Walkthrough layer came with 1.0's walls
        /// moving there, so a project without it still uploads: ADR 0009.)
        /// </summary>
        public static List<string> RequiredProjectChanges()
        {
            var changes = new List<string>();
            int layer = LayerMask.NameToLayer(BallLayerName);
            if (layer < 0) changes.Add("Adds the '" + BallLayerName + "' layer for the balls (in the first free user layer).");
            if (layer < 0 || !BallCollisionsSet(layer))
                changes.Add("Sets the collision matrix so that balls never hit players, pickups, UI or each other.");
            if (AssetDatabase.LoadAssetAtPath<UdonSharpAssemblyDefinition>(UdonAsmdefPath) == null || MissingProgramAssets())
                changes.Add("Creates the Udon programs for the package's scripts.");
            return changes;
        }

        /// <summary>Whether this project's balls pass through the Walkthrough layer, and so through walls and bumpers.</summary>
        public static bool BallsMissWalls()
        {
            int layer = LayerMask.NameToLayer(BallLayerName);
            return layer >= 0 && Physics.GetIgnoreLayerCollision(layer, WalkthroughLayer);
        }

        /// <summary>Make every project-wide change the game needs. Returns the ball layer, or -1.</summary>
        public static int SetUpProject()
        {
            EnsureUdonAssemblyDefinition();
            if (EnsureProgramAssets()) UdonSharpProgramAsset.CompileAllCsPrograms(true);
            return EnsureBallLayer(true);
        }

        public static void EnsureUdonAssemblyDefinition()
        {
            if (AssetDatabase.LoadAssetAtPath<UdonSharpAssemblyDefinition>(UdonAsmdefPath) != null) return;
            var asmdef = AssetDatabase.LoadAssetAtPath<AssemblyDefinitionAsset>(RuntimeAsmdef);
            if (asmdef == null)
            {
                Debug.LogError("[VRC Mini Golf] Missing " + RuntimeAsmdef);
                return;
            }
            var def = ScriptableObject.CreateInstance<UdonSharpAssemblyDefinition>();
            def.sourceAssembly = asmdef;
            AssetDatabase.CreateAsset(def, UdonAsmdefPath);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Give every U# script in the package a program asset. True when one was created.</summary>
        public static bool EnsureProgramAssets()
        {
            if (!AssetDatabase.IsValidFolder(ProgramsFolder))
            {
                AssetDatabase.CreateFolder(PackageRoot + "/Runtime", "Programs");
            }
            bool created = false;
            foreach (MonoScript script in UdonSharpScripts())
            {
                if (UdonSharpEditorUtility.GetUdonSharpProgramAsset(script.GetClass()) != null) continue;
                var program = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                program.sourceCsScript = script;
                string assetPath = ProgramsFolder + "/" + Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(script)) + ".asset";
                AssetDatabase.CreateAsset(program, assetPath);
                created = true;
            }
            if (!created) return false;
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return true;
        }

        private static bool MissingProgramAssets()
        {
            foreach (MonoScript script in UdonSharpScripts())
                if (UdonSharpEditorUtility.GetUdonSharpProgramAsset(script.GetClass()) == null) return true;
            return false;
        }

        private static IEnumerable<MonoScript> UdonSharpScripts()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:MonoScript", new[] { ScriptsFolder }))
            {
                var script = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(guid));
                System.Type type = script != null ? script.GetClass() : null;
                if (type != null && typeof(UdonSharpBehaviour).IsAssignableFrom(type)) yield return script;
            }
        }

        private static bool BallCollisionsSet(int layer)
        {
            foreach (int other in BallIgnores)
                if (!Physics.GetIgnoreLayerCollision(layer, other)) return false;
            return Physics.GetIgnoreLayerCollision(layer, layer);
        }

        /// <summary>Find or create the ball layer. Returns its index, or -1.</summary>
        public static int EnsureBallLayer(bool setCollisions)
        {
            int layer = LayerMask.NameToLayer(BallLayerName);
            if (layer < 0)
            {
                var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
                SerializedProperty layers = tagManager.FindProperty("layers");
                for (int i = 22; i <= 31; i++)
                {
                    SerializedProperty p = layers.GetArrayElementAtIndex(i);
                    if (string.IsNullOrEmpty(p.stringValue))
                    {
                        p.stringValue = BallLayerName;
                        tagManager.ApplyModifiedProperties();
                        layer = i;
                        Debug.Log("[VRC Mini Golf] Created layer '" + BallLayerName + "' at index " + i + ".");
                        break;
                    }
                }
                if (layer < 0)
                {
                    Debug.LogError("[VRC Mini Golf] No free user layer (22-31) for the ball. Free one and run Add to Scene again.");
                    return -1;
                }
            }
            if (setCollisions)
            {
                foreach (int other in BallIgnores)
                {
                    Physics.IgnoreLayerCollision(layer, other, true);
                }
                Physics.IgnoreLayerCollision(layer, layer, true);  // balls never hit each other
                Physics.IgnoreLayerCollision(layer, WalkthroughLayer, false);  // but do hit walls and bumpers
            }
            return layer;
        }
    }
}
