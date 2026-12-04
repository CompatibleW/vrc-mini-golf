using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Compatible.MiniGolf.Editor
{
    /// <summary>
    /// A course's layout fingerprint: its holes in order, each with its par and its tee and cup
    /// positions (in the course's own space, so moving the whole course changes nothing). The
    /// editor keeps each course's layout as of its last upload (<see cref="UploadedLayouts"/>); when
    /// the holes have changed since then and the layout version hasn't been raised, the validator
    /// warns. Nothing here ever raises the layout version.
    /// </summary>
    public static class LayoutFingerprint
    {
        /// <summary>
        /// How far a tee or cup may move before it's a layout change (the spec's "set distance"):
        /// half a step of the piece grid, well beyond a nudge or Snap to surface.
        /// </summary>
        public const float MoveTolerance = 0.25f;

        /// <summary>One hole as the fingerprint sees it.</summary>
        [Serializable]
        public struct Hole
        {
            public int par;
            public Vector3 tee;
            public Vector3 cup;
        }

        /// <summary>A course's layout version and fingerprint at one moment, such as an upload.</summary>
        [Serializable]
        public sealed class CourseLayout
        {
            public string courseId;
            public int layoutVersion;
            public Hole[] holes;
        }

        /// <summary>
        /// The course's layout as it is now, or null when its fingerprint can't be taken: it has no
        /// Course ID, or a hole, tee or cup is missing (the validator reports those as errors).
        /// </summary>
        public static CourseLayout Of(GolfCourse course)
        {
            if (course == null || course.holes == null || string.IsNullOrEmpty(course.courseId)) return null;
            var holes = new Hole[course.holes.Length];
            for (int i = 0; i < holes.Length; i++)
            {
                GolfHole h = course.holes[i];
                if (h == null || h.tee == null || h.cup == null) return null;
                holes[i] = new Hole
                {
                    par = h.par,
                    tee = Rounded(course.transform.InverseTransformPoint(h.tee.position)),
                    cup = Rounded(course.transform.InverseTransformPoint(h.cup.position)),
                };
            }
            return new CourseLayout { courseId = course.courseId, layoutVersion = course.layoutVersion, holes = holes };
        }

        /// <summary>
        /// How the holes changed from <paramref name="was"/> to <paramref name="now"/>, in words
        /// ("hole 2's par changed from 3 to 4"), or null when the layout is the same: same number of
        /// holes in the same order, same pars, and no tee or cup moved more than <see cref="MoveTolerance"/>.
        /// </summary>
        public static string Change(Hole[] was, Hole[] now)
        {
            if (now.Length > was.Length)
                return Plural(now.Length - was.Length, "a hole was", "holes were") + " added";
            if (now.Length < was.Length)
                return Plural(was.Length - now.Length, "a hole was", "holes were") + " removed";

            int first = -1;
            for (int i = 0; i < now.Length && first < 0; i++)
                if (!SameHole(was[i], now[i])) first = i;
            if (first < 0) return null;
            if (IsReordering(was, now)) return "the holes were put in a different order";

            Hole before = was[first], after = now[first];
            string hole = "hole " + (first + 1) + "'s ";
            if (before.par != after.par) return hole + "par changed from " + before.par + " to " + after.par;
            if (Moved(before.tee, after.tee)) return hole + "tee moved " + Metres(before.tee, after.tee);
            return hole + "cup moved " + Metres(before.cup, after.cup);
        }

        /// <summary>
        /// The validator's question: how the course's holes changed since its last upload, or null
        /// when there's nothing to warn about: it was never uploaded, its layout version has been
        /// raised since, or its holes are the same layout.
        /// </summary>
        public static string ChangeSinceUpload(CourseLayout uploaded, CourseLayout now)
        {
            if (uploaded == null || uploaded.holes == null || now == null) return null;
            if (now.layoutVersion > uploaded.layoutVersion) return null;
            return Change(uploaded.holes, now.holes);
        }

        /// <summary>
        /// The layout to keep after an upload. The new one, unless it has the same layout version
        /// and the same layout as before: then the earlier one stays, so small moves upload after
        /// upload still add up against the layout players' saves were made on.
        /// </summary>
        public static CourseLayout AfterUpload(CourseLayout previous, CourseLayout uploaded)
        {
            if (previous == null || previous.holes == null) return uploaded;
            if (previous.layoutVersion == uploaded.layoutVersion && Change(previous.holes, uploaded.holes) == null) return previous;
            return uploaded;
        }

        private static bool SameHole(Hole a, Hole b) => a.par == b.par && !Moved(a.tee, b.tee) && !Moved(a.cup, b.cup);

        private static bool Moved(Vector3 a, Vector3 b) => Vector3.Distance(a, b) > MoveTolerance;

        /// <summary>Every hole is still there, unchanged, just in another place in the order.</summary>
        private static bool IsReordering(Hole[] was, Hole[] now)
        {
            var unmatched = new List<Hole>(was);
            foreach (Hole h in now)
            {
                int match = unmatched.FindIndex(w => SameHole(w, h));
                if (match < 0) return false;
                unmatched.RemoveAt(match);
            }
            return true;
        }

        private static string Metres(Vector3 a, Vector3 b) => Vector3.Distance(a, b).ToString("0.0#", CultureInfo.InvariantCulture) + " m";

        private static string Plural(int n, string one, string many) => n == 1 ? one : n + " " + many;

        /// <summary>To the millimetre, so the file of uploaded layouts doesn't change with float noise.</summary>
        private static Vector3 Rounded(Vector3 v) =>
            new Vector3(Mathf.Round(v.x * 1000f) / 1000f, Mathf.Round(v.y * 1000f) / 1000f, Mathf.Round(v.z * 1000f) / 1000f);
    }
}
