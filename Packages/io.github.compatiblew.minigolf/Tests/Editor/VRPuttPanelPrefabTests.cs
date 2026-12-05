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
    /// The VR Putt panel as it ships in the Player Kit: a world-space canvas the VRChat pointer
    /// can press, hidden until it is needed, with a power slider and a Putt button that reach
    /// the kit's putter.
    /// </summary>
    public class VRPuttPanelPrefabTests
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
        public void The_kit_has_a_world_space_Putt_panel_the_pointer_can_press_that_starts_hidden()
        {
            GameObject panel = putter.vrPuttPanel;
            Assert.IsNotNull(panel, "VR Putt panel");
            Assert.IsFalse(panel.activeSelf, "hidden until a VR player with easier putting can putt");
            Assert.AreNotSame(putter.puttPanel, panel, "its own panel, not the touch one");
            var canvas = panel.GetComponent<Canvas>();
            Assert.IsNotNull(canvas, "a canvas");
            Assert.AreEqual(RenderMode.WorldSpace, canvas.renderMode, "in the world");
            Assert.IsNotNull(panel.GetComponent<VRC.SDK3.Components.VRCUiShape>(), "the VRChat pointer can press it");
            Assert.IsNotNull(panel.GetComponent<GraphicRaycaster>(), "takes presses");
            foreach (Transform t in panel.GetComponentsInChildren<Transform>(true))
                Assert.AreNotEqual(LayerMask.NameToLayer("UI"), t.gameObject.layer, "'" + t.name + "' is not on the UI layer, which the pointer doesn't press");
        }

        [Test]
        public void The_panel_is_placed_on_its_own_not_carried_by_the_putter()
        {
            Assert.IsFalse(putter.vrPuttPanel.transform.IsChildOf(putter.transform));
        }

        [Test]
        public void The_panel_is_a_comfortable_size_to_press()
        {
            var rect = putter.vrPuttPanel.GetComponent<RectTransform>();
            Vector3 scale = rect.lossyScale;
            float width = rect.rect.width * scale.x;
            float height = rect.rect.height * scale.y;
            Assert.That(width, Is.InRange(0.25f, 0.6f), "width, metres");
            Assert.That(height, Is.InRange(0.08f, 0.25f), "height, metres");
        }

        [Test]
        public void The_power_slider_runs_from_none_to_full_and_starts_part_way()
        {
            Slider power = putter.vrPuttPower;
            Assert.IsNotNull(power, "power slider");
            Assert.IsTrue(power.transform.IsChildOf(putter.vrPuttPanel.transform), "on the panel");
            Assert.AreEqual(0f, power.minValue);
            Assert.AreEqual(1f, power.maxValue);
            Assert.AreEqual(Slider.Direction.LeftToRight, power.direction, "fingertip power runs left to right");
            Assert.That(power.value > 0f && power.value < 1f, "starts part way, was " + power.value);
        }

        [Test]
        public void The_Putt_button_putts_with_the_kits_putter()
        {
            Assert.IsNotNull(putter.vrPuttButton, "Putt button area");
            Button button = putter.vrPuttButton.GetComponent<Button>();
            Assert.IsNotNull(button, "a button");
            Assert.IsTrue(button.transform.IsChildOf(putter.vrPuttPanel.transform), "on the panel");
            Assert.AreEqual(1, putter.vrPuttPanel.GetComponentsInChildren<Button>(true).Length, "one button");

            var click = button.onClick;
            Assert.AreEqual(1, click.GetPersistentEventCount(), "one listener");
            Assert.AreSame(UdonSharpEditorUtility.GetBackingUdonBehaviour(putter), click.GetPersistentTarget(0), "the putter's Udon behaviour");
            Assert.AreEqual("SendCustomEvent", click.GetPersistentMethodName(0));
            var call = new SerializedObject(button).FindProperty("m_OnClick.m_PersistentCalls.m_Calls").GetArrayElementAtIndex(0);
            Assert.AreEqual(nameof(GolfPutter._PuttPanelPutt), call.FindPropertyRelative("m_Arguments.m_StringArgument").stringValue, "the event it sends");
        }

        [Test]
        public void Hiding_and_showing_the_panel_keeps_the_sliders_last_value()
        {
            putter.SetVRPuttPanelShown(true);
            putter.vrPuttPower.value = 0.8f;
            putter.SetVRPuttPanelShown(false);
            Assert.IsFalse(putter.vrPuttPanel.activeSelf, "hidden");
            putter.SetVRPuttPanelShown(true);
            Assert.AreEqual(0.8f, putter.vrPuttPower.value, 0.0001f);
        }
    }
}
