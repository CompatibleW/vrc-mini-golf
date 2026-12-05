using UdonSharp;
using UnityEngine;

namespace Compatible.MiniGolf
{
    /// <summary>One clickable button (needs a collider). Works in VR and desktop.</summary>
    [HelpURL("https://github.com/CompatibleW/vrc-mini-golf/blob/main/Packages/io.github.compatiblew.minigolf/Documentation~/replacing-art.md#panels")]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfButton : UdonSharpBehaviour
    {
        [Tooltip("The start station or tee panel this button belongs to.")]
        public GolfPanel panel;
        [Tooltip("What the button does, as a number: the Replacing art page lists them (the Help button above opens it). Keep it when you restyle the button.")]
        public int action;

        public override void Interact()
        {
            if (panel != null) panel.PressAt(action, transform.position);
        }
    }
}
