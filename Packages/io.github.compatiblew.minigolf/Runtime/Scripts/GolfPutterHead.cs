using UdonSharp;
using UnityEngine;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// A putter's head art: on the putter's Head (and on the start station's preview putter),
    /// it shows the head a player chose from the catalog in place of the standard head. Heads
    /// are art only: the face marker beside the art, and so how the putter putts, never changes.
    ///
    /// A catalog head's art is copied under the Head once, at its own origin (the Head is where
    /// the shaft ends), and kept for when the player picks it again. Any renderer in a head whose
    /// object's name starts with "Tinted" is its tinted area: it takes the player's colour.
    /// </summary>
    [HelpURL("https://github.com/CompatibleW/vrc-mini-golf/blob/main/Packages/io.github.compatiblew.minigolf/Documentation~/replacing-art.md#the-putter")]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfPutterHead : UdonSharpBehaviour
    {
        [Tooltip("The standard head's art under this Head: shown when the player has the standard head (or the world has no catalog), hidden while another head shows.")]
        public GameObject[] standardArt = new GameObject[0];

        /// <summary>The start of the name of the objects in a head whose renderers take the player's colour.</summary>
        public const string TintedPrefix = "Tinted";

        // The catalog heads shown so far, and their copies under this Head.
        private GameObject[] sources = new GameObject[0];
        private GameObject[] copies = new GameObject[0];
        private MaterialPropertyBlock tintBlock;

        /// <summary>Whether a renderer on an object of this name is a head's tinted area.</summary>
        public static bool IsTintedArea(string objectName)
        {
            return objectName != null && objectName.StartsWith(TintedPrefix);
        }

        /// <summary>
        /// Show a head: a catalog head's art, or the standard head for null. Its tinted area takes
        /// the colour.
        /// </summary>
        public void Show(GameObject art, Color colour)
        {
            GameObject shown = null;
            if (art != null)
            {
                int i = IndexOfArt(sources, art);
                if (i < 0)
                {
                    i = sources.Length;
                    sources = Appended(sources, art);
                    copies = Appended(copies, CopyUnder(art, transform));
                }
                shown = copies[i];
            }
            for (int i = 0; i < copies.Length; i++)
            {
                if (copies[i] != null && copies[i] != shown) copies[i].SetActive(false);
            }
            foreach (GameObject part in standardArt)
            {
                if (part != null) part.SetActive(shown == null);
            }
            if (shown != null)
            {
                shown.SetActive(true);
                Tint(shown, colour);
            }
            else
            {
                foreach (GameObject part in standardArt)
                {
                    if (part != null) Tint(part, colour);
                }
            }
        }

        // ---- Copies of cosmetic art (a head here, a trail on the ball) ------

        /// <summary>Where this art is in a list of the art copied so far, or -1.</summary>
        public static int IndexOfArt(GameObject[] copied, GameObject art)
        {
            for (int i = 0; i < copied.Length; i++)
            {
                if (copied[i] == art) return i;
            }
            return -1;
        }

        /// <summary>A copy of cosmetic art under a transform, at its origin.</summary>
        public static GameObject CopyUnder(GameObject art, Transform parent)
        {
            GameObject copy = Instantiate(art);
            copy.transform.SetParent(parent, false);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            copy.transform.localScale = Vector3.one;
            return copy;
        }

        /// <summary>The list with one more object at its end (Udon has no growable lists).</summary>
        public static GameObject[] Appended(GameObject[] list, GameObject item)
        {
            GameObject[] longer = new GameObject[list.Length + 1];
            for (int i = 0; i < list.Length; i++) longer[i] = list[i];
            longer[list.Length] = item;
            return longer;
        }

        /// <summary>Give the tinted areas in this art the colour, through per-instance properties so the material stays shared.</summary>
        private void Tint(GameObject art, Color colour)
        {
            if (tintBlock == null) tintBlock = new MaterialPropertyBlock();
            Renderer[] renderers = art.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in renderers)
            {
                if (!IsTintedArea(r.gameObject.name)) continue;
                tintBlock.Clear();
                tintBlock.SetColor("_Color", colour);
                r.SetPropertyBlock(tintBlock);
            }
        }
    }
}
