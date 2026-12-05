using System.Collections.Generic;
using System.Linq;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Names = Compatible.MiniGolf.Editor.MiniGolfValidator.Names;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Putter heads (the catalog's putter head slot): art only, lined up to the putter's face
    /// marker, so every head putts exactly the same. The starter heads look like real putters:
    /// the straight shaft meets the standard and blade heads off-centre, near the heel.
    /// </summary>
    public class PutterHeadTests
    {
        private static readonly Color Teal = new Color(0.15f, 0.65f, 0.6f, 1f);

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

        /// <summary>The putter of a new Player Kit from the package's prefab.</summary>
        private static GolfPutter NewPutter()
        {
            var kit = (GameObject)PrefabUtility.InstantiatePrefab(MiniGolfPrefabs.Load(MiniGolfPrefabs.PlayerKit));
            return kit.GetComponent<GolfPlayerKit>().putter;
        }

        /// <summary>The starter set's putter heads, by name, as the catalog gets them.</summary>
        private static Dictionary<string, GameObject> StarterHeads()
        {
            return GolfCatalogTools.StarterSet.Where(s => s.Slot == GolfCatalog.SlotHead)
                .ToDictionary(s => s.Name, s => AssetDatabase.LoadAssetAtPath<GameObject>(s.ArtPath));
        }

        // ---- Every head putts the same -------------------------------------------------------

        /// <summary>
        /// Wears a head, then swings the putter through a ball the same way every time (a free
        /// swing, where the face's direction counts as well as the swing's): the ball's launch.
        /// </summary>
        private static Vector3 SwingThrough(GameObject head)
        {
            GolfPutter putter = NewPutter();
            putter.SetHead(head, Teal);
            Transform root = putter.transform;

            root.SetPositionAndRotation(new Vector3(0f, 1f, 0f), Quaternion.Euler(0f, -10f, 0f));
            Vector3 faceBefore = putter.face.position;
            root.SetPositionAndRotation(new Vector3(0.02f, 1f, 0.12f), Quaternion.Euler(0f, 4f, 0f));
            Vector3 faceAfter = putter.face.position;
            Vector3 ball = faceBefore + (faceAfter - faceBefore) * 0.6f;

            return GolfPutter.SwingLaunch((faceAfter - faceBefore) / 0.05f, ball - faceBefore, putter.face.forward, false, Vector3.zero,
                0.7f, 0.08f, 1.5f, 8f);
        }

        [Test]
        public void Every_putter_head_putts_exactly_like_the_standard_head()
        {
            Vector3 standard = SwingThrough(null);
            Assert.That(standard.magnitude, Is.GreaterThan(1f), "the swing putts");

            foreach (KeyValuePair<string, GameObject> head in StarterHeads())
            {
                Assert.IsNotNull(head.Value, head.Key + "'s art");
                Assert.AreEqual(standard, SwingThrough(head.Value), head.Key);
            }
        }

        [Test]
        public void A_head_leaves_the_face_marker_the_strike_width_and_the_putters_colliders_as_they_were()
        {
            GolfPutter standard = NewPutter();
            Vector3 face = standard.transform.InverseTransformPoint(standard.face.position);
            Vector3 forward = standard.transform.InverseTransformDirection(standard.face.forward);
            int colliders = standard.GetComponentsInChildren<Collider>(true).Length;

            foreach (KeyValuePair<string, GameObject> head in StarterHeads())
            {
                GolfPutter putter = NewPutter();
                putter.SetHead(head.Value, Teal);
                Assert.AreEqual(face, putter.transform.InverseTransformPoint(putter.face.position), head.Key + ": face marker");
                Assert.AreEqual(forward, putter.transform.InverseTransformDirection(putter.face.forward), head.Key + ": face direction");
                Assert.AreEqual(standard.faceRadius, putter.faceRadius, head.Key + ": strike width");
                Assert.AreEqual(colliders, putter.GetComponentsInChildren<Collider>(true).Length, head.Key + ": nothing for the ball to hit");
            }
        }

        // ---- Showing a head ------------------------------------------------------------------

        private static Renderer[] ShownArt(GolfPutter putter)
        {
            return putter.head.GetComponentsInChildren<Renderer>(false);
        }

        [Test]
        public void A_chosen_head_shows_in_place_of_the_standard_head_and_the_standard_comes_back()
        {
            GolfPutter putter = NewPutter();
            Renderer[] standard = ShownArt(putter);
            CollectionAssert.IsNotEmpty(standard, "the standard head shows by default");
            GameObject mallet = StarterHeads()["Mallet"];

            putter.SetHead(mallet, Teal);
            Renderer[] shown = ShownArt(putter);
            CollectionAssert.IsNotEmpty(shown, "the mallet shows");
            CollectionAssert.IsEmpty(shown.Intersect(standard), "the standard head is hidden");

            putter.SetHead(null, Teal);
            CollectionAssert.AreEquivalent(standard, ShownArt(putter), "the standard head is back, alone");

            int parts = putter.head.GetComponentsInChildren<Renderer>(true).Length;
            putter.SetHead(mallet, Teal);
            Assert.AreEqual(parts, putter.head.GetComponentsInChildren<Renderer>(true).Length, "picking it again reuses its art");
        }

        [Test]
        public void The_standard_heads_band_takes_the_players_colour_and_its_material_stays_shared()
        {
            GolfPutter putter = NewPutter();
            putter.SetHead(null, Teal);

            Renderer band = ShownArt(putter).SingleOrDefault(r => GolfPutterHead.IsTintedArea(r.name));
            Assert.IsNotNull(band, "the standard head has a tinted band");
            var read = new MaterialPropertyBlock();
            band.GetPropertyBlock(read);
            Assert.That(((Vector4)(read.GetColor("_Color") - Teal)).magnitude, Is.LessThan(0.01f));
            Renderer body = ShownArt(putter).First(r => !GolfPutterHead.IsTintedArea(r.name));
            Assert.IsFalse(body.HasPropertyBlock(), "the rest of the head keeps its own colour");
        }

        [Test]
        public void A_tinted_area_is_marked_by_its_name()
        {
            Assert.IsTrue(GolfPutterHead.IsTintedArea("Tinted Band"));
            Assert.IsTrue(GolfPutterHead.IsTintedArea("Tinted"));
            Assert.IsFalse(GolfPutterHead.IsTintedArea("Body"));
            Assert.IsFalse(GolfPutterHead.IsTintedArea(null));
        }

        [Test]
        public void A_putter_others_cant_see_keeps_a_newly_chosen_head_hidden_too()
        {
            GolfPutter putter = NewPutter();
            putter.SetShown(false);   // resting on a rack, seen from another player's game
            putter.SetHead(StarterHeads()["Blade"], Teal);
            Assert.IsTrue(ShownArt(putter).All(r => !r.enabled), "the blade is hidden like the rest");

            putter.SetShown(true);
            Assert.IsTrue(ShownArt(putter).All(r => r.enabled), "and shows with the rest");
        }

        // ---- Looking like a real putter --------------------------------------------------------

        /// <summary>The bounds of a head's shown art in the Head's space, where the shaft ends at the origin.</summary>
        private static Bounds ArtBounds(GolfPutter putter)
        {
            Renderer[] art = ShownArt(putter);
            Bounds b = new Bounds();
            bool first = true;
            foreach (MeshFilter f in art.Select(r => r.GetComponent<MeshFilter>()).Where(f => f != null))
            {
                Bounds m = f.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = m.center + Vector3.Scale(m.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = putter.head.InverseTransformPoint(f.transform.TransformPoint(corner));
                    if (first) b = new Bounds(p, Vector3.zero);
                    else b.Encapsulate(p);
                    first = false;
                }
            }
            return b;
        }

        [Test]
        public void The_shaft_meets_the_standard_and_blade_heads_off_centre_near_the_heel()
        {
            foreach (string name in new[] { "Standard", "Blade" })
            {
                GolfPutter putter = NewPutter();
                if (name != "Standard") putter.SetHead(StarterHeads()[name], Teal);
                Bounds head = ArtBounds(putter);
                float heelToShaft = 0f - head.min.x;   // the straight shaft comes down at x = 0
                Assert.That(heelToShaft, Is.GreaterThan(0f), name + ": the shaft meets the head, not beside it");
                Assert.That(heelToShaft, Is.LessThan(0.3f * head.size.x), name + ": near the heel, was " + heelToShaft + " of " + head.size.x);
                Assert.That(head.center.x, Is.GreaterThan(0.02f), name + ": the head sits off-centre on the shaft");
            }
        }

        [Test]
        public void Every_starter_head_is_lined_up_to_the_face_marker()
        {
            GolfPutter putter = NewPutter();
            Assert.IsNull(MiniGolfValidator.HeadAlignmentProblem(putter.head.gameObject, putter), "the standard head");
            foreach (KeyValuePair<string, GameObject> head in StarterHeads())
                Assert.IsNull(MiniGolfValidator.HeadAlignmentProblem(head.Value, putter), head.Key);
        }

        // ---- The validator ---------------------------------------------------------------------

        private static GolfCatalog InstalledCatalog()
        {
            MiniGolfInstaller.AddToScene();
            return Object.FindObjectOfType<GolfManager>(true).catalog;
        }

        /// <summary>A head of one box, its front face this far in front of the shaft (the face marker is 1.35 cm in front).</summary>
        private static GameObject BoxHead(string name, float front)
        {
            GameObject root = new GameObject(name);
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(box.GetComponent<Collider>());
            box.transform.SetParent(root.transform);
            box.transform.localScale = new Vector3(0.1f, 0.03f, 0.03f);
            box.transform.localPosition = new Vector3(0.02f, 0.02f, front - 0.015f);
            return root;
        }

        private static MiniGolfValidator.Issue Fires(string name, bool error)
        {
            List<MiniGolfValidator.Issue> issues = MiniGolfValidator.Validate().Where(i => i.Name == name).ToList();
            Assert.AreEqual(1, issues.Count, name + " fires once");
            Assert.AreEqual(error, issues[0].IsError, error ? name + " is an error" : name + " is a warning");
            return issues[0];
        }

        [Test]
        public void A_head_lined_up_to_the_face_marker_passes()
        {
            GolfCatalog catalog = InstalledCatalog();
            int added = GolfCatalogTools.AddEntry(catalog, GolfCatalog.SlotHead);
            GolfCatalogTools.SetArt(catalog, GolfCatalog.SlotHead, added, BoxHead("Square", 0.0135f));

            CollectionAssert.IsEmpty(MiniGolfValidator.Validate().Where(i => i.Name == Names.PutterHeadNotOnFace));
        }

        [Test]
        public void A_head_whose_face_misses_the_face_marker_is_a_warning()
        {
            GolfCatalog catalog = InstalledCatalog();
            int added = GolfCatalogTools.AddEntry(catalog, GolfCatalog.SlotHead);
            GolfCatalogTools.Rename(catalog, GolfCatalog.SlotHead, added, "Sunken");
            GolfCatalogTools.SetArt(catalog, GolfCatalog.SlotHead, added, BoxHead("Sunken", -0.02f));

            MiniGolfValidator.Issue issue = Fires(Names.PutterHeadNotOnFace, error: false);
            StringAssert.Contains("Sunken", issue.Message);
            StringAssert.Contains("face marker", issue.Message);
        }

        [Test]
        public void A_standard_head_moved_off_the_face_marker_is_a_warning()
        {
            InstalledCatalog();
            GolfPutter putter = Object.FindObjectOfType<GolfManager>(true).kitTemplate.putter;
            putter.head.Find("Head Mesh").localPosition += new Vector3(0f, 0f, -0.03f);

            MiniGolfValidator.Issue issue = Fires(Names.PutterHeadNotOnFace, error: false);
            Assert.AreSame(putter, issue.Target);
            StringAssert.Contains("standard head", issue.Message);
        }

        [Test]
        public void Cosmetic_art_with_a_collider_is_a_warning_that_never_blocks_the_upload()
        {
            // Trail and head art did nothing before 1.0, so a world's existing art must still upload (ADR 0009).
            GolfCatalog catalog = InstalledCatalog();
            GameObject spiky = BoxHead("Spiky", 0.0135f);
            spiky.transform.GetChild(0).gameObject.AddComponent<BoxCollider>();
            int added = GolfCatalogTools.AddEntry(catalog, GolfCatalog.SlotHead);
            GolfCatalogTools.Rename(catalog, GolfCatalog.SlotHead, added, "Spiky");
            GolfCatalogTools.SetArt(catalog, GolfCatalog.SlotHead, added, spiky);

            MiniGolfValidator.Issue issue = Fires(Names.CosmeticWithColliders, error: false);
            StringAssert.Contains("Spiky", issue.Message);
        }
    }
}
