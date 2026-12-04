using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEngine;
using Hole = Compatible.MiniGolf.Editor.LayoutFingerprint.Hole;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The layout fingerprint: a course's holes as recorded at an upload (hole count and order,
    /// pars, tee and cup positions), and whether they changed enough since then that the creator
    /// should raise the layout version.
    /// </summary>
    public class LayoutFingerprintTests
    {
        private static Hole H(int par, float teeX, float cupX) =>
            new Hole { par = par, tee = new Vector3(teeX, 0f, 0f), cup = new Vector3(cupX, 0f, 4f) };

        private static Hole[] ThreeHoles() => new[] { H(2, 0f, 1f), H(3, 10f, 12f), H(4, 20f, 21f) };

        private static LayoutFingerprint.CourseLayout Layout(int layoutVersion, Hole[] holes) =>
            new LayoutFingerprint.CourseLayout { courseId = "front-nine", layoutVersion = layoutVersion, holes = holes };

        // ---- What counts as a layout change ----------------------------------------------------

        [Test]
        public void An_unchanged_course_has_no_layout_change()
        {
            Assert.IsNull(LayoutFingerprint.Change(ThreeHoles(), ThreeHoles()));
        }

        [Test]
        public void A_hole_added_is_a_layout_change()
        {
            Hole[] now = { H(2, 0f, 1f), H(3, 10f, 12f), H(4, 20f, 21f), H(3, 30f, 33f) };
            StringAssert.Contains("added", LayoutFingerprint.Change(ThreeHoles(), now));
        }

        [Test]
        public void A_hole_removed_is_a_layout_change()
        {
            Hole[] now = { H(2, 0f, 1f), H(4, 20f, 21f) };
            StringAssert.Contains("removed", LayoutFingerprint.Change(ThreeHoles(), now));
        }

        [Test]
        public void Holes_put_in_another_order_are_a_layout_change()
        {
            Hole[] now = { H(3, 10f, 12f), H(2, 0f, 1f), H(4, 20f, 21f) };
            StringAssert.Contains("order", LayoutFingerprint.Change(ThreeHoles(), now));
        }

        [Test]
        public void A_par_changed_is_a_layout_change()
        {
            Hole[] now = ThreeHoles();
            now[1].par = 4;
            StringAssert.Contains("hole 2's par", LayoutFingerprint.Change(ThreeHoles(), now));
        }

        [Test]
        public void A_tee_moved_beyond_the_set_distance_is_a_layout_change()
        {
            Hole[] now = ThreeHoles();
            now[2].tee += new Vector3(0f, 0f, 0.5f);   // one step of the piece grid
            StringAssert.Contains("hole 3's tee", LayoutFingerprint.Change(ThreeHoles(), now));
        }

        [Test]
        public void A_cup_moved_beyond_the_set_distance_is_a_layout_change()
        {
            Hole[] now = ThreeHoles();
            now[0].cup += new Vector3(0.3f, 0f, 0f);
            StringAssert.Contains("hole 1's cup", LayoutFingerprint.Change(ThreeHoles(), now));
        }

        [Test]
        public void A_tee_or_cup_nudged_within_the_set_distance_is_not_a_layout_change()
        {
            Hole[] now = ThreeHoles();
            now[0].tee += new Vector3(0.1f, -0.03f, 0f);   // nudged, then snapped to the surface
            now[1].cup += new Vector3(0f, 0f, -0.2f);
            Assert.IsNull(LayoutFingerprint.Change(ThreeHoles(), now));
        }

        // ---- When the validator warns ----------------------------------------------------------

        [Test]
        public void A_changed_course_whose_layout_version_wasnt_raised_needs_a_raise()
        {
            Hole[] now = ThreeHoles();
            now[1].par = 4;
            Assert.IsNotNull(LayoutFingerprint.ChangeSinceUpload(Layout(2, ThreeHoles()), Layout(2, now)));
        }

        [Test]
        public void A_changed_course_whose_layout_version_was_raised_needs_nothing()
        {
            Hole[] now = ThreeHoles();
            now[1].par = 4;
            Assert.IsNull(LayoutFingerprint.ChangeSinceUpload(Layout(2, ThreeHoles()), Layout(3, now)));
        }

        [Test]
        public void An_unchanged_course_needs_nothing()
        {
            Assert.IsNull(LayoutFingerprint.ChangeSinceUpload(Layout(2, ThreeHoles()), Layout(2, ThreeHoles())));
        }

        [Test]
        public void A_course_never_uploaded_needs_nothing()
        {
            Assert.IsNull(LayoutFingerprint.ChangeSinceUpload(null, Layout(1, ThreeHoles())));
        }

        // ---- What an upload records ------------------------------------------------------------

        [Test]
        public void An_upload_records_a_changed_layout()
        {
            Hole[] now = ThreeHoles();
            now[1].par = 4;
            LayoutFingerprint.CourseLayout kept = LayoutFingerprint.AfterUpload(Layout(2, ThreeHoles()), Layout(2, now));
            Assert.AreEqual(4, kept.holes[1].par);
        }

        [Test]
        public void An_upload_records_a_raised_layout_version()
        {
            LayoutFingerprint.CourseLayout kept = LayoutFingerprint.AfterUpload(Layout(2, ThreeHoles()), Layout(3, ThreeHoles()));
            Assert.AreEqual(3, kept.layoutVersion);
        }

        [Test]
        public void Small_nudges_add_up_against_the_layout_the_saves_were_made_on()
        {
            // Two uploads, each nudging the cup 0.15 m: the second is 0.3 m from the first.
            LayoutFingerprint.CourseLayout first = Layout(2, ThreeHoles());
            Hole[] nudged = ThreeHoles();
            nudged[0].cup += new Vector3(0.15f, 0f, 0f);
            LayoutFingerprint.CourseLayout kept = LayoutFingerprint.AfterUpload(first, Layout(2, nudged));

            Hole[] nudgedAgain = ThreeHoles();
            nudgedAgain[0].cup += new Vector3(0.3f, 0f, 0f);
            Assert.IsNotNull(LayoutFingerprint.ChangeSinceUpload(kept, Layout(2, nudgedAgain)));
        }
    }
}
