using UdonSharp;

namespace Compatible.MiniGolf
{
    /// <summary>One clickable button (needs a collider). Works in VR and desktop.</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfButton : UdonSharpBehaviour
    {
        public GolfPanel panel;
        public int action;

        public override void Interact()
        {
            if (panel != null) panel.Press(action);
        }
    }
}
