using UdonSharp;
using UnityEngine;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// A course: holes are its child GolfHoles, numbered by hierarchy order.
    /// The holes array is filled by the editor (Refresh / Add Hole), not by hand.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfCourse : UdonSharpBehaviour
    {
        public string courseName = "Course";
        [Tooltip("Filled from child holes in hierarchy order. Use Refresh in the inspector.")]
        public GolfHole[] holes;

        /// <summary>
        /// Course ID: the course's permanent identity, set by the editor when the course is
        /// created and never shown. Players' saved rounds and personal bests are kept under it,
        /// so renaming the course keeps them. Never change it by hand.
        /// </summary>
        [HideInInspector] public string courseId = "";

        [Tooltip("The putter rack at this course's start station: the spot where a resting putter's head stands, facing the way its face points. Players' putters rest here between rounds, and taking one from here starts or resumes a round on this course.")]
        public Transform putterRack;

        [Tooltip("Layout version: raise it when you change this course's holes so that old saved rounds and personal bests no longer fit. Raising it resets every player's saved round and personal best here. Never lower it.")]
        [Min(1)] public int layoutVersion = 1;

        public int GetHoleCount()
        {
            return holes == null ? 0 : holes.Length;
        }

        public int GetTotalPar()
        {
            int total = 0;
            if (holes == null) return 0;
            foreach (GolfHole h in holes)
            {
                if (h != null) total += h.par;
            }
            return total;
        }
    }
}
