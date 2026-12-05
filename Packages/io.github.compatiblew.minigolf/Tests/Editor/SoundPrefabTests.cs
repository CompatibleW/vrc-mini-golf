using System.IO;
using System.Linq;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Components;
using Names = Compatible.MiniGolf.Editor.MiniGolfValidator.Names;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Sounds and haptics as Add to Scene sets them up (spec #23): the world's sound set with the
    /// starter sounds, where the kit plays them, the course's falloff, and the start station's
    /// volume and haptics page.
    /// </summary>
    public class SoundPrefabTests
    {
        private GolfCourse course;
        private GolfManager manager;

        [SetUp]
        public void InstalledScene()
        {
            UploadedLayouts.FilePath = FileUtil.GetUniqueTempPathInProject();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            course = MiniGolfInstaller.AddToScene();
            manager = Object.FindObjectOfType<GolfManager>(true);
        }

        [TearDown]
        public void ClearScene()
        {
            FileUtil.DeleteFileOrDirectory(UploadedLayouts.FilePath);
            UploadedLayouts.FilePath = UploadedLayouts.ProjectFile;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test]
        public void Add_to_Scene_gives_the_world_a_sound_set_with_a_starter_sound_for_every_moment()
        {
            GolfSoundSet set = manager.soundSet;
            Assert.IsNotNull(set, "the world's sound set");
            Assert.IsTrue(InstallerTests.IsInstanceOf(set, "Sound Set"), "placed from the package's prefab");
            for (int sound = 0; sound < GolfSoundSet.SoundCount; sound++)
                Assert.IsNotNull(GolfSoundSet.PickClip(set.ClipsFor(sound), 0.5f), "sound " + sound + " has a clip");
            Assert.That(set.wallHit.Length, Is.GreaterThan(1), "wall hits vary, from a small random set");
            Assert.AreEqual(1f, manager.masterVolume, "full master volume");
        }

        [Test]
        public void Add_to_Scene_again_keeps_the_one_world_sound_set()
        {
            GolfSoundSet first = manager.soundSet;
            MiniGolfInstaller.AddToScene();
            Assert.AreSame(first, manager.soundSet);
            Assert.AreEqual(1, Object.FindObjectsOfType<GolfSoundSet>(true).Length);
        }

        [Test]
        public void A_new_course_uses_the_worlds_sounds_and_carries_them_about_10_m()
        {
            Assert.IsNull(course.soundSet, "no override");
            Assert.AreEqual(10f, course.soundFalloff, "falloff, metres");
        }

        [Test]
        public void The_starter_sounds_are_short_mono_clips_small_enough_for_Quest()
        {
            GolfSoundSet set = manager.soundSet;
            long bytes = 0;
            foreach (AudioClip clip in Enumerable.Range(0, GolfSoundSet.SoundCount).SelectMany(s => set.ClipsFor(s)).Distinct())
            {
                string path = AssetDatabase.GetAssetPath(clip);
                StringAssert.StartsWith(MiniGolfSetup.PackageRoot + "/Runtime/Sounds/", path, clip.name + " ships with the package");
                Assert.That(clip.length, Is.LessThanOrEqualTo(2f), clip.name + " is short");
                var importer = (AudioImporter)AssetImporter.GetAtPath(path);
                Assert.IsTrue(importer.forceToMono, clip.name + " is mono");
                Assert.AreEqual(AudioClipLoadType.DecompressOnLoad, importer.defaultSampleSettings.loadType, clip.name + " plays without streaming");
                Assert.AreEqual(AudioCompressionFormat.ADPCM, importer.defaultSampleSettings.compressionFormat, clip.name + " is compressed");
                bytes += new FileInfo(Path.GetFullPath(path)).Length;
            }
            Assert.That(bytes, Is.LessThan(1024 * 1024), "every starter sound together, before compression");
        }

        [Test]
        public void The_starter_sounds_have_their_synthesis_source_in_the_repo()
        {
            // The package lives at <repo>/PuttPutt Dev/Packages/<package>.
            string repo = Path.GetFullPath(Path.Combine(Path.GetFullPath(MiniGolfSetup.PackageRoot), "..", "..", ".."));
            FileAssert.Exists(Path.Combine(repo, "art", "sounds", "synthesize.py"));
        }

        [Test]
        public void The_ball_plays_its_sounds_in_3D_at_the_ball()
        {
            GolfBall ball = manager.kitTemplate.ball;
            AudioSource source = ball.ballAudio;
            Assert.IsNotNull(source, "the ball's audio source");
            Assert.AreSame(ball.gameObject, source.gameObject, "at the ball");
            AssertIn3D(source);
        }

        [Test]
        public void The_kit_plays_results_at_the_owners_head_and_clicks_and_the_rack_where_they_happen()
        {
            GolfPlayerKit kit = manager.kitTemplate;
            Assert.IsNotNull(kit.resultAudio, "results");
            Assert.IsTrue(kit.resultAudio.transform.IsChildOf(kit.transform));
            Assert.AreEqual(0f, kit.resultAudio.spatialBlend, "2D: at the player's head");
            Assert.IsFalse(kit.resultAudio.playOnAwake);

            Assert.IsNotNull(kit.localAudio, "clicks and the rack");
            Assert.IsTrue(kit.localAudio.transform.IsChildOf(kit.transform));
            Assert.AreNotSame(kit.ball.gameObject, kit.localAudio.gameObject, "it moves to where the sound is, so not on the ball");
            AssertIn3D(kit.localAudio);
        }

        private static void AssertIn3D(AudioSource source)
        {
            Assert.AreEqual(1f, source.spatialBlend, "3D");
            Assert.IsFalse(source.playOnAwake, "silent until something happens");
            Assert.AreEqual(AudioRolloffMode.Linear, source.rolloffMode, "silent past the falloff distance");
            var spatial = source.GetComponent<VRCSpatialAudioSource>();
            Assert.IsNotNull(spatial, "VRChat's spatial audio");
            Assert.IsTrue(spatial.UseAudioSourceVolumeCurve, "the falloff the game sets on the source is the one used");
        }

        [Test]
        public void The_start_station_has_a_sound_page_with_volume_and_haptics()
        {
            GolfPanel station = course.GetComponentsInChildren<GolfPanel>(true).Single(p => p.course == course);
            Assert.IsNotNull(station.soundPage, "sound page");
            Assert.IsFalse(station.soundPage.activeSelf, "the main page shows first");
            CollectionAssert.AreEquivalent(
                new[] { GolfPanel.ActVolumeDown, GolfPanel.ActVolumeUp, GolfPanel.ActToggleHaptics, GolfPanel.ActShowMain },
                station.soundPage.GetComponentsInChildren<GolfButton>(true).Select(b => b.action));
            Assert.IsTrue(station.soundPage.GetComponentsInChildren<GolfButton>(true).All(b => b.panel == station), "its buttons press the station");
            CollectionAssert.Contains(station.mainPage.GetComponentsInChildren<GolfButton>(true).Select(b => b.action), GolfPanel.ActShowSound);
        }

        [Test]
        public void A_world_without_a_sound_set_gets_the_starter_one_from_the_Fix_without_blocking_the_upload()
        {
            Object.DestroyImmediate(manager.soundSet.gameObject);
            manager.soundSet = null;

            MiniGolfValidator.Issue issue = MiniGolfValidator.Validate().Single(i => i.Name == Names.NoSoundSet);
            Assert.IsFalse(issue.IsError, "a warning: worlds made before sounds still upload, silent");
            Assert.AreSame(manager, issue.Target);
            Assert.IsTrue(issue.HasFix);

            issue.Fix();

            Assert.IsNotNull(manager.soundSet);
            Assert.IsTrue(InstallerTests.IsInstanceOf(manager.soundSet, "Sound Set"));
            CollectionAssert.IsEmpty(MiniGolfValidator.Validate().Where(i => i.Name == Names.NoSoundSet));
        }
    }
}
