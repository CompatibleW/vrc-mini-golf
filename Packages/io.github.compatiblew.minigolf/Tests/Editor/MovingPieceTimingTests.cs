using System.Collections;
using System.Collections.Generic;
using System.IO;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Pieces = Compatible.MiniGolf.Editor.MiniGolfPrefabs.Pieces;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// A moving piece's Period and Phase offset are play values, so they live in the world
    /// (ADR 0009, #107): a placed Windmill or Slider keeps its timing in the scene, and a later
    /// package version that changes the piece prefab's timing never retimes it.
    /// </summary>
    public class MovingPieceTimingTests
    {
        private static readonly string[] Timing = { nameof(GolfMovingPiece.period), nameof(GolfMovingPiece.phaseOffset) };

        public static IEnumerable<string> MovingPieces => Pieces.Moving;

        [SetUp]
        public void EmptyScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [TearDown]
        public void ClearScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        /// <summary>A piece dragged in from the package's prefabs, as a creator places one: nothing kept in the scene.</summary>
        private static GolfMovingPiece Dragged(string piece)
        {
            return ((GameObject)PrefabUtility.InstantiatePrefab(MiniGolfPrefabs.LoadPiece(piece))).GetComponent<GolfMovingPiece>();
        }

        [TestCaseSource(nameof(MovingPieces))]
        public void A_moving_piece_placed_by_the_package_keeps_its_period_and_phase_offset_in_the_scene(string piece)
        {
            GolfMovingPiece placed = MiniGolfPrefabs.InstantiatePiece(piece, null, "Test").GetComponent<GolfMovingPiece>();

            CollectionAssert.IsSubsetOf(Timing, InstallerTests.KeptInScene(placed));
        }

        [TestCaseSource(nameof(MovingPieces))]
        public void Keeping_the_play_values_of_a_dragged_in_piece_keeps_its_timing(string piece)
        {
            GolfMovingPiece dragged = Dragged(piece);
            CollectionAssert.IsNotEmpty(MiniGolfPrefabs.TimingFromPackage(dragged), "dragged in, it takes its timing from the package");

            MiniGolfPrefabs.KeepPlayValuesInScene(dragged.gameObject);

            CollectionAssert.IsSubsetOf(Timing, InstallerTests.KeptInScene(dragged));
            CollectionAssert.IsEmpty(MiniGolfPrefabs.TimingFromPackage(dragged));
        }

        [UnityTest]
        public IEnumerator A_moving_piece_dragged_into_the_scene_has_its_timing_kept_by_the_editor()
        {
            // As the editor places a prefab dragged in from the Project window: one undoable creation.
            var go = (GameObject)PrefabUtility.InstantiatePrefab(MiniGolfPrefabs.LoadPiece(Pieces.Slider));
            Undo.RegisterCreatedObjectUndo(go, "Create Slider");
            GolfMovingPiece dragged = go.GetComponent<GolfMovingPiece>();

            for (int frame = 0; frame < 20 && MiniGolfPrefabs.TimingFromPackage(dragged).Length > 0; frame++) yield return null;

            CollectionAssert.IsSubsetOf(Timing, InstallerTests.KeptInScene(dragged));
        }

        [Test]
        public void Keeping_a_pieces_timing_keeps_the_phase_offset_the_creator_set()
        {
            GolfMovingPiece dragged = Dragged(Pieces.Windmill);
            dragged.phaseOffset = 0.25f;
            MiniGolfPrefabs.RecordOverride(dragged);

            MiniGolfPrefabs.KeepPlayValuesInScene(dragged.gameObject);

            Assert.AreEqual(0.25f, dragged.phaseOffset);
            Assert.AreEqual(MiniGolfPrefabs.LoadPiece(Pieces.Windmill).GetComponent<GolfMovingPiece>().period, dragged.period);
            CollectionAssert.IsSubsetOf(Timing, InstallerTests.KeptInScene(dragged));
        }

        [Test]
        public void A_later_version_changing_the_pieces_default_period_doesnt_change_a_placed_pieces_period()
        {
            string path = MiniGolfPrefabs.PiecesFolder + "/" + Pieces.Windmill + ".prefab";
            byte[] shipped = File.ReadAllBytes(path);
            float period = MiniGolfPrefabs.LoadPiece(Pieces.Windmill).GetComponent<GolfMovingPiece>().period;
            try
            {
                GolfMovingPiece placed = MiniGolfPrefabs.InstantiatePiece(Pieces.Windmill, null, "Test").GetComponent<GolfMovingPiece>();
                GolfMovingPiece unkept = Dragged(Pieces.Windmill);

                // The update: the prefab's default period changes.
                GameObject contents = PrefabUtility.LoadPrefabContents(path);
                contents.GetComponent<GolfMovingPiece>().period = period + 3f;
                PrefabUtility.SaveAsPrefabAsset(contents, path);
                PrefabUtility.UnloadPrefabContents(contents);

                Assert.AreEqual(period + 3f, unkept.period, "a piece that takes its timing from the prefab is retimed by the update");
                Assert.AreEqual(period, placed.period, "the placed piece keeps its period");
            }
            finally
            {
                File.WriteAllBytes(path, shipped);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
        }
    }
}
