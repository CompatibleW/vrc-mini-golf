using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The touch Putt panel as it ships in the Player Kit: a screen-space canvas, hidden until
    /// it is needed, with a power slider and a Putt button that reach the kit's putter.
    /// </summary>
    public class PuttPanelPrefabTests
    {
        private GolfPutter putter;

        [SetUp]
        public void PlaceKit()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var kitGo = (GameObject)PrefabUtility.InstantiatePrefab(MiniGolfPrefabs.Load(MiniGolfPrefabs.PlayerKit));
            putter = kitGo.GetComponent<GolfPlayerKit>().putter;
        }

        [TearDown]
        public void ClearScene()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test]
        public void The_kit_has_a_screen_space_Putt_panel_that_starts_hidden()
        {
            Assert.IsNotNull(putter.puttPanel, "Putt panel");
            Assert.IsFalse(putter.puttPanel.activeSelf, "hidden until a touch player can putt");
            var canvas = putter.puttPanel.GetComponent<Canvas>();
            Assert.IsNotNull(canvas, "a canvas");
            Assert.AreEqual(RenderMode.ScreenSpaceOverlay, canvas.renderMode, "drawn on the screen");
            Assert.IsNotNull(putter.puttPanel.GetComponent<GraphicRaycaster>(), "takes taps");
        }

        [Test]
        public void The_power_slider_runs_from_none_to_full_and_starts_part_way()
        {
            Slider power = putter.puttPower;
            Assert.IsNotNull(power, "power slider");
            Assert.IsTrue(power.transform.IsChildOf(putter.puttPanel.transform), "on the panel");
            Assert.AreEqual(0f, power.minValue);
            Assert.AreEqual(1f, power.maxValue);
            Assert.IsFalse(power.wholeNumbers);
            Assert.That(power.value > 0f && power.value < 1f, "starts part way, was " + power.value);
        }

        [Test]
        public void The_Putt_button_putts_with_the_kits_putter()
        {
            Button[] buttons = putter.puttPanel.GetComponentsInChildren<Button>(true);
            Assert.AreEqual(1, buttons.Length, "one button");
            var click = buttons[0].onClick;
            Assert.AreEqual(1, click.GetPersistentEventCount(), "one listener");
            Assert.AreSame(UdonSharpEditorUtility.GetBackingUdonBehaviour(putter), click.GetPersistentTarget(0), "the putter's Udon behaviour");
            Assert.AreEqual("SendCustomEvent", click.GetPersistentMethodName(0));

            // UnityEvent has no public getter for a persistent call's argument; its serialized
            // form is the only place to read which event the button sends.
            var call = new SerializedObject(buttons[0]).FindProperty("m_OnClick.m_PersistentCalls.m_Calls").GetArrayElementAtIndex(0);
            Assert.AreEqual(nameof(GolfPutter._PuttPanelPutt), call.FindPropertyRelative("m_Arguments.m_StringArgument").stringValue, "the event it sends");
        }

        [Test]
        public void Hiding_and_showing_the_panel_keeps_the_sliders_last_value()
        {
            putter.SetPuttPanelShown(true);
            putter.puttPower.value = 0.3f;
            putter.SetPuttPanelShown(false);
            Assert.IsFalse(putter.puttPanel.activeSelf, "hidden");
            putter.SetPuttPanelShown(true);

            Assert.IsTrue(putter.puttPanel.activeSelf, "shown again");
            Assert.AreEqual(0.3f, putter.puttPower.value, 0.0001f, "the power the player last set");
        }

        [Test]
        public void The_panel_is_laid_out_for_the_screen_it_is_on()
        {
            var portrait = new Vector2(1080f, 2400f);
            putter.LayOutPuttPanel(portrait);
            Vector4 want = GolfPutter.PuttPanelAnchors(portrait);
            Assert.AreEqual(new Vector2(want.x, want.y), putter.puttPanelFrame.anchorMin, "portrait");
            Assert.AreEqual(new Vector2(want.z, want.w), putter.puttPanelFrame.anchorMax, "portrait");

            var landscape = new Vector2(2400f, 1080f);
            putter.LayOutPuttPanel(landscape);
            want = GolfPutter.PuttPanelAnchors(landscape);
            Assert.AreEqual(new Vector2(want.x, want.y), putter.puttPanelFrame.anchorMin, "landscape");
            Assert.AreEqual(new Vector2(want.z, want.w), putter.puttPanelFrame.anchorMax, "landscape");
            Assert.IsTrue(putter.puttPanelFrame.IsChildOf(putter.puttPanel.transform), "the frame is on the panel");
        }
    }
}
