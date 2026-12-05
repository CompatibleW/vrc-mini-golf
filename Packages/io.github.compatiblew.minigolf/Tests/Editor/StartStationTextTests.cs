using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The start station as Add to Scene places it: its How to play page, which never opens on
    /// its own, and the credit line, on by default and removable by the creator (spec #23).
    /// </summary>
    public class StartStationTextTests
    {
        private GolfCourse course;
        private GolfPanel station;

        [SetUp]
        public void InstalledScene()
        {
            UploadedLayouts.FilePath = FileUtil.GetUniqueTempPathInProject();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            course = MiniGolfInstaller.AddToScene();
            station = course.GetComponentsInChildren<GolfPanel>(true).Single(p => p.course == course);
        }

        [TearDown]
        public void ClearScene()
        {
            FileUtil.DeleteFileOrDirectory(UploadedLayouts.FilePath);
            UploadedLayouts.FilePath = UploadedLayouts.ProjectFile;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        // ---- How to play ------------------------------------------------------------------

        [Test]
        public void The_start_station_has_a_How_to_play_page_that_is_closed_until_its_button_is_pressed()
        {
            Assert.IsNotNull(station.howToPlayPage, "How to play page");
            Assert.IsFalse(station.howToPlayPage.activeSelf, "closed: the main page shows first");
            Assert.IsTrue(station.mainPage.activeSelf, "the main page shows first");
            CollectionAssert.Contains(station.mainPage.GetComponentsInChildren<GolfButton>(true).Select(b => b.action), GolfPanel.ActShowHowToPlay,
                "the main page has the How to play button");
            CollectionAssert.AreEquivalent(new[] { GolfPanel.ActShowMain },
                station.howToPlayPage.GetComponentsInChildren<GolfButton>(true).Select(b => b.action), "the page has only Back");
            Assert.IsTrue(station.GetComponentsInChildren<GolfButton>(true).All(b => b.panel == station), "every button presses the station");
        }

        [Test]
        public void The_How_to_play_page_has_its_own_text_to_show_the_controls_in()
        {
            Assert.IsNotNull(station.howToPlayText, "the page's text");
            Assert.IsTrue(station.howToPlayText.transform.IsChildOf(station.howToPlayPage.transform), "on the page");
            Assert.IsTrue(station.howToPlayText.enableWordWrapping, "long lines wrap on the board");
        }

        [Test]
        public void How_to_play_has_no_world_setting()
        {
            // It never opens on its own, so there is nothing for a creator to set.
            foreach (System.Type type in new[] { typeof(GolfManager), typeof(GolfCourse), typeof(GolfPanel) })
            foreach (var field in type.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                if (field.FieldType != typeof(bool)) continue;
                StringAssert.DoesNotContain("howtoplay", field.Name.ToLowerInvariant(), type.Name + "." + field.Name);
                StringAssert.DoesNotContain("tutorial", field.Name.ToLowerInvariant(), type.Name + "." + field.Name);
            }
        }

        // ---- Credit line ------------------------------------------------------------------

        [Test]
        public void The_credit_line_is_on_by_default()
        {
            TextMeshPro credit = CreditLine();
            Assert.IsNotNull(credit, "the start station's Credit");
            Assert.IsTrue(credit.gameObject.activeInHierarchy, "shown");
            Assert.IsNotEmpty(credit.text.Trim());
            Assert.IsFalse(credit.transform.IsChildOf(station.mainPage.transform), "on every page, not only the main one");
        }

        [Test]
        public void The_creator_can_turn_the_credit_line_off_and_the_world_still_validates()
        {
            GameObject credit = CreditLine().gameObject;
            credit.SetActive(false);
            MiniGolfPrefabs.RecordOverride(credit);
            Assert.AreEqual("", InstallerTests.Errors());
        }

        [Test]
        public void The_creator_can_delete_the_credit_line_and_the_world_still_validates()
        {
            // Unpacked, so the object can be deleted the way a creator deletes it in the Hierarchy.
            PrefabUtility.UnpackPrefabInstance(course.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            Object.DestroyImmediate(CreditLine().gameObject);
            Assert.IsNull(CreditLine());
            Assert.AreEqual("", InstallerTests.Errors());
        }

        private TextMeshPro CreditLine()
        {
            return station.GetComponentsInChildren<TextMeshPro>(true).FirstOrDefault(t => t.name == "Credit");
        }

        // ---- No product name --------------------------------------------------------------

        [Test]
        public void No_text_in_a_new_course_shows_the_product_name()
        {
            TMP_Text[] texts = Object.FindObjectsOfType<TMP_Text>(true);
            Assert.That(texts.Length, Is.GreaterThan(10), "the station, tee panel and scoreboard texts");
            foreach (TMP_Text text in texts)
                InWorldText.AssertNoProductName(text.text, text.name + " in " + text.transform.root.name);
        }

        [Test]
        public void No_text_the_game_writes_shows_the_product_name()
        {
            // Every string in the runtime scripts, except the log prefix, which only the creator
            // sees in the console, and the components' Help links, which only open from the editor.
            string[] scripts = Directory.GetFiles(Path.GetFullPath(MiniGolfSetup.ScriptsFolder), "*.cs");
            Assert.IsNotEmpty(scripts);
            foreach (string script in scripts)
            foreach (Match literal in Regex.Matches(File.ReadAllText(script), "\"(?:[^\"\\\\\\n]|\\\\.)*\""))
            {
                string value = literal.Value;
                if (value.StartsWith("\"[VRC Mini Golf]") || value.StartsWith("\"" + MiniGolfDocs.BaseUrl)) continue;
                if (value == "\"MiniGolfBall\"" || value == "\"minigolf.\"") continue;   // the ball layer and save keys: never shown
                InWorldText.AssertNoProductName(value, Path.GetFileName(script));
            }
        }
    }
}
